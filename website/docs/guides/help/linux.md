---
description: "Running Cuebot, a stream bot, on Linux: Wayland and X11, the tray icon, sound, Stream Deck permissions, and the AppImage in your app menu."
---

# Linux

Cuebot runs on Linux as a normal app: no Windows emulator needed. This page covers the few things that are different.

How to install: see [Installing Cuebot](../start/installing.md#linux).

## Wayland and X11

Linux desktops draw windows in one of two ways: the newer **Wayland**, or the older **X11**. Cuebot uses Wayland when
your desktop has it, and X11 otherwise.

If Wayland does not work, or no window shows up within 20 seconds, Cuebot restarts itself once using X11. That only
happens when your desktop also offers X11 (most Wayland desktops do, through XWayland) and you did not choose Wayland
yourself. **Settings** › **Settings** › **About** › card **About Cuebot** › **Display backend** says which one it uses,
and so does the log.

You can choose yourself:

- start Cuebot with `--backend=wayland` or `--backend=x11` (write it with `=`; see
  [Command-line options](command-line-options.md)), or
- set the environment variable `CUEBOT_BACKEND=wayland` or `CUEBOT_BACKEND=x11`.

`CUEBOT_WAYLAND_TIMEOUT` changes the 20-second wait (in seconds).

## The tray icon

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Settings** › **General** (a sub-page, listed under the page name) › card
    **Window and tray**.

![The Window and tray card: Show an icon in the system tray, Closing the window keeps Cuebot running in the tray, Start minimized](../../assets/shots/help/card-settings-window-and-tray.png)

The **tray** is the row of small icons in your desktop's panel. Cuebot puts its icon there. KDE Plasma, Cinnamon, XFCE,
waybar and most other panels show it. Plain GNOME needs the extension
[AppIndicator and KStatusNotifierItem Support](https://extensions.gnome.org/extension/615/appindicator-support/).

If your desktop has no tray, Cuebot minimizes its window instead of hiding it, so you never lose it. The card then says
"No system tray was found". Starting Cuebot again always brings the window back.

Right-click the icon for its menu: show or hide the window, switch [profile](../platforms/profiles.md), or quit. The menu
does not list your apps and services, unless you want it to. On the same card, under **Show in the tray icon's menu**,
tick one or both:

- **Apps and services that are connected**, like `Twitch: Connected`.
- **Apps and services that are not connected**, like `OBS: Error`. Only the ones you set up are listed.

## Quitting

Logging out, or closing the terminal you started Cuebot from, closes Cuebot properly and saves everything, just like
**Quit Cuebot** in the tray menu.

## Sound and speech

- Cuebot plays sound by itself. If you hear nothing, install one of these sound players: `pw-play` (PipeWire),
  `paplay` (PulseAudio) or `aplay` (ALSA).
- The free offline voice needs `espeak-ng` (see [Text-to-speech](../sound/text-to-speech.md)). Install it from your
  distribution's software centre. The Flatpak already has it.
- [Voice control](../sound/voice-control.md)'s speech recognition needs `libgomp` (part of GCC). The AppImage already
  has it.

## Devices

- **Stream Deck:** Cuebot talks to it directly over USB. You may need a permission rule once; see
  [Stream Deck](../apps/stream-deck.md#linux-the-permission-rule).
- **Game controllers:** PlayStation and Switch pads need permission for rumble and lights. Install your distribution's
  `steam-devices` package (Debian, Ubuntu, Fedora; on Arch it is in the multilib repository). On Arch,
  [`game-devices-udev`](https://codeberg.org/fabiscafe/game-devices-udev) from the AUR works too.
- **MIDI** works through ALSA, which almost every Linux desktop has. See [MIDI](../apps/midi.md).
- **Elgato Facecam and webcams:** Cuebot can control them directly on Linux. See
  [Elgato cameras](../apps/elgato-cameras.md).

## The AppImage

The AppImage needs FUSE to start. Most desktops have it. If double-clicking it does nothing, install your
distribution's `fuse3` (or `fuse`) package. You do not need the old `libfuse2`. See also
[the AppImage quickstart](https://docs.appimage.org/introduction/quickstart.html).

### Its icon and place in the app menu

Your desktop can only show Cuebot's icon in the taskbar or dock when it knows Cuebot. So each time the AppImage starts,
it checks two small files in your home folder, and adds them if they are missing:

- `~/.local/share/applications/io.github.cuebot.Cuebot.AppImage.desktop`: the entry in your app menu.
- `~/.local/share/icons/hicolor/256x256/apps/io.github.cuebot.Cuebot.AppImage.png`: the icon.

Good to know:

- **You moved or renamed the AppImage:** start it once from its new place. Cuebot then fixes the menu entry.
- **You use Gear Lever or AppImageLauncher:** that still works. Cuebot sees their menu entry and hides its own, so you
  do not get two.
- **You want to change the menu entry yourself:** open the `.desktop` file in a text editor and remove the line
  `X-Cuebot-AppImage=true`. Cuebot then never touches it again.
- **You stop using the AppImage:** delete the AppImage and these two files.

## The Flatpak

The Flatpak keeps Cuebot in a closed box, for safety. Three things to know:

- **Sound files:** the **Play sound** step can only read sound files in your **Music** folder. Keep your alert sounds
  there.
- **AI apps:** it cannot reach other AI apps on your computer, so the [assistant](../ai/assistant.md) needs an API key.
- **X11:** it uses X11 by itself only when your desktop has no Wayland at all. To force X11 on a Wayland desktop, run
  this once (see [Flatpak's `override` command](https://docs.flatpak.org/en/latest/flatpak-command-reference.html#flatpak-override)):

    ```bash
    flatpak override --user --socket=x11 --env=CUEBOT_BACKEND=x11 io.github.cuebot.Cuebot
    ```

    To undo it: `flatpak override --user --reset io.github.cuebot.Cuebot`.
