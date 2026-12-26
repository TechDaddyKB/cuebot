#!/usr/bin/env python3
"""Writes src/Cuebot.Speech/Engines/VoxCpm2/voxcpm-pins.json: every file the VoxCPM2 engine downloads.

Usage: tools/update-voxcpm-pins.py [exclude-newer-date]     (needs uv; the date defaults to today)

Change PACKAGES, PYTHON or MODEL_REVISION below, run it, then run the live test on every kind of computer that
changed (tests/Cuebot.Speech.Tests/VoxCpm2LiveTests.cs). Nothing is installed: uv resolves the versions, pip picks the
exact wheel of each package, and the sizes come from the servers.
"""
import concurrent.futures
import datetime
import hashlib
import json
import pathlib
import subprocess
import sys
import tempfile
import urllib.request

PYTHON = "3.13"  # the minor version of PinnedPython
VOXCPM = "voxcpm==2.0.3"  # installed without its own dependencies: most of them are for training and demos
PACKAGES = """torch==2.10.0
torchaudio==2.10.0
transformers==5.3.0
librosa==0.11.0
soundfile==0.13.1
numpy==2.4.3
safetensors==0.7.0
einops==0.8.2
pydantic==2.12.3
tqdm==4.67.3
huggingface-hub==1.7.1
"""
MODEL = "openbmb/VoxCPM2"
MODEL_REVISION = "7936080b41163874f38610f46f438e2c0757f9fd"
# Not tokenization_voxcpm2.py: it is code, and the voxcpm package does not need it.
MODEL_FILES = ["config.json", "tokenizer.json", "tokenizer_config.json", "special_tokens_map.json", "audiovae.pth", "model.safetensors"]

LINUX = [f"manylinux_2_{n}_x86_64" for n in range(28, 4, -1)] + ["manylinux2014_x86_64", "manylinux2010_x86_64", "manylinux1_x86_64", "linux_x86_64"]
MAC = [f"macosx_{n}_0_{arch}" for n in range(15, 10, -1) for arch in ("arm64", "universal2")] + \
      [f"macosx_10_{n}_universal2" for n in range(16, 8, -1)]
# name: uv platform, PyTorch build, pip platform tags
RUNTIMES = {
    "linux-x64-cuda": ("x86_64-manylinux_2_28", "cu128", LINUX),
    "linux-x64-cpu": ("x86_64-manylinux_2_28", "cpu", LINUX),
    "win-x64-cuda": ("x86_64-pc-windows-msvc", "cu128", ["win_amd64"]),
    "win-x64-cpu": ("x86_64-pc-windows-msvc", "cpu", ["win_amd64"]),
    "osx-arm64": ("aarch64-apple-darwin", None, MAC),
}
OUTPUT = pathlib.Path(__file__).resolve().parent.parent / "src/Cuebot.Speech/Engines/VoxCpm2/voxcpm-pins.json"
USER_AGENT = "Cuebot pin updater"


def size_of(url):
    request = urllib.request.Request(url, method="HEAD", headers={"User-Agent": USER_AGENT, "Accept-Encoding": "identity"})
    with urllib.request.urlopen(request) as response:
        return int(response.headers["Content-Length"])


def run(*command):
    done = subprocess.run([str(c) for c in command], capture_output=True, text=True)
    if done.returncode != 0:
        sys.exit(f"{command[0]} failed:\n{done.stderr[-3000:]}")
    return done.stdout


def wheels(name, newest):
    uv_platform, backend, tags = RUNTIMES[name]
    with tempfile.TemporaryDirectory() as folder:
        folder = pathlib.Path(folder)
        (folder / "in.txt").write_text(PACKAGES)
        run("uv", "pip", "compile", folder / "in.txt", "--python-version", PYTHON, "--python-platform", uv_platform, "--only-binary", ":all:",
            "--index-strategy", "unsafe-best-match", "--exclude-newer", newest, "--no-annotate", "--no-header",
            *(["--torch-backend", backend] if backend else []), "-o", folder / "lock.txt")
        locked = (folder / "lock.txt").read_text().splitlines() + [VOXCPM]
        platforms = [part for tag in tags for part in ("--platform", tag)]
        # PyTorch's own builds ("+cu128") come from its index, everything else from PyPI, which lists every SHA-256.
        found = []
        for own in (True, False):
            wanted = [line for line in locked if ("+" in line) == own]
            if not wanted:
                continue
            (folder / "want.txt").write_text("\n".join(wanted) + "\n")
            run("uvx", "pip", "install", "--dry-run", "--ignore-installed", "--no-deps", "--only-binary=:all:", "--python-version", PYTHON,
                *platforms, "--target", folder / "none", *(["--index-url", f"https://download.pytorch.org/whl/{backend}"] if own else []),
                "--report", folder / "report.json", "-r", folder / "want.txt")
            report = json.loads((folder / "report.json").read_text())
            for item in report["install"]:
                url, archive = item["download_info"]["url"], item["download_info"]["archive_info"]
                if "hashes" not in archive:
                    sys.exit(f"The index gives no SHA-256 for {url}")
                # pip is sent to one of the servers behind download.pytorch.org; the address itself is the lasting one.
                url = url.replace("https://download-r2.pytorch.org/", "https://download.pytorch.org/")
                found.append((url, archive["hashes"]["sha256"]))
    with concurrent.futures.ThreadPoolExecutor(16) as pool:
        sizes = list(pool.map(lambda w: size_of(w[0]), found))
    return [{"url": url, "sha256": sha, "size": size} for (url, sha), size in sorted(zip(found, sizes))]


def model_file(name):
    url = f"https://huggingface.co/{MODEL}/resolve/{MODEL_REVISION}/{name}"
    api = f"https://huggingface.co/api/models/{MODEL}/paths-info/{MODEL_REVISION}"
    request = urllib.request.Request(api, data=json.dumps({"paths": [name]}).encode(), headers={"User-Agent": USER_AGENT, "Content-Type": "application/json"})
    with urllib.request.urlopen(request) as response:
        info = json.load(response)[0]
    if "lfs" in info:  # the big files: Hugging Face knows their SHA-256
        return {"url": url, "sha256": info["lfs"]["oid"], "size": info["lfs"]["size"]}
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": USER_AGENT})) as response:
        data = response.read()
    return {"url": url, "sha256": hashlib.sha256(data).hexdigest(), "size": len(data)}


def main():
    newest = sys.argv[1] if len(sys.argv) > 1 else datetime.date.today().isoformat()
    with concurrent.futures.ThreadPoolExecutor(5) as pool:
        runtimes = dict(zip(RUNTIMES, pool.map(lambda n: wheels(n, newest), RUNTIMES)))
    pins = {"python": PYTHON, "modelRevision": MODEL_REVISION, "model": [model_file(f) for f in MODEL_FILES], "runtimes": runtimes}
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(json.dumps(pins, indent=1) + "\n")
    print(f"model: {sum(f['size'] for f in pins['model']) / 1e9:.2f} GB")
    for name, files in runtimes.items():
        print(f"{name}: {len(files)} files, {sum(f['size'] for f in files) / 1e9:.2f} GB")


if __name__ == "__main__":
    main()
