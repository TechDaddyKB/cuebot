---
description: "Bring your whole Streamer.bot setup to Cuebot on Windows, Mac or Linux: actions, commands, viewers, counters and settings, and what stays behind."
---

# Moving from Streamer.bot

Cuebot works the way Streamer.bot does: actions, sub-actions, triggers, `%arguments%`, `~globals~` and queues. You
can bring your whole Streamer.bot setup across. Text-to-speech is built in, so you do not need Speaker.bot either.

!!! note
    Cuebot is its own project, written from scratch. It is not made by the Streamer.bot team.

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Import / Export** › tab **Import**. ++ctrl+alt+i++ opens the page too. Or press
    ++ctrl+k++ and type "import". **Chat › Chat Commands** › **Import from Streamer.bot…** and **Home › Dashboard** ›
    **Bring your setup** lead there too. New to these paths? See [Finding your way around](finding-your-way.md).

![Settings › Import / Export › Import: the card for the Streamer.bot folder, the big box for a code, and the buttons Preview, Paste, Open file…, Clear and Import selected](../../assets/shots/start/settings-import-export.png)

## Bring everything across

The easy way: give Cuebot the whole Streamer.bot folder. It reads your actions, commands and timers, and also what
Streamer.bot's own export leaves out, like viewers, counters and settings. Cuebot only reads the folder. Nothing in it
changes, so you can go on using Streamer.bot.

1. **Close Streamer.bot.** Your newest changes may not be in its folder while it runs. If it still runs, Cuebot tells you.
2. In Cuebot's left rail click **Settings**, then **Import / Export**, then the **Import** tab.
3. Click **Choose the Streamer.bot folder…** and pick the folder that has `Streamer.bot.exe` in it. You can also drop the
   folder on the page. On Windows, Cuebot offers the right folder itself if it saw Streamer.bot running:
   **Use the folder it runs from**.
4. Look at what comes along. Nothing is changed yet:
    - The list at the top has your actions, queues, commands and timers. Untick what you do not want.
    - **Also in this folder** has everything else, one line for each kind. Open the **notes** to read what stays behind
      and why.
    - Does Cuebot already have some of it, with something else in it? Then choose **Keep what Cuebot has** (already
      chosen) or **Use Streamer.bot's**.
    - **What it needs**, on the right, lists scenes, files and voices you do not have ([more below](#settle-what-it-needs)).
5. Click **Import selected**. Cuebot makes a [backup](../help/backups.md) first.
6. Under **Enable imported items**, tick what should be on and click **Switch on ticked**
   ([more below](#switch-on-what-you-imported)).
7. **Still to do** lists what only you can do, like signing in. Press **Done** on each line you did. The list
   comes back on this page until every line is done, also after a restart.

**Is Streamer.bot on another computer?** Click **Choose a zip…** and pick one of the backups Streamer.bot made itself, in
its `backup` folder. Or zip the whole Streamer.bot folder there and pick that zip. Only the zip of the whole folder also
has your sounds, pictures and web pages.

You can do this again later, for example on the day you switch. What you already have is not added twice. Choose
**Use Streamer.bot's** then, so points and counters get their newest values.

!!! warning "YouTube viewers: sign in within 3 days"
    YouTube only lets Cuebot keep viewers who were active in the last 12 months, and Cuebot has to check older ones with
    YouTube. So sign in to YouTube in Cuebot within 3 days of the import. If you do not, Cuebot erases those viewers
    with their points and variables. YouTube viewers who were away for longer than 12 months do not come over.

### What comes over

| From Streamer.bot | In Cuebot |
| --- | --- |
| Actions, queues, commands and timers | The same, switched off until you turn them on |
| Global variables, and variables of your viewers | [Variables](../actions/variables.md) |
| Viewers, groups and quotes | [Users & Groups](../chat/users-and-groups.md) and [Quotes](../chat/quotes.md) |
| Counters of commands and rewards | The counters of the same commands and rewards |
| History of support, like Bits, subs and Super Chats | Your totals. Old support never starts an alert, a goal or an action |
| Settings, like OBS connections, servers, voice commands and file watchers | The page of each one. Nothing connects or starts by itself |
| Sounds, pictures and videos in the Streamer.bot folder that your actions use | Copied to Cuebot, and your actions use the copies |

What you see depends on what is in your folder. **Also in this folder** always shows what comes over for you, and its
notes say what does not.

### What cannot come over

- **Your sign-ins.** Cuebot never opens the file they are in. [Sign in again](#after-the-import) after the import.
- **Rewards made by Streamer.bot** still start your actions and are counted. But Twitch and Kick let only the app that made
  a reward change it. To edit, pause or refund it from Cuebot, make it again in Cuebot.
- **Your Twitch bot account.** Until you sign it in again, messages it should send come from your own account. That is so
  for messages with Streamer.bot's **fallback** on. The others are not sent while the bot account is
  missing.
- Files your actions use from other folders stay where they are. A backup zip has no sounds and pictures. On another
  computer, copy the files and [pick the new place](#settle-what-it-needs).
- Lists Cuebot has no page for, like past raids and hype trains. The notes name each of them.
- Steps and triggers that Cuebot does not have. They are kept, switched off ([see the report](#read-the-import-report)).

## Or bring only some actions

Use Streamer.bot's export text for a few actions, or for actions somebody shared with you. It holds only actions, queues,
commands and timers.

### In Streamer.bot: make the export

Streamer.bot's own steps ([Streamer.bot: Import/Export](https://docs.streamer.bot/guide/import-export)):

1. Click **Export** in the top toolbar.
2. Right-click each action, command or timer you want and choose **Add to Export**.
3. Fill in **Name** (Streamer.bot needs one).
4. Click **Export to Clipboard**, or **Export to File** for a file.

### In Cuebot: import it

1. In the left rail click **Settings**, then **Import / Export**, then the **Import** tab.
2. Click **Paste** to paste the export from your clipboard, or **Open file…** to load the file. Both show the preview
   straight away. (Typed or pasted the text into the big box yourself? Then click **Preview**.) Nothing runs while you
   import.
3. Look at **What it needs** at the top of the **Import report** on the right, and pick what to use instead of the
   things you do not have ([more below](#settle-what-it-needs)).
4. Tick what you want and click **Import selected**.
5. Under **Enable imported items**, tick what should be on and click **Switch on ticked**
   ([more below](#switch-on-what-you-imported)).

The box takes Streamer.bot's export text, plain JSON, and `.sb` or `.txt` files. The same box also takes a Cuebot code
(it starts with `CUEBOT1:`) or a `.cuebot` file from a friend; a Cuebot code can also carry global variables.

Other things in a Streamer.bot export text, like WebSocket servers and clients, are not brought across this way. **Please
check** names each of them. Import the whole folder instead, or set them up again in Cuebot (WebSocket servers and clients
are on the [Servers page](../developers/servers.md)).

## Good to know for both ways

Speaker.bot steps (**Speak**, **Set Enabled State**, **Set Paused State**, **Stop Speaking**) become Cuebot's own
speech steps. Speaker.bot's Connected and Disconnected triggers have nothing like them in Cuebot.

A trigger for subs of two tiers becomes two triggers, one for each tier. Cuebot counts Prime subs as Tier 1, so a trigger
for only one of those two runs for both. **Please check** names it.

### Settle what it needs

An import can name things from the other computer: an OBS scene, a sound file, a voice. **What it needs** lists the ones
to look at, and which actions use them:

- **missing**: you do not have it. Pick one of yours from the list, or click **Choose…** for a file or folder. Choose
  **Leave as it is** to fix it later.
- **not checked**: Cuebot cannot tell right now. OBS is not connected, for example, or the file is on a network drive.
  Connect OBS yourself and click **Check again**. Cuebot never connects anything to find out.
- **read it yourself**: code, or a raw request to OBS, Streamlabs Desktop, VTube Studio, Meld Studio or GoXLR. Cuebot
  does not look inside and never changes it.

<!-- SHOT-NEEDED: Import tab after Preview, with What it needs showing a missing scene and the Choose… list -->

It looks for:

- OBS connections, scenes, sources, inputs, transitions, profiles and scene collections, and Streamlabs Desktop scenes
  and sources
- files and folders
- voices
- accounts you need to sign in to, and apps Cuebot connects to
- queues, other actions, commands, timers and global variables
- overlays, and steps or triggers Cuebot cannot run

Picking something changes only the settings that hold exactly that name. So with "Raid Welcome" replaced by "Raid", a
chat message with the words "Raid Welcome" stays as it is. Text with `%variables%` stays too: it is only known when the
action runs. Filters, and names inside JSON settings, are not checked.

The review stays while you visit other pages. It closes when you click **Close review** or **Clear**, preview another
import, close Cuebot or switch profile. An import never goes into another profile than the one you previewed it in.

### When you already have something with that name

Each such item has a list with the choices:

From a whole Streamer.bot folder, everything you already have starts on **Skip**. From a code:

- **Add as copy** (already chosen for most): keeps yours and adds the imported one next to it, like "Raid alert (2)".
- **Overwrite**: replaces yours with the imported one.
- **Skip**: keeps yours and leaves the imported one out. A **queue** you already have starts with this choice, and the
  imported actions use your queue.

**Overwrite all** and **Skip all**, above the list, choose for everything you already have at once. What you overwrite
comes in switched off, also if yours was on, so [switch it on again](#switch-on-what-you-imported) after the import.

A **global variable** you already have gets only **Overwrite** and **Skip**, and starts on **Skip**.

While **Settings › Settings › Backups** › **Back up before an import replaces data** is ticked (it is at first), Cuebot
makes a [backup](../help/backups.md) of your data folder before an import overwrites anything, so you can go back. If
that backup fails, nothing is imported yet: the card **Import without a backup?** asks first, with **Cancel** and
**Import without a backup**. A whole Streamer.bot folder always gets a backup first, also when that box is not ticked.
Cuebot keeps the newest two of those, however many other backups it makes.

An import is all or nothing. If something cannot be saved, for example because the disk is full, Cuebot puts everything
back as it was and tells you what went wrong.

### Switch on what you imported

Nothing you import can start by itself. Actions with triggers, commands and timers come in switched **off**. Actions
without triggers keep the on or off they had. After the import, **Enable imported items** lists them:

- Normal items are already ticked. Untick what you do not want yet.
- These are not ticked: items that run **code** or **programs**, press keys, change files, make **web requests**,
  control another Cuebot, send a file from your computer (Fourthwall "send thank you"), or send raw requests to OBS,
  Streamlabs Desktop, VTube Studio, Meld Studio or GoXLR. Neither are items that read files, the clipboard or your stream
  key when the import can also send things, like chat messages. The same goes for an action that runs or switches on
  one of them. Open them on the Actions page, read what they do, and tick them only if you trust them.
- Items that were off in the import, and items that **still need** something, are not ticked either.

If you tick something that still needs a scene, file, voice or account, **Switch on ticked** asks first: **Switch on only
the ready ones**, **Switch on all ticked anyway** or **Cancel**. An action counts as needing what the imported actions it
runs need.

<!-- SHOT-NEEDED: Enable imported items list, and the "Switch on only the ready ones" question -->

A command only does something when its action is on too. So a command cannot be ticked while its action is off. Tick the
action, and Cuebot ticks its command with it.

Click **Switch on ticked**, or **Leave all off** to do it later on the Actions, Commands and Timers pages. You do not have
to do it all at once: what is still off is listed again on the **Import** tab, also after you restart Cuebot.

### Read the import report

The **Import report** stays on the page after the import. **Still to settle** names what each imported action still
needs; **Check again** looks again. It can have three more lists:

- **Converted**: brought across and ready.
- **Kept as disabled placeholders**: things Cuebot does not have yet. They are kept, switched off, with all their
  settings, so nothing is lost.
- **Please check**: things that may not fit your new setup, like a file path that only exists on your old computer, or
  parts of the export Cuebot did not bring across.

## After the import

Did you import the whole folder? Then start with the list **Still to do** on the page.

1. **Sign in again.** Streamer.bot sign-ins do not come across. Sign in on each page under **Connect** (see
   [Your platforms](../platforms/index.md)).
2. **Connect OBS** on **Connect › OBS & Stream Apps** › **OBS & Streamlabs Desktop** (see [OBS Studio](../apps/obs.md)).
3. Test your most important actions with **Test…** on the Actions page.

## What stays the same

- The same variable signs: `%user%`, `%input0%`, `~myGlobal~` and functions like `$math()$`. See
  [Variables](../actions/variables.md).
- **Run C# code** (Streamer.bot's "Execute C# Code") runs your C# code, with Streamer.bot's `CPH` methods. Almost all
  of them work. See [Writing code](../developers/writing-code.md).
- Cuebot's **WebSocket server (Streamer.bot API)** speaks Streamer.bot's language, so overlays and tools made for
  Streamer.bot keep working. Turn it on first: **Connect › Servers** › card **WebSocket server (Streamer.bot API)**, switch
  it on, then click **Apply and restart servers**. Give the tools its password, if you set one (see
  [WebSocket API](../developers/websocket-api.md)). Overlays opened from a file need
  [one more step](../developers/servers.md#overlays-opened-from-a-file).
- The start options `/headless`, `/resetwindow` and `/shutdown` work (see
  [Command-line options](../help/command-line-options.md)).

## What is different

- Cuebot runs on **Linux** and **Mac** as well as Windows (see [Installing Cuebot](installing.md)).
- Code steps can also be **Python**, with the **Run Python code** sub-action (see [Python](../developers/python.md)).
- Any action can be turned into one C# or Python script (see [Export to code](../developers/export-to-code.md)).
- Every action can also be seen and edited as a [flowchart](../actions/flowchart.md).
- Commands are made on **Chat › Chat Commands** and linked with the **Command triggered** trigger (see
  [Chat commands](../chat/commands.md)).
- Cuebot's cloud backups go to **your own Google Drive** and are free (see
  [Backups on Google Drive](../help/google-drive-backups.md)). Streamer.bot's cloud backups are for its Patreon
  supporters ([Streamer.bot: Backup](https://docs.streamer.bot/guide/core/backup)).

## Sharing your own actions

!!! tip "Where to find it"
    **Settings** › **Import / Export** › tab **Export**. ++ctrl+alt+e++ opens the **Import / Export** page; then click the **Export** tab.

![Settings › Import / Export › Export: the lists of actions, commands and timers, and the Details box with Name, Author, Version and Description](../../assets/shots/start/settings-import-export-export.png)

1. Tick the actions, commands, timers and global variables you want to share.
2. **Include what the selected actions use (run actions, queues, commands, timers)** is ticked already, so your friend
   gets the other actions, queues, commands and timers those actions need. Global variables are not added this way:
   tick the ones you want yourself.
3. Under **Details**, fill in a **Name** if you like: it becomes the suggested file name. You can add an **Author**,
   a **Version (optional)** and a **Description** too.
4. Click **Build string**. You get a code that starts with `CUEBOT1:`.
5. Click **Copy** to share it, or **Save file…** for a `.cuebot` file.

## Coming from another bot

Cuebot can also read a backup of one more bot, on the tab **Import from another bot**. See
[Moving from Mix It Up](moving-from-mix-it-up.md).
