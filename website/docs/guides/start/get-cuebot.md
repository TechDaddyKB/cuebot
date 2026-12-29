---
description: "Every place to download Cuebot: Windows, Mac and Linux, and the Cuebot Companion phone app for Android and iPhone."
---

# Where to get Cuebot

This page lists every place you can get Cuebot, for your computer and your phone. The other pages point here, so this
is the list to trust.

**Newest release: 1.2.1** (29 December 2026). This list was last checked on 29 December 2026.

## For your computer

All of these (except the Flatpak repository) are on the [releases page](https://github.com/TechDaddyKB/cuebot/releases/latest), under **Assets**.

| Your computer | File to download | Signed? |
| --- | --- | --- |
| Windows 10 or 11 (64-bit) | `Cuebot-win-x64.zip` | Yes. Windows may still warn you while Cuebot is new: see [Windows](installing.md#windows). |
| Mac with Apple silicon (M1 or newer), macOS 15 or newer | `Cuebot-macos-arm64.dmg` | Yes: signed, and checked (notarized) by Apple, since 1.0.5. |
| Mac with an Intel chip, macOS 15 or newer | `Cuebot-macos-x64.dmg` | Yes, the same. |
| Linux (most people) | `Cuebot-x86_64.AppImage` | No |
| Linux, with Flatpak | Cuebot's own Flatpak repository: [io.github.cuebot.Cuebot.flatpakref](https://techdaddykb.github.io/cuebot/flatpak/io.github.cuebot.Cuebot.flatpakref), which keeps it up to date. `Cuebot-x86_64.flatpak` on the releases page installs once and never updates. Cuebot is not on Flathub. See [Flatpak](installing.md#flatpak). | The repository is signed. |
| Linux, ARM computer or if you prefer a plain folder | `Cuebot-<version>-linux-arm64.tar.gz` or `...-linux-x64.tar.gz` | No |
| Arch Linux (AUR) | The packages `cuebot` and `cuebot-bin`, if the [AUR](https://aur.archlinux.org/packages?K=cuebot) has them. If not, use one of the Linux files above. See [Arch Linux](installing.md#arch-linux). | - |
| Elgato Stream Deck app (Windows or Mac) | `io.github.cuebot.streamdeck.streamDeckPlugin`: the [Cuebot plugin](../apps/stream-deck.md) | - |
| StreamController (Linux) | `Cuebot-StreamController-plugin.zip`: the [StreamController plugin](../apps/streamcontroller.md) | - |

[Installing Cuebot](installing.md) shows what to do with the file, step by step.

## For your phone or tablet

This is [Cuebot Companion](../mods/phone-app.md), the phone app. It is free.

| Your device | Where to get it |
| --- | --- |
| iPhone or iPad, iOS or iPadOS 18 or newer | [Cuebot Companion on the App Store](https://apps.apple.com/us/app/cuebot-companion/id6835937932) |
| Android 10 or newer | [Cuebot Companion on Google Play](https://play.google.com/store/apps/details?id=digital.techdaddy.cuebot.companion) |
| Android, without Google Play | `Cuebot-Companion-<version>.apk` from the [releases page](https://github.com/TechDaddyKB/cuebot/releases/latest). See [Installing the APK](../mods/phone-app.md#get-the-app). |

!!! tip "Full releases and test versions"
    The release marked **Latest** is the one for most people. Releases marked **Pre-release** are test versions; skip
    those unless you want to try new things early.
