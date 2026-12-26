# Updating Cuebot

A new Cuebot version brings fixes and new features. Cuebot tells you when there is one, and on most computers it can
put it in place for you.

Your actions and settings are **not** in the program folder, so an update never touches them. They live in your
[data folder](../help/your-data.md).

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Support** › tab **Updates**. Or press ++ctrl+k++ and type "updates".
    New to these paths? See [Finding your way around](finding-your-way.md).

![Settings › Support › Updates: the installed version, the package, the channel and the two update ticks](../../assets/shots/start/settings-support-updates.png)

!!! note "Coming from Cuebot 1.0.6 or older?"
    Cuebot 1.1.0 is the first version that can update itself. Get the new version [by hand](#by-hand) one last time.
    From then on, Cuebot does it for you.

!!! note "On a Mac"
    If hotkeys or key presses stop working after updating from 1.0.4 or older, see "After updating on a Mac" on
    [Installing Cuebot](installing.md#mac).

## When there is a new version

Cuebot looks for a new version when it starts, and once a day while it stays open. To look right away, click
**Check now** on the **Updates** tab.

When there is a new version, a bar at the top of the window asks what to do:

- **Update now**: Cuebot gets the new version, checks it, makes a backup, closes, and opens as the new version. That
  usually takes less than a minute after the download. You cannot choose this while you are live.
- **After my stream**: Cuebot gets the new version now and waits. When your stream has been over for 10 minutes and no
  action is running, it counts down from 60 seconds and updates. Click **Cancel** during that minute to stop it.
- **Skip this version**: Cuebot does not ask about this version any more. It asks again when there is a newer one.
- **What's new**: opens the **Updates** tab with the release notes.
- **Ask me tomorrow** hides the bar until tomorrow.

<!-- SHOT-NEEDED: the update bar above a page, with Update now / After my stream / Skip this version / What's new / Ask me tomorrow -->

**Cancel**, while Cuebot waits for your stream to end or counts down, stops this update. Cuebot asks again tomorrow.

!!! note "When Cuebot cannot tell whether you are live"
    "After my stream" waits until Cuebot sees your stream end. If nothing is connected that can tell (a platform, OBS
    or Meld Studio), it keeps waiting. Then use **Update now** when you are not live.

| You use | What happens |
| --- | --- |
| Windows zip | Cuebot updates itself. |
| Linux AppImage or tarball | Cuebot updates itself. |
| Mac | Cuebot updates itself once you dragged it out of the disk image into a folder you may change, like **Applications**. |
| Flatpak | The bar says "Cuebot v… is out." with **Update with your software center**. See [Flatpak](#flatpak). |
| Installed by a package manager (Arch Linux) | The bar says "Cuebot v… is out." Your package manager updates it. Where Cuebot is sure of the command, the bar has **Copy the update command**, and the **Updates** tab shows the command with a **Copy** button. |

The same "Cuebot v… is out." bar shows when Cuebot could only ask GitHub about new versions. It has **Skip this
version**, **What's new** and **Ask me tomorrow** too. **What's new** opens the **Updates** tab, which says how to get
the new version.

If Cuebot downloaded and checked the new version but cannot put it in place itself, the bar has **Open the download**
(the folder with the new version, in your data folder under `updates/staging`) and **What to do** (the steps). Then
update it [by hand](#by-hand).

### Flatpak

A Flatpak is updated from outside, so Cuebot cannot replace itself. **Update with your software center** opens Cuebot's
page in your software center (GNOME Software, KDE Discover and so on). Or run `flatpak update` in a terminal.

If your software center shows no update for Cuebot, yours came from a downloaded `.flatpak` file, which never updates.
Change it once, in this order:

1. Open **Settings › Support**, tab **Updates**, and click **Get Cuebot with updates**. Keep the file it downloads
   (`io.github.cuebot.Cuebot.flatpakref`).
2. Uninstall Cuebot in your software center, and **keep its data**.
3. Open the file from step 1 and install Cuebot.

From then on it is updated with your other apps. Your actions and settings stay. See also
[Installing Cuebot](installing.md#flatpak).

## Is it safe?

- Cuebot only installs files that we signed. If even one byte of the download is different, it is deleted and nothing
  is installed.
- A backup is made first. These **before update** backups are kept on top of your usual number of
  [backups](../help/backups.md); Cuebot keeps the newest three.
- Cuebot never updates while you are live on any platform, or while OBS or Meld Studio is streaming. When Cuebot cannot
  tell (nothing is connected), it only updates when you click **Update now**.
- An AI app that is connected to Cuebot does not stop an update. Its connection ends while Cuebot updates, so connect it
  again afterwards: for Claude Desktop, quit it completely and open it again. (Cuebot 1.1.0 does stop: close the AI app
  first when you update from that version.)
- If another program still runs from Cuebot's folder, nothing is installed. Cuebot opens again and names the program:
  close it, then update. A program that closes by itself while Cuebot checks does not count.
- If the new version does not start properly twice, Cuebot goes back to the version you had. That version is then
  skipped: Cuebot asks again when there is a newer one. Your data from just before the update is put back by itself only
  when you could not have used the new version: its window never came up, and the update was less than an hour ago.
  Otherwise your data stays, and Cuebot asks whether you want it back (**Restore my data**). What the new version had
  written is kept in a backup. Cuebot tells you, and you can send a report.
- To go back from a version that failed, Cuebot ends what that version left running from its own folder. If the system
  still holds the folder, a message asks you to restart your computer; signing in then puts the old version back.
- A new version that is open is never closed or undone by the updater, whatever happens.
- A power cut in the middle is finished the next time you sign in to your computer, or when you open Cuebot.
- Your phone stays paired. The phone app may lose the connection for half a minute while Cuebot restarts.

What happened during an update is written to `updates/cuebot-update.log` in your [data folder](../help/your-data.md).

## Going back

Something not working since the update? In the left rail click **Settings**, then the **Support** page, then the
**Updates** tab. Under **Previous version** click **Go back to v…** and choose:

- **Go back and restore my data from before the update (recommended)**. What you changed since the update is undone,
  but the older version gets data it understands. Your current data is kept as a backup. This choice is greyed out when
  the backup from before the update is gone (it was cleared away with older backups).
- **Go back and keep my current data**. Only the program changes. The older version may not understand settings made by
  the newer one.

**Previous version** shows only for the most recent update, and only after the new version has run well for about a
minute. You cannot go back while you are live.

<!-- SHOT-NEEDED: Settings › Support › Updates with the Previous version box open and both go-back buttons -->

## Withdrawn versions

If we find a bad problem in a version, we **withdraw** it. Cuebot then shows a red bar that says why, with the way out:
**See the update** (when a fix is out), **Go back to v…** (when the version you had before is still kept) and
**Dismiss**.

- A Cuebot that runs a withdrawn version gets the fix at once, without waiting its turn (see
  [Settings](#settings) about versions being sent out to some computers first).
- For a very bad problem (withdrawn as **critical**), Cuebot installs the fix by itself after your stream, even when you
  did not tick "Update automatically after my stream". You always get the 60 seconds to **Cancel** first.
- When there is no fix yet, and the version you had before is still kept, Cuebot asks whether you want to go back.
  Otherwise only the red bar shows. Cuebot never goes back or touches your data by itself.

<!-- SHOT-NEEDED: the red "withdrawn" bar -->

## Settings

In the left rail click **Settings**, then the **Support** page, then the **Updates** tab. The **Version** box shows:

| Setting | What it does | Default |
| --- | --- | --- |
| **Installed** | The version you run now. | - |
| **Package** | How Cuebot was installed on this computer, for example Windows zip, AppImage or Flatpak. It decides which download fits you. | - |
| **Channel** | **Stable** tells you about full releases. **Prerelease** also tells you about test versions, which may still have bugs. | Stable |
| **Check for updates by itself (once a day)** | Cuebot looks for a new version when it starts, and once a day while it stays open, and tells you. Nothing is installed without your choice, except the fix for a version withdrawn as critical (see [Withdrawn versions](#withdrawn-versions)). | Ticked |
| **Update automatically after my stream** | Cuebot gets new versions without asking, and installs them when your stream has been over for 10 minutes. There is no countdown then. Only shown when Cuebot can update itself. | Off |

- With that check unticked, Cuebot never looks by itself, so "Update automatically after my stream" does nothing
  until you click **Check now**.
- **Check now** looks right away. A new version goes to some computers first, then to more. **Check now** gives you the
  new one at once.
- When something keeps Cuebot from reading the update information (it was refused, or it is older than 120 days), a
  warning shows here with **Open release page**. Then look for a new version on the releases page yourself.

To look for a new version, Cuebot asks our documentation site and GitHub. It sends only the words "Cuebot" and your
version number, nothing about you. Whether your computer is one of the first to get a new version is worked out on your
computer.

## By hand

This always works, and it is the only way for Cuebot 1.0.6 and older.

1. Close Cuebot.
2. Download the new version from the [releases page](https://github.com/TechDaddyKB/cuebot/releases), the same file
   you picked when [installing](installing.md).
3. Put it in place:
    - **Windows:** delete what is in the old Cuebot folder (your data is somewhere else) and unzip the new version into
      it. A folder that holds nothing but Cuebot is best: then Cuebot can update itself next time.
    - **Linux AppImage:** make the new file executable and use it in place of the old one.
    - **Linux tarball:** unpack it and use the new folder in place of the old one.
    - **Mac:** open the `.dmg`, drag the new Cuebot into **Applications** and choose **Replace**.

!!! note "Why does Cuebot say I have to do it by hand?"
    Cuebot only replaces a folder it may write to and that holds nothing but Cuebot. It does not touch a folder like
    **Downloads** with other files in it, or **Program Files**. Libraries you added to its folder (`.dll`, `.so`,
    `.dylib`) come along into the new version, and files like `desktop.ini` or `.DS_Store` are ignored. It stops for
    any other file, and also for an empty folder, a link, more than 500 extra files or 500 MB, a file the new version
    has itself, or a second Cuebot that runs from the same folder. On a Mac it stops while Cuebot runs from the disk
    image, or from a temporary place macOS made (move it into **Applications** with the Finder). It still gets and
    checks the download, and opens the folder for you. Move Cuebot to a folder of its own, like `Documents\Cuebot`, and
    the next update works by itself.
