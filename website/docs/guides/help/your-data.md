# Your data and privacy

This page explains where Cuebot keeps your settings and actions, how your sign-ins are protected, and what Cuebot
sends where. Good to know before you move to a new computer or make a second setup.

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Settings** › **About** (a sub-page, listed under the page name) › card
    **About Cuebot**. **Data folder** shows where your data is, and **Open** opens it. Or press ++ctrl+k++ and type
    "about".

![Settings › About: the About Cuebot card with the data folder and its Open button](../../assets/shots/help/settings-settings-about.png)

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
the top:

- `app.json`: the theme, the window and the backup settings;
- the Google Drive sign-in for [backups on Google Drive](google-drive-backups.md), so every profile uses the same one;
- the logs, the backups, and downloads like Python and voices.

**Streaming as more than one persona?** Use [profiles](../platforms/profiles.md). **Want Cuebot on a USB stick**, or a
completely separate setup? Start Cuebot with `--data <folder>` to use another data folder (see
[Command-line options](command-line-options.md)). Only one Cuebot can use one data folder at a time.

## Your sign-ins are locked

Sign-ins, API keys and passwords are stored **encrypted**: scrambled with a secret key. Each profile keeps them in a
file called `secrets.bin` in its own folder (the shared Google Drive sign-in is in the data folder's own `secrets.bin`).
Where the key is kept depends on your computer:

- On **Windows**, the key is in a file called `secrets.key`, locked to your Windows account.
- On **Linux**, your desktop's keyring (like GNOME Keyring or KWallet) holds it. Without a keyring, Cuebot uses a file
  only your user can read.
- On **macOS**, the key is in your login Keychain (from Cuebot 1.1.0). A Cuebot you built yourself keeps it in a file
  only your user can read.

Other people's normal accounts on the computer cannot read your sign-ins. Programs you run yourself can: anything running
as you can get at the key. On Linux without a keyring, all it takes is reading the key file. Someone with
administrator rights can get at it too. So only run programs you trust, and don't share your data folder with anyone.

!!! note "Moving to another computer"
    Copying the data folder to another computer brings your settings, actions and overlays, but not your sign-ins:
    the key stays behind (in your Windows account, keyring or Keychain). Sign in again on the new computer.

If your keyring or Keychain is locked, or you refuse Cuebot access to it, Cuebot starts without your sign-ins and keeps them.
Let it in and start Cuebot again, and they are back. What you sign in to or type until then lasts until you close Cuebot.

Until then, Cuebot also refuses what it would need a secret for: the WebSocket server answers nobody who needs its
password, Throne gifts with a URL token are refused, a profile cannot be copied, and data from an older Cuebot is not
moved into its first profile yet.

!!! warning "Going back to 1.0.6 on a Mac"
    Cuebot 1.0.6 and older do not look in the Keychain, so after going back you have to sign in again.

Sign-ins and keys are **never** put in backups. If you restore a [backup](backups.md) on a **new** computer, sign in again.

## Prize wheels

A [wheel](../overlays/overlays.md#prize-wheel) saves the viewer’s name, platform and ID while their turn
is waiting or spinning. The viewer export includes these turns. **Forget viewer** removes the name and IDs
without cancelling the spin. The wheel clears them when the prize is given. A prize you still have to check
keeps them until you settle it. Messages and actions can still mention the winner. Backups keep the wheel design.
Restoring a backup clears waiting and active spins and prizes to check. It also resets the chances
so an old prize cannot be given twice.

## Chat games

[Chat games](../chat/chat-games.md) keep recent speakers in memory and save open bets with the player’s points.
The viewer export includes open bets. Forgetting a player cancels the round and erases their entry.
When Cuebot moves a YouTube balance to a linked account, the refund goes with it.
Backups include the points with open bets already returned, so restoring a backup cannot pay a bet again.
Cuebot checks a fingerprint of the platform message ID for five minutes to ignore repeats after a restart.
The next save clears expired fingerprints. They stay out of backups.
Game exports contain rules only. Cuebot keeps no separate game statistics. Old backups and chat messages remain.

## Viewer queue

For each viewer who waits in the [viewer queue](../chat/viewer-queue.md), Cuebot saves the name, user ID, platform, roles,
place, the words they typed after the command and when they joined. This stays on your computer and in backups until
they play, leave or you empty the queue. Cuebot keeps no list of who played. Restoring an older backup brings its queue back.

The viewer export includes their place. Forgetting a viewer or banning them takes them out. When a YouTube account is
removed, its place can move to an account the viewer linked in Cuebot. The words they typed and their YouTube roles
go away. A link from an imported profile does not give anyone access to another account’s place.
If another account of the same person already waits, a new one cannot join. When only your mods linked those accounts, the
answer does not say so. Overlays get the first 100 names and their platform, without the typed words or user IDs.
The commands and your own actions can say names and typed words in chat. Old chat messages and logs remain.

## Profiles from another bot

Keep the original backup private. It can contain passwords, viewer names and notes. Cuebot reads a private copy
and leaves the original alone. The copy stays out of Cuebot backups and problem reports. If Cuebot closes unexpectedly,
it tries to remove the copy the next time it starts.

Inventories, stream passes, shop purchases and past statistics stay only in your original backup.
Keep it if you need those records. Check the report for settings you need to set up again, including giveaways.

During a trial both bots can answer chat. Cuebot starts with `!points`, `!top` and `!slots` on.
An enabled command with the same word takes the built-in command’s place in Cuebot.
Turn off duplicate replies before you test.

After an import, Cuebot keeps old points, notes and strikes of your viewers for at least 60 days, so that you can undo it. You get at least a week after the notice. The viewers who
still wait for a match stay until you give them their points, leave them out or finish the import.
[Finish for good](../start/moving-from-streamer-bot.md#undo-or-finish) deletes both now. Older Cuebot backups can still
hold waiting viewers, starting balances, points, watch time, notes and strikes. They leave out undo history.

Check scripts, web requests and chat messages yourself before sharing them. A scan can miss keys in text,
especially short passwords inside longer messages.

## Privacy

Cuebot has no tracking and sends no statistics. It connects to a service (like Twitch or OBS) only when you set it up,
and only sends what that job needs.

The one thing it does by itself: it checks whether there is a new Cuebot version, when it starts and at most once a day.
It asks Cuebot's website (`techdaddykb.github.io`), and GitHub for the release notes of a new version or when the
website does not answer. The only thing it says about
itself is "Cuebot" and its version number. To turn it off, untick **Check for updates by itself (once a day)** under **Settings** › **Support** › tab **Updates** (see [Updating Cuebot](../start/updating.md)).

The [privacy policy](https://techdaddydigital.com/privacy/) lists exactly what goes where.

## How long viewers are kept

- **YouTube** viewers with points, notes or other saved details are checked about once a month for up to
  12 months after their last activity. After a break of more than 2 days, overdue viewers get 3 extra days once.
  You can shorten the time or turn off checks. See
  [YouTube viewers who stay away](../chat/users-and-groups.md#youtube-viewers-who-stay-away). For the check, Cuebot sends
  YouTube the channel ids of those viewers and nothing else about them.
- **Twitch, Kick and others**: until you forget them.

**Watch time** is off by default. Cuebot estimates time in chat. YouTube does not provide these minutes.
Cuebot saves the platform, user ID, name, live minutes, optional offline minutes and last update on your computer and in backups.
Forgetting a viewer removes their record. When a YouTube account is removed, its minutes move to a linked account you keep, if there is one.
Older backups can bring deleted records back.

**Your notes about viewers** on [Users & Groups](../chat/users-and-groups.md#notes-about-a-viewer) are saved on your computer
and in backups, with the platform, user ID and name. A command can show the title. The note stays private,
and **Export data** includes it. Forgetting a viewer removes it.

When you import viewers, Cuebot saves who is still waiting, the balances and minutes you started with and the
last numbers it wrote. It also keeps strike counts and links between accounts and personal welcomes.
Shared welcome actions contain a link code. The account IDs stay with the viewer data. These records go into your backups. The copy used for **Undo** stays on this computer.
Restoring a backup clears that copy.

To keep an import from bringing a forgotten viewer back, Cuebot saves a mark made from their account ID
and a private key. The key stays with your sign-ins. If Cuebot cannot read it, use the original computer
and profile to import viewers.

**Auto-moderation** is off by default. When you use it, Cuebot saves on your computer and in backups:

- **Strikes**: the platform, user ID, name, how many strikes, and the time of the last one. They are deleted 30 days after the
  last strike. You can change that, or keep them until you take them away.
- **A log** of blocked messages: the text, who wrote it, when, the reason, and what Cuebot did. Lines are deleted after 14 days
  (you can choose 1 to 30), and there are never more than 500.

Auto-moderation does not save messages that pass. For **Repeated messages** Cuebot keeps a code made from each message in memory, not the text.
For **Who may chat** it asks Twitch when an account was made and whether it follows you only when moderation is **On**.
Forgetting a viewer removes their strikes and log lines from this profile. Older backups still contain them.
Actions taken on the platform also appear in the separate moderation log.
When a YouTube account is removed, its strikes move to a linked account you keep, if there is one.

## When a viewer asks what you hold about them

When a viewer asks what you hold about them, or to be forgotten:

1. Go to **Chat** (left rail) › **Users & Groups** › tab **Users**.
2. Click the viewer in the list.
3. Click **Export data** to save everything Cuebot holds about them, or **Forget viewer…** and then **Forget viewer**
   to delete it. Forgetting cannot be undone.

For [linked accounts](../chat/identity-links.md#when-a-viewer-asks-what-you-hold-or-to-be-forgotten), read the names
before you confirm. When you select YouTube, the other accounts stay unless you tick the box to include them.
Shared points move to an account that stays. Active bans keep the account ID. Logs, exports and older backups may
still contain viewer data. If you restore an older backup, repeat the deletion.
