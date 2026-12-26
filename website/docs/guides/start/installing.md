---
description: "Install Cuebot, a free stream bot, on Windows, Mac or Linux (AppImage, Flatpak or tarball), step by step, and start it for the first time."
---

# Installing Cuebot

This page shows you how to download Cuebot and start it for the first time, on Windows, Mac or Linux. Cuebot is one
download. You do not need to install anything else first.

## Pick your download

**[Where to get Cuebot](get-cuebot.md)** lists the right file for your computer (and your phone). Download it from the
[releases page](https://github.com/TechDaddyKB/cuebot/releases/latest), under **Assets**.

!!! warning "Experimental"
    Cuebot for Mac is new. See [What's experimental](../help/experimental.md).

## Windows

1. Download `Cuebot-win-x64.zip`.
2. Right-click the zip and choose **Extract All**. Put it in a folder of its own that you will keep, like
   `Documents\Cuebot`. Do not start Cuebot from inside the zip.
3. Open the folder and double-click `Cuebot.exe`.

A folder that holds only Cuebot also lets Cuebot [update itself](updating.md) later.

!!! note "\"Windows protected your PC\""
    `Cuebot.exe` is signed, but Windows may still warn you while Cuebot is new and Windows does not know it yet
    (Microsoft calls this [SmartScreen reputation](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)).
    Click **More info**, then **Run anyway**.

<!-- SHOT-NEEDED: Windows SmartScreen "Windows protected your PC" with More info opened (Run anyway visible) -->

## Mac

You need macOS 15 (Sequoia) or newer. Not sure which chip your Mac has? Open the Apple menu and click
**About This Mac**: "Chip Apple M…" means Apple silicon, "Processor … Intel" means Intel
([Apple's help](https://support.apple.com/en-us/116943)).

1. Download the `.dmg` for your Mac and open it.
2. Drag **Cuebot** onto the **Applications** folder next to it.
3. Open **Applications** and double-click **Cuebot**.
4. macOS asks once whether you want to open an app you downloaded from the internet. Click **Open**.

Cuebot is signed, and notarized (checked) by Apple, so that question is the only one
([Apple's help](https://support.apple.com/en-us/102445)).

<!-- SHOT-NEEDED: macOS first-open prompt ("Cuebot" is an app downloaded from the Internet) -->

When you turn on Voice Control, macOS asks whether Cuebot may use the microphone. Click **Allow**.

Hotkeys and the **Keyboard press** step need permission too: macOS asks for **Input Monitoring** and
**Accessibility** the first time. See [Hotkeys](../actions/hotkeys.md).

!!! note "After updating on a Mac"
    Cuebot is signed since 1.0.5. Coming from 1.0.4 or older, macOS sees it as a new app once. If hotkeys or
    key presses stop working after that update while **System Settings > Privacy & Security** still shows Cuebot turned
    on, open **Input Monitoring** and **Accessibility** and turn Cuebot off and on again there, or remove it and add it
    again ([Apple's help](https://support.apple.com/guide/mac-help/mh43185/mac)). Allow the microphone again too, if
    Cuebot asks.

!!! note "Notifications on a Mac"
    Cuebot's system notifications on a Mac come from **Script Editor** (a helper that is part of macOS). If none
    show up, open **System Settings > Notifications > Script Editor** and allow them. Or let Cuebot show its own
    notifications instead: in the left rail click **Automation**, then **Hotkeys**, scroll down to the **Desktop**
    section and set **Notifications appear** to **In-app**.

## Linux

### AppImage

1. Download `Cuebot-x86_64.AppImage`.
2. Make it runnable. In most file managers: right-click it, open **Properties** and tick the box that allows running
   it as a program (the wording depends on your desktop). Or type this in a terminal
   ([AppImage quick start](https://docs.appimage.org/introduction/quickstart.html)):

    ```bash
    chmod +x Cuebot-x86_64.AppImage
    ./Cuebot-x86_64.AppImage
    ```

3. That is all. The first time it starts, Cuebot puts itself in your app menu, with its own icon. Next time you can
   start it from there. Did you move the file? Start it once from its new place, and the menu finds it again.

Do you want to know which files Cuebot adds, or remove them? See [the Linux page](../help/linux.md#the-appimage).

Does it not start? An AppImage needs FUSE. Install your distribution's `fuse3` (or `fuse`) package and try again.

### Flatpak

Install Cuebot from Cuebot's own Flatpak repository. Then it is updated with your other apps.

1. Open [io.github.cuebot.Cuebot.flatpakref](https://techdaddykb.github.io/cuebot/flatpak/io.github.cuebot.Cuebot.flatpakref)
   with your software center (GNOME Software, KDE Discover and so on), and click **Install**.
2. Or type this in a terminal:

    ```bash
    flatpak install --user https://techdaddykb.github.io/cuebot/flatpak/io.github.cuebot.Cuebot.flatpakref
    ```

Cuebot is not on Flathub, but it uses Flathub's runtime (the shared base that Flatpak apps run on). The repository
gets it from Flathub by itself.

!!! note "The downloaded `.flatpak` file"
    The releases page also has `Cuebot-x86_64.flatpak`, a file to install once. A Cuebot installed from that file
    **never updates**. Use it only when the repository does not work for you:
    `flatpak install --user Cuebot-x86_64.flatpak`. If it asks for Flathub, add Flathub first
    ([Flathub setup](https://flathub.org/setup)).

### Tarball (a plain folder)

```bash
tar -xzf Cuebot-<version>-linux-x64.tar.gz
./Cuebot-<version>-linux-x64/lib/Cuebot
```

On an ARM computer, use the `linux-arm64` file instead.

### Arch Linux

Cuebot's releases are prepared for the AUR as the packages `cuebot` and `cuebot-bin`. Look them up on the
[AUR](https://aur.archlinux.org/packages?K=cuebot). If they are there, install one with your AUR helper, like
`yay -S cuebot-bin`; your package manager then updates it. If they are not there, use the AppImage, the Flatpak or the
tarball above.

Linux has a few extras, like sound players and the Stream Deck. See the [Linux page](../help/linux.md).

## What next?

- [Your first five minutes](first-five-minutes.md): sign in, connect OBS and make your first command.
- [Updating Cuebot](updating.md): how to get the next version.
