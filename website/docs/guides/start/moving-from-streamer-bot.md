---
description: "How to bring your Streamer.bot actions, commands, timers and C# code to Cuebot, on Windows, Mac or Linux, and what does not come along."
---

# Moving from Streamer.bot

Cuebot works the way Streamer.bot does: actions, sub-actions, triggers, `%arguments%`, `~globals~` and queues. You
can bring your Streamer.bot actions across. Text-to-speech is built in, so you do not need Speaker.bot either.

!!! note
    Cuebot is its own project, written from scratch. It is not made by the Streamer.bot team.

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Import / Export** › tab **Import**. ++ctrl+alt+i++ opens the page too. Or press
    ++ctrl+k++ and type "import". **Chat › Chat Commands** › **Import from Streamer.bot…** and **Home › Dashboard** ›
    **Import your actions** lead there too. New to these paths? See [Finding your way around](finding-your-way.md).

![Settings › Import / Export › Import: the big box, and the buttons Preview, Paste, Open file…, Clear and Import selected](../../assets/shots/start/settings-import-export.png)

## Bring your actions across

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

From Streamer.bot, Cuebot brings across actions (with their sub-actions, triggers and queues), commands and timers.
The box takes Streamer.bot's export text, plain JSON, and `.sb` or `.txt` files. The same box also takes a Cuebot code
(it starts with `CUEBOT1:`) or a `.cuebot` file from a friend; a Cuebot code can also carry global variables.

Other things in a Streamer.bot export, like WebSocket servers and clients, are not brought across. **Please check**
names each of them, so you can set them up again in Cuebot (WebSocket servers and clients are on the
[Servers page](../developers/servers.md)).

Speaker.bot steps (**Speak**, **Set Enabled State**, **Set Paused State**, **Stop Speaking**) become Cuebot's own
speech steps. Speaker.bot's Connected and Disconnected triggers have nothing like them in Cuebot.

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

- **Add as copy** (already chosen for most): keeps yours and adds the imported one next to it, like "Raid alert (2)".
- **Overwrite**: replaces yours with the imported one.
- **Skip**: keeps yours and leaves the imported one out. A **queue** you already have starts with this choice, and the
  imported actions use your queue.

A **global variable** you already have gets only **Overwrite** and **Skip**, and starts on **Skip**.

While **Settings › Settings › Backups** › **Back up before an import replaces data** is ticked (it is at first), Cuebot
makes a [backup](../help/backups.md) of your data folder before an import overwrites anything, so you can go back. If
that backup fails, nothing is imported yet: the card **Import without a backup?** asks first, with **Cancel** and
**Import without a backup**.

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

Click **Switch on ticked**, or **Leave all off** to do it later on the Actions, Commands and Timers pages.

### Read the import report

The **Import report** stays on the page after the import. **Still to settle** names what each imported action still
needs; **Check again** looks again. It can have three more lists:

- **Converted**: brought across and ready.
- **Kept as disabled placeholders**: things Cuebot does not have yet. They are kept, switched off, with all their
  settings, so nothing is lost.
- **Please check**: things that may not fit your new setup, like a file path that only exists on your old computer, or
  parts of the export Cuebot did not bring across.

## After the import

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

!!! tip "Where to find it"
    **Settings** › **Import / Export** › tab **Import from another bot**.

Cuebot can bring over your setup from one more bot: from a `.miubackup` file, or a folder with a `.miu3` and a `.db3`
file. First it only looks and shows you a report. Nothing changes before you press **Import**.

You do not have to switch at once. Keep using your other bot, try Cuebot, and import a newer backup later.

1. In the other bot, make a backup of your settings.
2. In Cuebot, click **Choose a backup file…** and pick it, or drop the file on the page. To use a folder, close the
   other bot first and click **Choose a folder…**.
   If you see several profiles, check the name and date before choosing one. Some files only show a file name.
3. Wait a moment. **Cancel** stops the check. Leaving the tab also stops a check in progress.

The report starts with big numbers for your commands, timers and events. Click a number to see only those.

- **Will work**: Cuebot can do the same.
- **Works a little differently**: it works, but not exactly as before. Open it to read how.
- **Needs you**: pick a file, sign in, or answer a question.
- **Needs a look**: Cuebot cannot tell. Check it yourself.
- **Waits for a later version**: a part is still missing in Cuebot.
- **Stays off** means the item won’t run. For settings, **Not moved** means Cuebot won’t use that choice.

An item gets the answer of its worst part. If one step of a command cannot work, the whole command says so.
Check who sends replies in each chat. Cuebot uses the account you choose for that chat.
If a step has only an old reward ID, recreate the reward and select it in Cuebot.
Some moved steps [carry on](../actions/logic-and-branches.md) when a program is closed or a scene, reward, person or file is missing. [History](../actions/history.md#the-steps-of-a-run) shows **Carried on**. A refused permission, a timeout or a wrong setting still stops the list.
Twitch announcements come from the streamer. Twitch steps that take a viewer from the event, fill in a username from text codes or update a redemption only run for Twitch events.
For overlays, check the timer and goal names. If two have the same name, Cuebot adds a number to the second one so each layer shows its own progress. Undo keeps timers and goals with a record of changes to their time or points.
Code from a widget or overlay page stays hidden and does not run. Read it and [approve it in the widget editor](../overlays/widget-editor.md#approve-imported-code), then show the layer. A changed script gets its own copy, so another layer using the old copy keeps it. Cuebot leaves out code larger than 5 MB.
Your own step labels appear as notes or group names. Cuebot leaves text codes in notes as you wrote them.
Check the text codes in your replies too. Cuebot updates references when it gives a counter or shared variable a new name.
If it cannot fill in a code, the command stays off until you check the text. Moving the same profile again keeps the names of temporary variables its commands have set.
For Twitch subscriptions and renewals, Cuebot checks the tier on the event. A command can also reset the wait for an event.
A reward you make again in Cuebot starts its imported command if it has the same name as that command. Otherwise choose the reward in the trigger.
Give each imported webhook a new address. Check the key combinations on the Hotkeys page before turning them on.
Read scripts, program arguments and web request headers before approving each step. A scan can miss a key in free text.
Check file paths on this computer. A file search checks the first 10,000 lines.
Check the audio output and voice aliases. If a speech service or voice changer setting has two possible meanings, choose it again.
Link each currency before moving points steps. Check who counts as present and approve changes to many balances.

**Voices** lists each voice your speech steps used, how many steps use it, and what will speak instead. Click
**Listen** to hear a local voice. Your stream may pick up the sound. See [Voices from another bot](../sound/text-to-speech.md#voices-from-another-bot).

**To do** lists what only you can do, each thing once. Below it is everything Cuebot found. Click a line to see why, or
search for a name.

**Save report…** makes a web page or text file for you. It has the names of your commands in it, so do not share it.
**Copy anonymous summary…** shows only counts and your Cuebot version. You read it first, then you can copy it. Cuebot
sends nothing.

### Import it

Click **Next: import…** above the report. **What happens** lists what comes in, what stays as you made it, and what does
not come in and why.

**Before you import** asks only what your backup needs. If you do not know an answer, leave it as it is.

| Question | If you leave it |
| --- | --- |
| Let a voice on this computer speak until you enter your key? | Those voices stay silent. |
| Which speech service did you use? | Those steps are left out and become a note. |
| What does this quote date mean? | The quotes come in without a date. |
| Bring over your notes about viewers? | They come in. Only you can see them. |
| Which folder is for counter files? | Cuebot suggests one. It writes nothing before you say yes to each file. |
| Use a backup that is older, or has no date? | What would go back to an older version is left out. |

Click **Import**. Cuebot makes a backup of itself first. You can use the rest of Cuebot meanwhile, but commands, timers
and points wait until it is done. **Cancel** puts everything back. If Cuebot closes in the middle, it puts everything
right the next time it starts.

If you or your backup changed something since the list was made, Cuebot looks again and shows you the new list first.
Wait for chat bets, prize wheel spins and viewer queue payments to finish before importing, undoing, finishing or changing the waiting list.

### After the import

Everything that could start by itself is switched off, so your two bots do not both answer.

- **To do** lists what only you can do. Tick what is done. Cuebot remembers it. A button opens the right page.
- **To approve** lists the actions you have to read before they can run. See
  [Locked: approve an imported action](../actions/action-editor.md#locked-approve-an-imported-action).
- **Ready to switch on** appears after you approve something that was on in your other bot. **Switch them on** turns on
  only those. They stay on this list after you close Cuebot. Use **Keep off** to remove a suggestion. You can turn it
  on yourself later. Undo removes suggestions for the things it takes away.

You find all this again under **Your last import** at the top of the tab.

### Viewers who wait

Cuebot gives points and watch time only when it is sure who a viewer is. The others wait. Some get their points by
themselves when they write in your chat, or when YouTube knows their channel. Click **Show the list…** to see who waits
and why.

- **Give to…** gives what they had, with their strikes and their own welcome, to a viewer you choose. You can do that once for each waiting viewer.
- **Leave out…** deletes what they had. A later import does not bring it back.
- **Ask YouTube again** checks YouTube channels. You have to be signed in to YouTube.

### Import again, and switch

You can import a newer backup as often as you like. Cuebot replaces what changed in your other bot, and keeps what you
changed or deleted in Cuebot. Under **Changes you made in Cuebot**, tick only what you want to replace or bring back.
**Use the backup for all listed changes** selects them all. For example, replacing a counter replaces its current number.
Each backup starts with all boxes clear. If the backup is from a different source profile, use a separate Cuebot profile
for its viewers.

Points and watch time follow their own rule. They become the numbers of the backup, plus what your viewers had in Cuebot before
the first import. **What they earned or spent in Cuebot in between is replaced.**

When you stop using your other bot, make one last import and click **I have switched…**. From then on the numbers in
Cuebot count, and a later import leaves them alone. Clicked too early? **I still use my other bot…** takes it back, until
you finish the import.

### Undo or finish

**Undo the import…** first shows what is removed, what is put back, what stays because you changed it, and what is lost.
Nothing happens before you say yes. You can undo only the last import. The preview counts individual viewer rows and
quotes even when it groups them together. Undo counts the Cuebot items it removes. One command can include a separate
action. Undo describes changes to viewers separately.

For the undo, Cuebot keeps old points, notes and strikes of your viewers on this computer. It deletes them after **60 days**, and
gives you at least a week after the notice on this page. A clock change or a long break can extend that week.
Everything you imported stays.

**Finish for good…** deletes them now, together with the viewers who still wait. After that you cannot undo the import,
and points and watch time never come in from a backup again. Earlier Cuebot backups can still hold the waiting
list, starting balances, imported points, watch time, notes and strikes. They leave out undo history. Delete them under **Settings** › **Backups** when you no longer need them.
