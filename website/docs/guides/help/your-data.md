# Your data and privacy

This page explains where Cuebot keeps your settings and actions, how your sign-ins are protected, and what Cuebot
sends where. Good to know before you move to a new computer or make a second setup.

## Where Cuebot keeps your things

Everything Cuebot knows (settings, actions, sign-ins, logs and backups) is in one folder, the **data folder**:

| Computer | Data folder |
| --- | --- |
| Windows | `%APPDATA%\Cuebot` (type this into the address bar of File Explorer) |
| Linux | `~/.config/Cuebot` (Flatpak: `~/.var/app/io.github.cuebot.Cuebot/config/Cuebot`) |
| macOS | `~/Library/Application Support/Cuebot` |

The program folder holds no settings. That is why you can replace it when you update.

Inside the data folder, each [profile](../platforms/profiles.md) (persona) has its own folder under `profiles`, like
`profiles/main`. It holds that persona's settings, sign-ins, actions and overlays. Things every profile shares stay at
the top: `app.json` (the theme, the window, backups), the logs, the backups, and downloads like Python and voices.

**Streaming as more than one persona?** Use [profiles](../platforms/profiles.md). **Want Cuebot on a USB stick**, or a
completely separate setup? Start Cuebot with `--data <folder>` to use another data folder (see
[Command-line options](command-line-options.md)). Only one Cuebot can use one data folder at a time.

## Your sign-ins are locked

Sign-ins, API keys and passwords are stored **encrypted**: scrambled with a secret key. Where the key is kept depends on
your computer:

- On **Windows**, the key is in a file called `secrets.key`, locked to your Windows account.
- On **Linux**, your desktop's keyring (like GNOME Keyring or KWallet) holds it. Without a keyring, Cuebot uses a file
  only your user can read.
- On **macOS**, the key is in your login Keychain (from Cuebot 1.1.0). A Cuebot you built yourself keeps it in a file
  only your user can read.

Other people's normal accounts on the computer cannot read your sign-ins. Programs you run yourself can: anything running
as you can get at the key. On Linux without a keyring, all it takes is reading the key file. Someone with
administrator rights can get at it too. So only run programs you trust, and don't share your data folder with anyone.

If your keyring or Keychain is locked, or you refuse Cuebot access to it, Cuebot starts without your sign-ins and keeps them.
Let it in and start Cuebot again, and they are back. What you sign in to or type until then lasts until you close Cuebot.

Until then, Cuebot also refuses what it would need a secret for: the WebSocket server answers nobody who needs its
password, Throne gifts with a URL token are refused, a profile cannot be copied, and data from an older Cuebot is not
moved into its first profile yet.

!!! warning "Going back to 1.0.6 on a Mac"
    Cuebot 1.0.6 and older do not look in the Keychain, so after going back you have to sign in again.

Each profile has its own locked sign-ins, in its own folder.

Sign-ins and keys are **never** put in backups. If you restore a [backup](backups.md) on a **new** computer, sign in again.

## Privacy

Cuebot has no tracking and sends no statistics. It only connects to a service when you set it up, and only sends what
that job needs. The [privacy policy](https://techdaddydigital.com/privacy/) lists exactly what goes where.

When a viewer asks what you hold about them, or to be forgotten, use **Export data** and **Forget viewer…** on the
**Users & Groups** page. With [linked accounts](../chat/identity-links.md#when-a-viewer-asks-what-you-hold-or-to-be-forgotten)
this covers every account confirmed as the same person, and the mod log.
