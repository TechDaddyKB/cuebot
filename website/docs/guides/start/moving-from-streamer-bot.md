# Moving from Streamer.bot

Cuebot works the way Streamer.bot does: actions, sub-actions, triggers, `%arguments%`, `~globals~` and queues. You
can bring your Streamer.bot actions across. Text-to-speech is built in, so you do not need Speaker.bot either.

!!! note
    Cuebot is its own project, written from scratch. It is not made by the Streamer.bot team.

## Bring your actions across

![Settings > Import / Export](../../assets/screens/page-import-export.png)

1. In **Streamer.bot**, right-click the actions you want, choose **Export**, and copy the export text.
2. In **Cuebot**, go to **Settings > Import / Export**, tab **Import**.
3. Paste the text into the big box (or click **Paste**). You can also load a file with **Open file…**.
4. Click **Preview**. Nothing runs while you import.
5. Look at **What it needs** on the right and pick what to use instead of things you do not have
   ([more below](#settle-what-it-needs)).
6. Tick what you want and click **Import selected**.
7. Under **Enable imported items**, tick what should be on and click **Switch on ticked**.

Imports bring actions (with their sub-actions, triggers and queues), commands, timers and global variables. The same
box also takes a Cuebot code (it starts with `CUEBOT1:`) or a `.cuebot` file from a friend.

### Settle what it needs

An import can name things from the other computer: an OBS scene, a sound file, a voice. **What it needs** lists the ones
to look at, and which actions use them:

- **missing**: you do not have it. Pick one of yours from the list, or click **Choose…** for a file or folder. Choose
  **Leave as it is** to fix it later.
- **not checked**: Cuebot cannot tell right now. OBS is not connected, for example, or the file is on a network drive.
  Connect OBS yourself and click **Check again**. Cuebot never connects anything to find out.
- **read it yourself**: code, or a raw OBS request. Cuebot does not look inside and never changes it.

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

Each such item has a list with three choices:

- **Add as copy** (already chosen for most): keeps yours and adds the imported one next to it, like "Raid alert (2)".
- **Overwrite**: replaces yours with the imported one.
- **Skip**: keeps yours and leaves the imported one out. A **queue** or global variable you already have starts with
  this choice, and the imported actions use your queue.

Before an import overwrites anything, Cuebot makes a [backup](../help/backups.md) of your data folder, so you can go
back. If that backup fails, nothing is imported and Cuebot asks first.

An import is all or nothing. If something cannot be saved, for example because the disk is full, Cuebot puts everything
back as it was and tells you what went wrong.

### Switch on what you imported

Nothing you import can start by itself. Actions with triggers, commands and timers come in switched **off**. After the
import, **Enable imported items** lists them:

- Normal items are already ticked. Untick what you do not want yet.
- Items that run **code** or **programs**, press keys, change files, make **web requests**, control another Cuebot or
  send raw requests to OBS and other apps are not ticked. Neither are items that read files or the clipboard when the
  import can also send things, like chat messages. The same goes for an action that runs one of them. Open them on the Actions page, read what they do, and tick them only if you trust them.
- Items that were off in the import, and items that **still need** something, are not ticked either.

If you tick something that still needs a scene, file, voice or account, **Switch on ticked** asks first: **Switch on only
the ready ones**, **Switch on all ticked anyway** or **Cancel**. An action counts as needing what the imported actions it
runs need.

Click **Switch on ticked**, or **Leave all off** to do it later on the Actions, Commands and Timers pages.

### Read the import report

The **Import report** stays on the page after the import. **Still to settle** names what each imported action still
needs; **Check again** looks again. It can have three more lists:

- **Converted**: brought across and ready.
- **Kept as disabled placeholders**: things Cuebot does not have yet. They are kept, switched off, with all their
  settings, so nothing is lost.
- **Please check**: things that may not fit your new setup, like a file path that only exists on your old computer.

## After the import

1. **Sign in again.** Streamer.bot sign-ins do not come across. Sign in on each page under **Platforms** (see
   [Your platforms](../platforms/index.md)).
2. **Connect OBS** on **Apps > Stream apps** (see [OBS Studio](../apps/obs.md)).
3. Test your most important actions with **Test trigger…**.

## What stays the same

- The same variable signs: `%user%`, `%input0%`, `~myGlobal~` and functions like `$math()$`. See
  [Variables](../actions/variables.md).
- **Run C# code** (Streamer.bot's "Execute C# Code") runs your C# code, with Streamer.bot's `CPH` methods. Almost all of them work. See
  [Writing code](../developers/writing-code.md).
- Cuebot's **WebSocket server (Streamer.bot API)** on **Apps > Servers** speaks Streamer.bot's language, so overlays
  and tools made for Streamer.bot keep working. Turn it on there first and give
  the tools its password (see [WebSocket API](../developers/websocket-api.md)). Overlays opened from a file need
  [one more step](../developers/servers.md#overlays-opened-from-a-file).
- The start options `/headless` and `/resetwindow` work (see [Command-line options](../help/command-line-options.md)).

## What is different

- Cuebot runs on **Linux** and **Mac** as well as Windows (see [Installing Cuebot](installing.md)).
- Code steps can also be **Python**, with the **Run Python code** sub-action (see [Python](../developers/python.md)).
- Any action can be turned into one C# or Python script (see [Export to code](../developers/export-to-code.md)).
- Every action can also be seen and edited as a [flowchart](../actions/flowchart.md).
- Commands are made on **Automation > Commands** and linked with the **Command triggered** trigger (see
  [Chat commands](../chat/commands.md)).
- Cloud backups go to **your own Google Drive** (see [Backups on Google Drive](../help/google-drive-backups.md)).

## Sharing your own actions

![Settings > Import / Export > Export](../../assets/screens/import-export-export.png)

**Settings > Import / Export**, tab **Export**: tick the actions, commands, timers and global variables you want, and
click **Build string**. You can add an **Author**, a **Description** and a **Version** first, if you like. You get a code that starts with `CUEBOT1:`. Click **Copy** to share it, or **Save file…** for a
`.cuebot` file. Tick **Include what the selected actions use** so your friend gets everything they need.
