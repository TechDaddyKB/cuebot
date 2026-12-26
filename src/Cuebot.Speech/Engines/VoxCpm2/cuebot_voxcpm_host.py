"""Cuebot's VoxCPM2 host (MIT, part of Cuebot).

Runs in a Python environment of its own, in a process of its own, and speaks with VoxCPM2 (Apache-2.0). It keeps one
model loaded and does one thing at a time. It never goes online.

Protocol: one JSON request per line on stdin, one JSON reply per line on stdout.
  {"id": 1, "op": "hello"}                              -> {"id": 1, "ok": true, "voxcpm": "2.0.3", "torch": "2.10.0",
                                                            "devices": [{"id": "cuda:0", "name": "..."}, {"id": "cpu", ...}]}
  {"id": 2, "op": "load", "model": <folder>, "device": "auto"|"cpu"|"mps"|"cuda"|"cuda:N",
   "adapter": <folder>|null, "adapter_key": "..."}      -> {"id": 2, "ok": true, "device": "cuda:0", "adapter_tensors": 384}
  {"id": 3, "op": "speak", <the fields of load>, "reference": <wav>|null, "instruction": "...", "text": "...",
   "seed": 42}                                          -> {"id": 3, "ok": true, "device": ..., "wav": "<base64>"}
  {"id": 4, "op": "reference", "source": <file>, "target": <wav>}  -> {"id": 4, "ok": true, "seconds": 8.2}
  {"op": "cancel", "id": 3}                             (no reply of its own: request 3 answers with code "cancelled")
Errors: {"id": n, "ok": false, "code": "cancelled"|"memory"|"device"|"adapter"|"reference"|"error", "error": "..."}.
Texts are never printed: stderr ends up in Cuebot's log.
"""
import os
import sys

# Libraries print to stdout. Keep the real one for replies and send everything else to stderr, before importing them.
_replies = os.fdopen(os.dup(1), "w", encoding="utf-8", newline="\n")
os.dup2(2, 1)
# The requests move too. Windows makes everyone who asks about a pipe wait while somebody reads from it, and libraries ask
# about their standard input when they load: numpy would wait for a request that never comes.
_requests = os.fdopen(os.dup(0), "r", encoding="utf-8")
os.dup2(os.open(os.devnull, os.O_RDONLY), 0)
os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1", TOKENIZERS_PARALLELISM="false")

import base64  # noqa: E402
import gc  # noqa: E402
import io  # noqa: E402
import json  # noqa: E402
import platform  # noqa: E402
import queue  # noqa: E402
import threading  # noqa: E402
import wave  # noqa: E402

LONGEST_REFERENCE = 60

# VoxCPM uses 32-bit numbers on a Mac, which peak at 13 GB: a Mac with 16 GB then swaps for minutes. Half of that fits.
SMALL_MAC = 24 * 10**9
# The other way round for processors: one without instructions for 16-bit numbers is three times quicker with 32-bit ones.
# They take 9 GB instead of 5, so not on a computer with little memory. (A "16 GB" computer reports a bit less.)
ROOMY = 15 * 10**9


def memory():
    """The memory of this computer in bytes."""
    if sys.platform != "win32":
        return os.sysconf("SC_PHYS_PAGES") * os.sysconf("SC_PAGE_SIZE")
    import ctypes

    status = (ctypes.c_uint64 * 8)(64)  # MEMORYSTATUSEX: its own size and the load share the first number, then the total
    return status[1] if ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(status)) else 0


def number_format(device, torch):
    """What the model should count with, or None to leave it to VoxCPM."""
    if device == "mps" and memory() < SMALL_MAC:
        return "bfloat16"
    if device == "cpu" and platform.machine().lower() in ("amd64", "x86_64") and memory() >= ROOMY \
            and not torch.cpu._is_avx512_bf16_supported():
        return "float32"
    return None


class Problem(Exception):
    def __init__(self, code, message):
        super().__init__(message)
        self.code = code


class Host:
    def __init__(self):
        self.model = None
        self.key = None  # what the loaded model was built from: folder, device, shape of the adapter
        self.adapter_key = None
        self.cancelled = set()
        self.current = None

    # Steps of a line that is being made ask this between two pieces of sound, so a skipped line stops within a moment.
    def steps(self, items, *_args, **_kwargs):
        for item in items:
            if self.current in self.cancelled:
                raise Problem("cancelled", "The line was skipped.")
            yield item

    @staticmethod
    def devices():
        import torch

        found = [{"id": f"cuda:{i}", "name": torch.cuda.get_device_name(i)} for i in range(torch.cuda.device_count())] \
            if torch.cuda.is_available() else []
        if torch.backends.mps.is_available():
            found.append({"id": "mps", "name": "Apple graphics"})
        return found + [{"id": "cpu", "name": "Processor"}]

    def hello(self, _req):
        import importlib.metadata

        import torch
        import voxcpm  # noqa: F401  (proves that everything it needs is there)

        return {"voxcpm": importlib.metadata.version("voxcpm"), "torch": torch.__version__, "devices": self.devices()}

    def pick_device(self, wanted):
        ids = [d["id"] for d in self.devices()]
        wanted = (wanted or "auto").lower()
        if wanted == "auto":
            return ids[0]
        if wanted == "cuda":
            wanted = "cuda:0"
        if wanted not in ids:
            raise Problem("device", f"'{wanted}' is not there. This computer has: {', '.join(ids)}.")
        return wanted

    def unload(self):
        import torch

        self.model = self.key = self.adapter_key = None
        gc.collect()
        if torch.cuda.is_available():
            torch.cuda.empty_cache()
        if torch.backends.mps.is_available():
            torch.mps.empty_cache()

    def build(self, folder, device, shape):
        import torch
        import voxcpm.model.voxcpm2 as implementation
        from voxcpm import VoxCPM
        from voxcpm.model.utils import pick_runtime_dtype

        implementation.tqdm = self.steps
        wanted = number_format(device, torch)
        implementation.pick_runtime_dtype = (lambda _device, _configured: wanted) if wanted else pick_runtime_dtype
        if device == "cpu":
            torch.set_num_threads(max(1, min(8, (os.cpu_count() or 2) // 2)))  # leave room for the game and OBS
        return VoxCPM(folder, zipenhancer_model_path=None, enable_denoiser=False, optimize=False, device=device,
                      lora_config=implementation.LoRAConfig(**shape) if shape else None)

    def load(self, req):
        device = self.pick_device(req.get("device"))
        adapter = req.get("adapter")
        shape = None
        if adapter:
            with open(os.path.join(adapter, "lora_config.json"), encoding="utf-8") as file:
                shape = json.load(file)["lora_config"]
        # A model built without an adapter's layers cannot take one; one with them can switch them off.
        key = (req["model"], device, json.dumps(shape, sort_keys=True))
        if self.model is None or (key != self.key and not (adapter is None and self.key and self.key[:2] == key[:2])):
            self.unload()
            self.model = self.build(req["model"], device, shape)
            self.key = key
        if adapter and self.adapter_key != req.get("adapter_key"):
            self.adapter_key = None
            self.put_adapter(os.path.join(adapter, "lora_weights.safetensors"))
            self.adapter_key = req.get("adapter_key")
        if self.key[2] != "null":
            self.model.set_lora_enabled(bool(adapter))
        return {"device": device, "adapter_tensors": len(self.model.get_lora_state_dict()) if adapter else 0}

    def put_adapter(self, path):
        """All or nothing: a file that fits only partly would speak with a voice nobody trained."""
        from safetensors import SafetensorError
        from safetensors.torch import load_file

        wanted = {name: value.shape for name, value in self.model.get_lora_state_dict().items()}
        try:
            weights = load_file(path)
        except SafetensorError as ex:
            raise Problem("adapter", f"The adapter's weights file is damaged ({ex}).") from ex
        unknown = [name for name in weights if name not in wanted]
        missing = [name for name in wanted if name not in weights]
        wrong = [name for name, value in weights.items() if name in wanted and value.shape != wanted[name]]
        if unknown or missing or wrong:
            raise Problem("adapter", f"The adapter does not fit this VoxCPM2 model: {len(unknown)} unknown, {len(missing)} missing "
                                     f"and {len(wrong)} wrongly sized parts out of {len(wanted)}.")
        self.model.load_lora(path)

    def clean(self, text):
        """The model's own control words (such as an "audio starts here" mark) are not for whoever wrote the text."""
        base = self.model.tts_model.text_tokenizer.tokenizer
        marks = set(base.all_special_tokens) | set(base.get_added_vocab())
        for mark in sorted((m for m in marks if len(m) > 2), key=len, reverse=True):
            text = text.replace(mark, " ")
        return text.strip()

    def speak(self, req):
        import numpy
        import torch

        loaded = self.load(req)
        text = self.clean(req["text"])
        if not any(c.isalnum() for c in text):
            raise Problem("error", "There is nothing to say in this text.")
        instruction = req.get("instruction") or ""
        torch.manual_seed(int(req.get("seed", 42)))
        sound = self.model.generate(text=f"({instruction}){text}" if instruction else text, reference_wav_path=req.get("reference"),
                                    cfg_value=2.0, inference_timesteps=10)
        peak = float(numpy.max(numpy.abs(sound))) if sound.size else 0.0
        if not numpy.isfinite(sound).all() or peak < 0.001:
            raise Problem("error", "The voice made no sound for this text.")
        return {"device": loaded["device"], "wav": base64.b64encode(to_wav(sound / max(1.0, peak / 0.95), self.model.tts_model.sample_rate)).decode("ascii")}

    def reference(self, req):
        """Turns any sound file into the plain WAV that voices are stored as."""
        import numpy
        import soundfile

        try:
            info = soundfile.info(req["source"])
            if not 1 <= info.duration <= LONGEST_REFERENCE:
                raise Problem("reference", f"This recording is {info.duration:.0f} seconds long. Use one between 1 and {LONGEST_REFERENCE} seconds; "
                                           "5 to 15 seconds is best.")
            sound, rate = soundfile.read(req["source"], dtype="float32", always_2d=True)
        except soundfile.LibsndfileError as ex:
            raise Problem("reference", "This file is not a sound file Cuebot can read. Use WAV, FLAC, MP3 or OGG.") from ex
        sound = sound.mean(axis=1)
        peak = float(numpy.max(numpy.abs(sound)))
        if not numpy.isfinite(sound).all() or peak < 0.01:
            raise Problem("reference", "This recording is silent.")
        with open(req["target"], "wb") as file:
            file.write(to_wav(sound / max(1.0, peak / 0.95), rate))
        return {"seconds": len(sound) / rate}

    def answer(self, req):
        op = req.get("op")
        if op not in ("hello", "load", "speak", "reference"):
            raise Problem("error", f"Unknown request '{op}'.")
        try:
            return getattr(self, op)(req)
        except Problem:
            raise
        except Exception as ex:
            if "out of memory" in str(ex).lower():
                raise Problem("memory", "There is not enough free memory for the voice.") from None
            raise


def to_wav(sound, rate):
    import numpy

    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(rate)
        file.writeframes((numpy.clip(sound, -1, 1) * 32767).astype("<i2").tobytes())
    return buffer.getvalue()


def read(host, requests):
    for line in _requests:
        try:
            req = json.loads(line)
        except ValueError:
            continue
        if req.get("op") == "cancel":
            host.cancelled.add(req.get("id"))
        else:
            requests.put(req)
    requests.put(None)


def main():
    host = Host()
    requests = queue.Queue()
    threading.Thread(target=read, args=(host, requests), daemon=True).start()
    while (req := requests.get()) is not None:
        reply = {"id": req.get("id"), "ok": False}
        host.current = req.get("id")
        try:
            if host.current in host.cancelled:
                raise Problem("cancelled", "The line was skipped.")
            reply.update(host.answer(req))
            reply["ok"] = True
        except Problem as ex:
            reply.update(code=ex.code, error=str(ex))
        except Exception as ex:
            reply.update(code="error", error=f"{type(ex).__name__}: {ex}")
        host.cancelled.discard(host.current)
        host.current = None
        _replies.write(json.dumps(reply) + "\n")
        _replies.flush()


if __name__ == "__main__":
    main()
