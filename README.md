<p align="center">
  <img src="packaging/icons/cuebot-256.png" alt="Cuebot" width="112">
</p>

<h1 align="center">Cuebot</h1>

<p align="center">
  Streaming automation for Twitch, YouTube, Kick and Rumble, in one desktop app for Windows, macOS and Linux.
</p>

<p align="center">
  <a href="https://github.com/TechDaddyKB/cuebot/releases"><img alt="Latest release" src="https://img.shields.io/github/v/release/TechDaddyKB/cuebot?label=release"></a>
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/github/license/TechDaddyKB/cuebot"></a>
  <a href="https://techdaddykb.github.io/cuebot/"><img alt="Docs" src="https://img.shields.io/badge/docs-techdaddykb.github.io-blue"></a>
</p>

<p align="center">
  <img src="docs/images/actions.png" alt="Building an action in Cuebot" width="860">
</p>

Cuebot runs on your computer. You build **actions** ("switch to the BRB scene, play a sound and post a message") and
choose what **triggers** them: a chat command, a follow, a raid, a channel-point redemption, a donation, a key press,
a Stream Deck button or a timer. Text-to-speech, chat moderation and your stream gear live in the same app.

> **Cuebot 1.1.1 is here: say "Hey Cuebot!"** Ask it to make a clip or switch scenes, or give it a voice of your own. It
> also updates itself. See [What's new](https://techdaddykb.github.io/cuebot/guides/start/whats-new/). If something
> doesn't work the way the guides say, please [tell us](https://github.com/TechDaddyKB/cuebot/issues/new/choose).
>
> **Coming next:** a simpler menu, a simple view for new streamers, and phone apps made for every phone and tablet. The
> pictures here and [the guides](https://techdaddykb.github.io/cuebot/guides/start/whats-new/#next-version) already show it.

## What it does

- **Simple to start.** A new Cuebot shows only what most streamers need; **Show everything** brings the rest. Your
  first action, chat command, reminder or overlay asks only what it needs. *(Next version)*
- **Actions and triggers.** Build each action as a list of steps or as a flowchart, with real branching (If/Else,
  Switch, loops). Chat commands, timers, queues, variables and per-viewer points are built in.
- **All your platforms.** Sign in to Twitch, YouTube, Kick and Rumble. Read every chat in one place, react to events
  and moderate (delete, time out, ban).
- **OBS and stream apps.** Switch scenes, show sources, start the stream or a recording from an action. Works with
  OBS Studio, Streamlabs Desktop, Meld Studio, Lumia Stream, PolyPop and more.
- **Overlays and alerts.** Overlays for OBS with an alert box, chat box, goal bars, credits, polls and more, a
  designer, StreamElements and Streamlabs custom widgets, and a community gallery.
- **Text-to-speech.** Read chat and alerts aloud with Windows voices, espeak-ng, Piper (free and offline), OpenAI,
  ElevenLabs, Azure, Google, Amazon Polly, IBM Watson and others, with voice aliases, filters and a queue.
- **"Hey Cuebot!"** Say its name and ask: make a clip, start a recording, switch scenes or run an action. Your voice is
  turned into words on your own computer.
- **Donations and integrations.** Streamlabs, StreamElements, Ko-fi and other tips; VTube Studio, Voicemod, Crowd
  Control, heart-rate monitors and incoming webhooks; your own Discord bot (posts, roles, slash commands).
- **VTuber apps.** veadotube, PNGTuber Remix, RahiTuber, VNyan, Warudo, VRChat, nizima LIVE, Animaze and VMC apps
  such as VSeeFace.
- **Music and media requests.** Show the song you play (any player on Windows and Linux, or Spotify), react when it
  changes, take Spotify song requests with a `!sr` command, or let viewers queue YouTube videos on your overlay.
- **Community.** Points, a points store, giveaways, polls and predictions on every platform, quotes and credits.
  Top spenders per stream, day, week, month or year, or (next version) between dates you choose, across every
  platform and in your own currency. Subathon timers that events add time to, and points goals with steps.
- **Your gear.** Stream Deck (with or without the Elgato software), browser button decks for your phone, MIDI
  controllers, game controllers, Elgato lights, GoXLR and Wave Link can trigger actions or be controlled by them.
- **Scripting.** C# and Python steps for anything custom, plus a Streamer.bot-compatible WebSocket API, an HTTP and
  REST API, a Speaker.bot-compatible API and an MCP server for AI apps.
- **Setup help.** A built-in assistant can set things up for you, using the AI service you choose, or a free model
  on your own computer through Ollama (smaller and less reliable; see the docs).
- **Coming from Streamer.bot?** Choose your Streamer.bot folder or one of its backups, and Cuebot brings your setup
  across, also to Linux and Mac. A Streamer.bot import string works too. See [how the two compare](https://techdaddydigital.com/cuebot/vs-streamer-bot/).

Some integrations are built and unit-tested but not yet tried against the real app or service (for example the
Discord bot, Spotify, VRChat and most cloud voices). The docs mark them; see
[What's experimental](https://techdaddykb.github.io/cuebot/guides/help/experimental/).

<p align="center">
  <img src="docs/images/speech.png" alt="Text-to-speech: voice engines on your computer and in the cloud" width="420">
  <img src="docs/images/twitch.png" alt="Signing in to Twitch" width="420">
</p>

## Download

Get the latest build from the [releases page](https://github.com/TechDaddyKB/cuebot/releases).

| System | Download | How to run |
| --- | --- | --- |
| Windows 10/11 (64-bit) | `Cuebot-win-x64.zip` | Unzip to a folder you keep, then run `Cuebot.exe`. |
| Linux (x86-64) | `Cuebot-x86_64.AppImage` | `chmod +x Cuebot-x86_64.AppImage`, then run it. |
| Linux (x86-64), Flatpak | [Cuebot's Flatpak repository](https://techdaddykb.github.io/cuebot/guides/start/installing/#flatpak) | `flatpak install --user https://techdaddykb.github.io/cuebot/flatpak/io.github.cuebot.Cuebot.flatpakref` |
| Linux (x86-64 or ARM64) | `Cuebot-<version>-linux-<arch>.tar.gz` | Extract and run `Cuebot`. |
| macOS 15+, Apple silicon or Intel (experimental) | `Cuebot-macos-<arm64\|x64>.dmg` | Drag Cuebot to Applications. |

Nothing else needs to be installed: each download includes everything it needs. The Mac build is signed, and notarized
by Apple. Cuebot is not on the AUR or Flathub yet.

**Phone app:** Cuebot Companion runs your actions, shows chat and events, and lets mods help, from a phone or tablet.
It is on the [App Store](https://apps.apple.com/us/app/cuebot-companion/id6835937932) for iPhone and iPad, and on
[Google Play](https://play.google.com/store/apps/details?id=digital.techdaddy.cuebot.companion) for Android. The
releases page also has it as `Cuebot-Companion-<version>.apk`.

[Where to get Cuebot](https://techdaddykb.github.io/cuebot/guides/start/get-cuebot/) lists every place to get it, and
what is signed.

The [installation guide](https://techdaddykb.github.io/cuebot/guides/start/installing/) covers Windows SmartScreen, Linux
desktop integration and updating.

## Getting started

1. Start Cuebot and open **Connect** (**Platforms** in 1.1.1). Click **Sign in** for each platform you stream on.
2. Open **Connect > OBS & Stream Apps** (**Apps** in 1.1.1) and connect OBS (or your stream app).
3. Open **Automation > Actions**, create an action, add a few steps and a trigger, and press **Run** to try it.

The [documentation site](https://techdaddykb.github.io/cuebot/) walks through each part, from your first chat command to
backups and Linux setup.

## Your data

Cuebot keeps its settings, actions and sign-ins on your computer; sign-ins are stored encrypted. It has no analytics or
telemetry and talks to a service only when you connect it. The [privacy policy](https://techdaddydigital.com/privacy/)
lists exactly what goes where.

## Help and feedback

- **Something broken or missing?** [Open an issue](https://github.com/TechDaddyKB/cuebot/issues/new/choose).
  Settings > Support builds a report with your log, removes tokens and keys, and opens the issue for you.
- **Security problem?** Please report it privately: see [SECURITY.md](SECURITY.md).
- **Want to help build it?** See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

Cuebot is free and open source under the [MIT license](LICENSE). It includes third-party components under their own
licenses; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Cuebot is made by [Tech Daddy Digital](https://techdaddydigital.com/cuebot/). It is not affiliated with or endorsed
by Streamer.bot, Speaker.bot, Twitch, YouTube, Kick, Rumble, OBS or any other product it works with; their names are
used only to say what Cuebot is compatible with.
