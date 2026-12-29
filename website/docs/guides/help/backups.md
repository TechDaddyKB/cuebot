# Backups

A backup is a copy of everything Cuebot knows, so you can go back if something breaks or you change your mind. For
example: you tried a big Streamer.bot import, and now you want your old actions back. This page shows how Cuebot makes
backups by itself, and how to get one back.

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Settings** › **Backups** (a sub-page, listed under the page name). Or
    press ++ctrl+k++ and type "backups".

![Settings › Backups: the Automatic backups card, the buttons and the list of backups](../../assets/shots/help/settings-settings-backups.png)

## What is in a backup

A **backup** is a zip file (a packed folder) with a copy of your [data folder](your-data.md), with every
[profile](../platforms/profiles.md) in it. Backups are kept in the `backups` folder inside the data folder.

Cuebot leaves the following files out of the backup.

- log files;
- the private copies of earlier actions and viewer data used to undo an import. A restore clears those copies.
- what Cuebot can download again: Python, the voice engine, Piper and the voices you downloaded from Piper's list,
  VoxCPM2, speech-recognition models, caches and update files;
- your sign-ins, tokens and keys (see [Your data and privacy](your-data.md#your-sign-ins-are-locked)).

Voices you imported, copied into the voices folder yourself, or made with VoxCPM2 are included, since they may exist nowhere else.
Restoring a backup keeps what is downloaded on this computer.

When you import another bot’s profile again, Cuebot checks the date of the file. If it looks older than the file
you used last time, Cuebot skips changed items unless you choose to replace them. Copying a file can change its date.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Back up the data folder every time Cuebot starts** | Ticked: Cuebot makes a backup each time it opens. | Ticked |
| **Back up before an import replaces data** | Ticked: Cuebot makes a backup before an [import](../start/moving-from-streamer-bot.md) replaces anything, also one made through the [REST API](../../reference/rest-api.md) or the Assistant. If that backup fails, Cuebot asks before it imports. | Ticked |
| **Keep the newest … backups** | How many backups to keep on this computer (1 to 1000). When there are more, the oldest ones are deleted. | 10 |

## The buttons and the list

- **Back up now** makes one right away. Good before a big change.
- **Open folder** shows the backups in your file manager.
- **Restore...** goes back to the backup you selected in the list (see below).

The list shows every backup, newest first, with when it was made (**Created**), why (**Reason**), its **Size** and its
file **Name**. The reasons are:

| Reason | Made when |
| --- | --- |
| `startup` | Cuebot started. |
| `manual` | You clicked **Back up now**. |
| `import` | An import was about to replace data. |
| `pre-restore` | Just before a restore: your data as it was, so you can undo the restore. |
| `before-profiles` | Once, before Cuebot moved older data into its first profile. |
| `before-update` | Just before an [update](../start/updating.md). |
| `undone-update` | When an update was undone: what the newer version had written. |

`before-update` and `undone-update` backups are kept on top of the number you chose, so you can always go back after
an update. Cuebot keeps the newest 3 of each kind.

## Getting a backup back

1. Click the backup you want in the list.
2. Click **Restore...**.
3. Cuebot asks **Restore this backup?** and names it. Choose **Restore and restart** (Cuebot closes and opens again
   right away, and your streaming tools disconnect for a moment), **On next start** (it happens the next time you start
   Cuebot) or **Cancel**.
4. Cuebot first checks the whole backup, then makes a safety backup of what you have now (`pre-restore`), and then swaps
   the two before it loads anything.

Changed your mind before the restart? Click **Cancel restore**.

To undo a restore, restore the `pre-restore` backup it made.

### If a restore does not work

A restore happens completely or not at all. If the backup is damaged, the disk is full or a file cannot be replaced,
Cuebot keeps the data you had and starts with it. A bar at the top says what went wrong, and **Settings › Backups** has
**Try again at the next start** (and **Dismiss**, which hides the message). Cuebot does not keep trying by itself.

If the computer stops in the middle of a restore, the next start puts your data back as it was and tries the restore
once more. Checking needs room for a second copy of your data while it runs.

Very rarely, another program holds a file and Cuebot cannot put your data back right away. It then says so instead of
starting. Your data is safe in the `restore.work` folder inside the data folder: do not delete it. Close other programs
that use the data folder and start Cuebot again.

Want a copy that survives if your computer breaks? See [Backups on Google Drive](google-drive-backups.md).
