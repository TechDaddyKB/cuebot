# Third-party notices

Cuebot is MIT licensed (see [LICENSE](LICENSE)). It ships with, or downloads on demand, the components below.
Each keeps its own license; full license texts are available from the linked projects and inside the NuGet packages.

## Bundled libraries

| Component | Used for | License |
|---|---|---|
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) (Avalonia, Desktop, Wayland, Themes.Fluent) | UI framework | MIT |
| [Inter font](https://github.com/rsms/inter) (via Avalonia.Fonts.Inter) | UI font | SIL Open Font License 1.1 |
| [Lucide icons](https://lucide.dev) 1.56.0 (converted into Styles/Icons.axaml by tools/icons/lucide.py) | Interface icons | ISC; icons derived from [Feather](https://github.com/feathericons/feather) MIT |
| [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit) | Code editor | MIT |
| [TextMateSharp](https://github.com/danipen/TextMateSharp) (via AvaloniaEdit.TextMate) and its bundled grammars/themes | Syntax highlighting | MIT; grammars and themes keep their own (mostly MIT) licenses |
| [SkiaSharp](https://github.com/mono/SkiaSharp) / Skia (via Avalonia, and directly for Stream Deck key images) | Rendering | MIT / BSD-3-Clause |
| [HarfBuzzSharp](https://github.com/mono/SkiaSharp) / HarfBuzz (via Avalonia) | Text shaping | MIT / Old MIT |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MVVM helpers | MIT |
| [Microsoft.Extensions.DependencyInjection](https://github.com/dotnet/runtime) | Dependency injection | MIT |
| [Roslyn scripting](https://github.com/dotnet/roslyn) (Microsoft.CodeAnalysis.CSharp.Scripting) | C# execute-code sub-actions | MIT |
| [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) | Available to C# code, as in Streamer.bot | MIT |
| [System.Speech](https://github.com/dotnet/runtime) | Windows SAPI voices and Windows speech recognition (voice control) | MIT |
| [SoundFlow](https://github.com/LSXPrime/SoundFlow) | Audio playback and capture | MIT |
| [miniaudio](https://github.com/mackron/miniaudio) (native library inside SoundFlow) | Audio backend | MIT No Attribution or public domain (Unlicense), at your choice |
| [NVorbis](https://github.com/NVorbis/NVorbis) | Ogg Vorbis decoding | MIT |
| [SharpZipLib](https://github.com/icsharpcode/SharpZipLib) | Unpacking `.tar.bz2` voice packages | MIT |
| [Grpc.Net.Client](https://github.com/grpc/grpc-dotnet) | YouTube live chat stream (gRPC) | Apache-2.0 |
| [Google.Protobuf](https://github.com/protocolbuffers/protobuf) | YouTube live chat stream messages | BSD-3-Clause |
| YouTube `stream_list.proto` (from Google's [Streaming Live Chat](https://developers.google.com/youtube/v3/live/streaming-live-chat) guide, compiled into the YouTube module) | YouTube live chat stream definition | Apache-2.0 |
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) | The mod log database (`modlog.db`) | MIT |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) (bundle_e_sqlite3, via Microsoft.Data.Sqlite) | SQLite bindings | Apache-2.0 |
| [SQLite](https://sqlite.org) (native e_sqlite3 library inside SQLitePCLRaw) | The mod log database | Public domain |
| [LiteDB](https://github.com/litedb-org/LiteDB) | Reading the databases of a Streamer.bot folder (import) | MIT |
| [BouncyCastle.Cryptography](https://github.com/bcgit/bc-csharp) | Ed25519 verification of Throne webhooks | MIT |
| [SDL3](https://github.com/libsdl-org/SDL) (native SDL3.dll / libSDL3.so) | Game-controller input | zlib; the HIDAPI code built into it: BSD-style or the original HIDAPI licence, at your choice |
| [ppy.SDL3-CS](https://github.com/ppy/SDL3-CS) (only the prebuilt SDL3 native libraries from this package are shipped) | Packaging of the SDL3 builds | MIT |
| [Whisper.net](https://github.com/sandrohanea/whisper.net) (Whisper.net, Runtime, Runtime.NoAvx, Runtime.Metal) | Voice control speech-to-text | MIT |
| [whisper.cpp](https://github.com/ggml-org/whisper.cpp) / ggml (native libraries inside the Whisper.net runtimes) | Voice control speech-to-text | MIT |
| [Microsoft.Extensions.AI.Abstractions](https://github.com/dotnet/extensions) (dependency of Whisper.net) | — | MIT |
| [.NET runtime](https://github.com/dotnet/runtime) (self-contained builds) | Runtime | MIT |
| [jQuery](https://jquery.com) 3.7.1 (`src/Cuebot.Server/Overlays/Runtime/jquery-3.7.1.min.js`, unmodified, sha256 `/JqT3SQfawRcv/BIHPThkBvs0OEvtFFmqPF/lYI/Cxo=`) | Preloaded for overlay widgets, as StreamElements does | MIT, © OpenJS Foundation and other contributors |

### FFmpeg (separate programs)

The `ffmpeg` folder next to Cuebot holds `ffmpeg` and `ffprobe`, built by
[tools/ffmpeg/build.sh](tools/ffmpeg/build.sh) and used only to check and clean files mods upload through the mod portal.
They are separate programs that Cuebot starts; Cuebot does not link to them. They are licensed under the
**GNU Lesser General Public License 2.1 or later** (no GPL or non-free parts are enabled): the license text and the
exact sources and configure options are in `ffmpeg/LICENSE.txt` and `ffmpeg/SOURCES.txt`, and the build script in this
repository rebuilds them from those sources. You may replace them with your own build.

| Component (statically linked into those programs) | License |
|---|---|
| [FFmpeg](https://ffmpeg.org) 9.0.2 (libavcodec, libavformat, libavfilter, libswscale, libswresample, libavutil) | LGPL-2.1-or-later |
| [libvpx](https://chromium.googlesource.com/webm/libvpx) 1.17.0 | BSD-3-Clause |
| [Opus](https://opus-codec.org) 1.6.1 | BSD-3-Clause |
| [libwebp](https://chromium.googlesource.com/webm/libwebp) 1.6.0 | BSD-3-Clause |
| [LAME](https://lame.sourceforge.io) 3.100 | LGPL-2.0-or-later |
| [zlib](https://zlib.net) 1.4 | zlib |

The Arch source package (`cuebot`) uses the system's `ffmpeg` instead, when installed.

## System libraries used, not bundled

| Component | Used for | License |
|---|---|---|
| [alsa-lib](https://github.com/alsa-project/alsa-lib) (libasound.so.2, Linux; loaded at runtime from the system or Flatpak runtime) | MIDI in/out through the ALSA sequencer | LGPL-2.1-or-later (dynamically linked) |
| WinMM (winmm.dll, part of Windows) | MIDI in/out on Windows | Windows component |

## Downloaded on demand

| Component | When | License |
|---|---|---|
| [python-build-standalone](https://github.com/astral-sh/python-build-standalone) | The first time a Python execute-code sub-action needs the built-in interpreter, and when you press **Get voice engine** or download your first Piper, Kokoro, Kitten or Matcha voice (a separate copy for the voice engine): a pinned CPython build, checked against a SHA-256 sum compiled into Cuebot | Python Software Foundation License, plus the licenses of the libraries it bundles (OpenSSL, SQLite, libffi, zlib, …) listed in the distribution |
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 2.0.3 (`sherpa-onnx` and `sherpa-onnx-core` wheels, with [ONNX Runtime](https://github.com/microsoft/onnxruntime) inside) | When you press **Get voice engine** or download your first voice: speaks Piper, Kokoro, Kitten and Matcha voices, in the voice engine's own process; wheels checked against SHA-256 sums compiled into Cuebot (`VoiceEnginePins`) | Apache-2.0; ONNX Runtime MIT |
| [piper-phonemize](https://github.com/csukuangfj/piper-phonemize) 1.6.1 with [espeak-ng](https://github.com/espeak-ng/espeak-ng) inside | When you press **Get voice engine** or download your first voice: turns text into phonemes for Piper and Kokoro voices. It only runs inside the voice engine's own Python process; Cuebot never loads it | GPL-3.0 (piper-phonemize and espeak-ng) |
| [Piper](https://github.com/rhasspy/piper) 2023.11.14-2 program (with espeak-ng and ONNX Runtime inside) | Installed by Cuebot 1.0.6 and earlier; still used for older Piper voices until the voice engine is installed. Runs as a separate program | MIT; espeak-ng inside it GPL-3.0; ONNX Runtime MIT |
| [HiFi-GAN v2 vocoder](https://github.com/k2-fsa/sherpa-onnx/releases/tag/vocoder-models) (`hifigan_v2.onnx`) | When you download or import a Matcha voice without one: added to the voice's folder, checked against sherpa-onnx's published SHA-256 | MIT (HiFi-GAN) |
| [VoxCPM2](https://huggingface.co/openbmb/VoxCPM2) voice model and the [`voxcpm`](https://github.com/OpenBMB/VoxCPM) 2.0.3 Python package | When you click **Install** on the VoxCPM2 card; every file checked against SHA-256 sums compiled into Cuebot (`voxcpm-pins.json`). It runs in its own process with a separate copy of Python (see python-build-standalone) | Apache-2.0 |
| [PyTorch](https://pytorch.org) and torchaudio | With VoxCPM2, from PyTorch's own server | BSD-3-Clause, plus the licenses of the libraries inside |
| NVIDIA CUDA libraries (`nvidia-*` packages) | With VoxCPM2, only with the choice for an NVIDIA graphics card; downloaded from PyPI or PyTorch's own server, never shipped by Cuebot | NVIDIA's own license (CUDA Toolkit EULA) |
| The other Python packages VoxCPM2 needs (listed in `voxcpm-pins.json`), such as [Transformers](https://github.com/huggingface/transformers), NumPy and SciPy | With VoxCPM2, from PyPI | Each package's own license |
| Voices from [Piper's voice collection](https://huggingface.co/rhasspy/piper-voices), [sherpa-onnx's voice packages](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models) or anywhere else | When you download or import them | Each voice's own license (see its model card) |
| [Whisper models](https://huggingface.co/ggerganov/whisper.cpp) (ggml conversions of OpenAI's Whisper) | When you click Download in Voice Control → Settings; saved in the data folder (`models/whisper`) and checked against a SHA-256 sum | MIT |
| Python packages installed with the library manager | When you install them | Each package's own license |

## Online services

Cuebot talks to third-party services (Twitch, YouTube, Kick, Rumble, OBS Studio, TTS providers and others) through their
public APIs, using the user's own accounts and keys. Their terms of service apply to that use. Cuebot is not affiliated
with or endorsed by any of them, nor with Streamer.bot or Speaker.bot.
