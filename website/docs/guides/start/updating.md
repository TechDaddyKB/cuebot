# Updating Cuebot

A new Cuebot version brings fixes and new features. Cuebot tells you when there is one, and on most computers it can
put it in place for you.

Your actions and settings are **not** in the program folder, so an update never touches them. They live in your
[data folder](../help/your-data.md).

!!! note "Coming from Cuebot 1.0.6 or older?"
    Those versions cannot update themselves. Get the new version [by hand](#by-hand) one last time. From then on, Cuebot
    does it for you.

!!! note "On a Mac"
    If hotkeys or key presses stop working after updating from 1.0.4 or older, see "After updating on a Mac" on
    [Installing Cuebot](installing.md#mac).

## When there is a new version

Cuebot looks for a new version when it starts (at most once a day). When there is one, a bar at the top of the window
asks what to do:

- **Update now**: Cuebot gets the new version, checks it, makes a backup, closes, and opens as the new version. That
  takes about 30 seconds after the download. You cannot choose this while you are live.
- **After my stream**: Cuebot gets the new version now and waits. When your stream has been over for 10 minutes and no
  action is running, it counts down from 60 seconds and updates. Click **Cancel** during that minute to stop it.
- **Skip this version**: Cuebot does not ask about this version any more. It asks again when there is a newer one.
- **Ask me tomorrow** hides the bar until then.

**What's new** shows the release notes.

| You use | What happens |
| --- | --- |
| Windows zip | Cuebot updates itself. |
| Linux AppImage or tarball | Cuebot updates itself. |
| Mac | Cuebot updates itself when it is in **Applications**. |
| Flatpak | Cuebot tells you when there is a new version, and what to do. See [Flatpak](#flatpak). |
| Installed by a package manager (Arch Linux) | Your package manager updates it. Where Cuebot is sure of the command, it shows it with a **Copy** button. |

If your Cuebot only shows **Open release page** and a download, it does not install updates itself. Update it
[by hand](#by-hand).

### Flatpak

A Flatpak is updated from outside, so Cuebot cannot replace itself. The **Updates** tab shows one of two things:

- **Update with your software center**: opens Cuebot's page in your software center (GNOME Software, KDE Discover and so
  on). Or run `flatpak update`.
- A download: get the new `.flatpak` file from the release page and install it.

If your software center shows no update for Cuebot, yours came from a downloaded file, which is not connected to anything.
Uninstall it and **keep its data**, then click **Get Cuebot with updates** (or open the file it downloads) to install it once
more. From then on it is updated with your other apps. Your actions and settings stay.

## Is it safe?

- Cuebot only installs files that we signed. If even one byte of the download is different, it is deleted and nothing
  is installed.
- A backup is made first. These **before update** backups are kept on top of your usual number of
  [backups](../help/backups.md); Cuebot keeps the newest three.
- Cuebot never updates while you are live on any platform, or while OBS or Meld Studio is streaming. When Cuebot cannot
  tell (nothing is connected), it only updates when you click **Update now**.
- If another program still runs from Cuebot's folder (an AI app connected to Cuebot, for example), nothing is installed.
  Cuebot opens again and names the program: close it, then update.
- If the new version does not start properly twice, Cuebot goes back to the version you had. If you could not have used the
  new one, your data from just before the update is put back; otherwise your data stays and Cuebot asks. What the new
  version had written is kept in a backup. Cuebot tells you, and you can send a report.
- To go back from a version that failed, Cuebot ends what that version left running from its own folder. If Windows still
  holds the folder, a message asks you to restart your computer; signing in then puts the old version back.
- A new version that is open is never closed or undone by the updater, whatever happens.
- A power cut in the middle is finished the next time you sign in to your computer, or when you open Cuebot.
- Your phone stays paired. The phone app may lose the connection for half a minute while Cuebot restarts.

## Going back

Something not working since the update? In the left rail click **Settings**, then the **Support** page, then the
**Updates** tab. Under **Previous version** click **Go back to v…** and choose:

- **Go back and restore my data from before the update** (recommended). What you changed since the update is undone, but
  the older version gets data it understands. Your current data is kept as a backup.
- **Go back and keep my current data**. Only the program changes. The older version may not understand settings made by
  the newer one.

You cannot go back while you are live.

If we find a bad problem in a version, we **withdraw** it. Cuebot then shows a red bar that says why, with the way out.
For a very bad problem, Cuebot installs the fix by itself after your stream, with the same 60 seconds to cancel. When there
is no fix yet, it asks whether you want to go back; it never goes back or touches your data by itself.

## Settings

![Settings > Support > Updates](../../assets/screens/support-updates.png)

In the left rail click **Settings**, then the **Support** page, then the **Updates** tab.

- "Check for updates when Cuebot starts (at most once a day)" is ticked from the start. Untick it if you would rather
  check yourself.
- "Update automatically after my stream" is off from the start. Tick it and Cuebot gets new versions without asking, and
  installs them when your stream has been over for 10 minutes. There is no countdown then.
- **Check now** looks right away. New versions are sent out little by little over a few days; **Check now** gives you
  the new one at once.
- **Channel** is **Stable** at first, which tells you about full releases like 1.0. Set it to **Prerelease** to also
  hear about test versions before they're ready, if you like trying new things early.

To look for a new version, Cuebot asks our documentation site and GitHub. It sends nothing about you.

## By hand

This always works, and it is the only way for Cuebot 1.0.6 and older.

1. Close Cuebot.
2. Download the new version from the [releases page](https://github.com/TechDaddyKB/cuebot/releases), the same file
   you picked when [installing](installing.md).
3. Put it in place:
    - **Windows:** unzip it over the old folder and choose to replace the files. A folder that holds nothing but Cuebot
      is best: then Cuebot can update itself next time.
    - **Linux AppImage:** make the new file executable and use it in place of the old one.
    - **Linux tarball:** unpack it and use the new folder in place of the old one.
    - **Mac:** open the `.dmg`, drag the new Cuebot into **Applications** and choose **Replace**.

!!! note "Why does Cuebot say I have to do it by hand?"
    Cuebot only replaces a folder it may write to and that holds nothing but Cuebot. It does not touch a folder like
    **Downloads** with other files in it, or **Program Files**. Libraries (`.dll`) you added to its folder are copied into the
    new version; for any other file it stops. It also stops while a second Cuebot runs from the same folder. It still gets and checks the download, and opens the
    folder for you. Move Cuebot to a folder of its own, like `Documents\Cuebot`, and the next update works by itself.

!!! note "On a Mac"
    If hotkeys or key presses stop working after an update, see "After updating on a Mac" on
    [Installing Cuebot](installing.md#mac).
