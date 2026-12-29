# Contributing to Cuebot

Thanks for helping. Bug reports, feature ideas and pull requests are all welcome.

- **Bugs and ideas:** open an [issue](https://github.com/TechDaddyKB/cuebot/issues/new/choose). The templates ask for
  what we need to reproduce a problem.
- **Security problems:** do not open a public issue. See [SECURITY.md](SECURITY.md).
- **Questions about using Cuebot:** start with the [documentation site](https://techdaddykb.github.io/cuebot/).
- **Help text and docs:** in-app help for triggers and sub-actions lives in `src/Cuebot.Core/Help`, the documentation
  site in `website/`. Both are written for streamers who are not programmers: see
  [docs/WRITING_HELP.md](docs/WRITING_HELP.md). A new trigger or sub-action needs its help, or the tests fail.
- **What was tried with the real thing:** edit `src/Cuebot.Core/Status/integrations-status.json`, which feeds the app's
  badges and the What's experimental page (how: [docs/WRITING_HELP.md](docs/WRITING_HELP.md#what-was-tried-the-badges-and-whats-experimental)).

## Clean room

Cuebot is written from scratch. It aims to work like Streamer.bot and Speaker.bot and can import Streamer.bot exports,
but no code, decompiled or otherwise, comes from either product. Contributions must follow the same rule: work only
from public documentation, public APIs and your own observations of how the software behaves. Do not paste, translate
or paraphrase code from closed-source products.

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/Cuebot.App
```

```bash
dotnet test Cuebot.slnx
```

On Windows, clone to a short folder (for example `C:\cb\cuebot`) or run `git config --global core.longpaths true`
first: some repository paths are long, and deep folders can pass Windows' 260-character path limit. A Windows build
copies only the Windows native libraries into `bin` (set `-p:CuebotLocalRuntimeFamily=` to keep every platform's).

Golden tests compare what the Streamer.bot import, imported actions and command handling give with files under
`tests/Cuebot.Tests/TestData/StreamerBotGolden`. After an intended change, run
`CUEBOT_UPDATE_GOLDEN=1 dotnet test tests/Cuebot.Tests --filter Golden` and review the diff of those files.
The rule matrices keep one action and one review item per line. Their default and filled inputs exercise different
paths through the same rules. Snapshots sort JSON object keys, keep array order, and normalize line endings and
generated IDs. The import header's clock value is fixed for comparison.

Linux tests that use Python or espeak-ng need `python3` and `espeak-ng` installed.

The mod portal's upload tests use Cuebot's own ffmpeg when `CUEBOT_FFMPEG_DIR` points at it. To build it, install `nasm`
and `pkg-config` (`brew install nasm pkgconf` on a Mac), then run
`tools/ffmpeg/build.sh <rid> artifacts/ffmpeg/<rid>`, for example with `osx-arm64`.

### Packages

```bash
pwsh tools/publish.ps1 -Runtimes win-x64
```

```bash
packaging/linux/build-appimage.sh linux-x64
```

```bash
packaging/linux/build-tarball.sh 0.1.0 linux-x64
```

```bash
flatpak-builder --user --install --force-clean build-dir packaging/flatpak/io.github.cuebot.Cuebot.yml
```

`tools/publish-helper.sh` (used by these scripts) adds the update helper. It is built with Native AOT, which needs clang
on Linux, Xcode's command line tools on macOS and the Visual C++ build tools on Windows; without them, and when building
for another operating system, it falls back to a larger single-file build.

A build made from source has no built-in sign-in apps, so each platform page asks for your own app (Twitch client ID,
Google Cloud project and so on). See [docs/BUILT_IN_APPS.md](docs/BUILT_IN_APPS.md) to build with your own.

## Layout

| Path | What |
| --- | --- |
| `src/Cuebot.Core` | Event bus, flow-tree model, action engine, variables, timers, storage, script API. No UI, no platforms. |
| `src/Cuebot.Twitch`, `Cuebot.YouTube`, `Cuebot.Kick`, `Cuebot.Rumble` | Platform modules. |
| `src/Cuebot.Obs`, `Cuebot.StreamApps` | OBS Studio, Streamlabs Desktop and other stream apps. |
| `src/Cuebot.Speech`, `Cuebot.VoiceControl` | Text-to-speech engines and the queue; speech recognition. |
| `src/Cuebot.StreamDeck`, `Cuebot.Midi`, `Cuebot.Controllers`, `Cuebot.Elgato`, `Cuebot.GoXlr`, `Cuebot.WaveLink` | Devices. |
| `src/Cuebot.Donations`, `Cuebot.Integrations`, `Cuebot.Webhooks`, `Cuebot.Relay`, `Cuebot.Discord` | Donation services, other integrations, incoming webhooks, the streamer's own Discord bot. |
| `src/Cuebot.Server`, `Cuebot.Remote` | Local WebSocket/HTTP/UDP servers and links between Cuebot instances. |
| `src/Cuebot.Scripting` | C# and Python script runners. |
| `src/Cuebot.Assistant` | The Assistant page: AI providers working through Cuebot's MCP tools ([docs/ASSISTANT.md](docs/ASSISTANT.md)). |
| `src/Cuebot.Update`, `Cuebot.Update.Core` | `cuebot-update`, the helper that swaps the program folder during an update (Native AOT), and the state file it shares with Cuebot. |
| `src/Cuebot.Update.Release` | Signed release manifests and channel indexes (`tools/update-key` makes them). |
| `src/Cuebot.App` | Avalonia UI and composition root. |
| `tests/*` | xunit tests per project. `Cuebot.UiTests` renders every page headlessly and writes screenshots. |
| `clients/` | Cuebot Companion, the phone and tablet app (`android/`, `ios/`). |
| `services/portal/` | The shared mod portal relay (Cloudflare Worker) and the portal's web UI, which builds into `src/Cuebot.Portal/Web`. |
| `services/relay/` | Optional self-hosted Cloudflare Worker that forwards webhooks to Cuebot. |
| `services/report/` | The Cloudflare Worker that turns "Send report" into GitHub issues. |
| `plugins/streamdeck/`, `plugins/streamcontroller/` | The Elgato Stream Deck plugin and the StreamController plugin (Linux). |
| `packaging/` | AppImage, Flatpak (with its repository), AUR, desktop and metainfo files, icons. |
| `tools/` | Publish and live-test scripts, the ffmpeg build, icon generators, docs screenshot helpers. |
| `website/` | The user guide (MkDocs), published to GitHub Pages. |
| `docs/` | Contributor and maintainer docs; design plans and research are in `docs/design/`. |

Each module registers its triggers, sub-actions and script functions through one `AddXxx()` call; see
[docs/MODULE_GUIDE.md](docs/MODULE_GUIDE.md). Protocol notes for each integration live in a `PROTOCOL.md` beside its
code.

## Tests

- Unit and UI tests run with `dotnet test Cuebot.slnx`. Keep them green; add a test that fails without your change.
- CI skips what a change cannot affect: Cuebot is not built for one that only touches `docs/` or the root README,
  CONTRIBUTING and SECURITY. For one that only touches `website/` too, it runs the tests that read those pages and builds
  the site. The CodeQL scan of the iOS app needs a change in `clients/ios/`. A release always runs everything. The rules
  are in `.github/scripts/changes.sh`. When a required check fails on a pull request, its other checks stop: fix the
  failure and push, or re-run the stopped ones.
- Live tests against real services are opt-in and never run in CI: see [docs/LIVE_TESTING.md](docs/LIVE_TESTING.md).

## Pull requests

- Keep each pull request to one change, with a clear description of what changed and why.
- Match the style of the surrounding code; no unrelated reformatting.
- Update the docs when behaviour changes.
- By contributing you agree that your work is licensed under the project's [MIT license](LICENSE).

## Python runtime pin

Cuebot installs one exact python-build-standalone build per platform, checked against SHA-256 sums in
`src/Cuebot.Scripting/Python/PinnedPython.cs`. To move to a newer build, run `tools/update-python-pin.py [release-tag]`
and paste its output into that file. `CUEBOT_TEST_PYTHON_INSTALL=1 dotnet test tests/Cuebot.Scripting.Tests` then
downloads and installs the new build for real.

## Releases (maintainers)

Push a tag such as `v0.1.0`. The release workflow builds and tests everything, publishes a GitHub release (Windows
zip, AppImage, Flatpak, Linux tarballs) and prepares the AUR `PKGBUILD`/`.SRCINFO` files, pushing them to the AUR when
the repository has an `AUR_SSH_PRIVATE_KEY` secret. Windows packages are code-signed with Azure Artifact Signing when the signing environment is
set up; see [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md). The tag must be the `<Version>` in `Directory.Build.props`. Give the Stream Deck plugin the same version (`manifest.json`, `package.json`, `package-lock.json` in `plugins/streamdeck`): the Stream Deck app ignores a file with the version it already has. Add the version to `packaging/linux/io.github.cuebot.Cuebot.metainfo.xml` too: software centers show the newest one there. Write the phone apps' notes in
`clients/android/release-notes/<version>.txt` (at most 500 characters) and `clients/ios/release-notes/<version>.txt`. In the
guides, rename "Next version" in `whats-new.md`, empty `guides_ahead_of_release` in `website/mkdocs.yml`, and take "next
version" and the old page names out of `README.md` and `website/docs/index.md`. Releases carry a signed list of their files, and installed
Cuebots are offered them in stages: see [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md#update-signing-key). A tag with a hyphen (`v0.1.0-rc.1`) is a release candidate: a
GitHub pre-release, and nothing goes to the AUR. CI also smoke-tests every Linux package on a headless Wayland
compositor and on X11.
