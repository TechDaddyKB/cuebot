# Backups

A backup is a copy of everything Cuebot knows, so you can go back if something breaks or you change your mind. This
page shows how Cuebot makes backups by itself, and how to get one back.

## Making backups

![Settings > Backups](../../assets/screens/settings-backups.png)

A **backup** is a zip copy of your [data folder](your-data.md), with every [profile](../platforms/profiles.md) in it.
Log files are not included, and neither is anything Cuebot downloads again when needed: Python, the voice engine,
the Piper program, the voices you downloaded from Piper's list, speech-recognition models and caches. Voices you
imported, or copied into the voices folder yourself, are included, since they may exist nowhere else. A backup stays small, and restoring one keeps what is downloaded here. Go to **Settings**, tab **Backups**.

- **Back up the data folder every time Cuebot starts**: ticked, Cuebot makes a backup each time it starts. It is
  ticked from the start.
- **Back up before an import replaces data**: ticked, Cuebot makes a backup before an
  [import](../start/moving-from-streamer-bot.md) replaces anything, also one made through the
  [REST API](../../reference/rest-api.md) or the Assistant. If that backup fails, Cuebot asks before it imports. Also
  ticked from the start.
- Cuebot keeps the newest **10** backups and deletes older ones. You can change the number.
- **Back up now** makes one right away. Good before a big change.
- **Open folder** shows the backups (they are in `backups` inside the data folder).

## Getting a backup back

1. Click **Restore...** and pick a backup.
2. Choose **Restore and restart** (right away) or **On next start**.
3. Cuebot first checks the whole backup, then makes a safety backup of what you have now, and then swaps the two before
   it loads anything.

Changed your mind before the restart? Click **Cancel restore**.

### If a restore does not work

A restore happens completely or not at all. If the backup is damaged, the disk is full or a file cannot be replaced,
Cuebot keeps the data you had and starts with it. A bar at the top says what went wrong, and **Settings > Backups** has
**Try again at the next start**. Cuebot does not keep trying by itself.

If the computer stops in the middle of a restore, the next start puts your data back as it was and tries the restore
once more. Checking needs room for a second copy of your data while it runs.

Very rarely, another program holds a file and Cuebot cannot put your data back right away. It then says so instead of
starting. Your data is safe in the `restore.work` folder inside the data folder: do not delete it. Close other programs
that use the data folder and start Cuebot again.

Sign-ins and keys are never put in backups (see [Your data and privacy](your-data.md#your-sign-ins-are-locked)). Want
a copy that survives if your computer breaks? See [Backups on Google Drive](google-drive-backups.md).
