# Watchers

A **watcher** keeps an eye on your computer and starts your actions when something changes there: a new file, a new
line in a log, or a program that opens. Handy for games that write what happens to a file. For example: when your game
writes "You died" to its log, add one to a death counter.

!!! tip "Where to find it"
    **Automation** (left rail) › **Watchers**. Or press ++ctrl+k++ and type "watchers".

![The Watchers page: the buttons + Folder watcher, + File tail and + Process watcher at the top right, the page text, and the tabs Folders, File tails and Processes](../../assets/shots/actions/automation-watchers.png)

## The three kinds

The page has three tabs, one per kind. The buttons that add them sit at the top right.

| Button | Tab | Starts actions when … | Example |
| --- | --- | --- | --- |
| **+ Folder watcher** | **Folders** | a file appears, changes, is deleted or renamed in a folder | a new screenshot or clip |
| **+ File tail** | **File tails** | a new line is added to the end of a text file | a game writes "You died" to its log |
| **+ Process watcher** | **Processes** | a program starts or stops | switch to the "Gaming" scene when your game opens |

## Set one up

1. Go to **Automation** › **Watchers** and click the button for the kind you want, like **+ File tail**. A new watcher
   appears on its tab, called `File tail` (or `Folder watcher`, `Process watcher`). **It starts switched off.**
2. Give it a **Name** you will recognise, like `Game log`.
3. Fill in what to watch:
    - Folder watcher: the **Folder** (click **Browse…** to pick it), and if you like **Files**, like `*.png`.
    - File tail: the **File** (click **Browse…** to pick it).
    - Process watcher: the **Process**, the program's file name as Task Manager shows it, like `obs64` (with or
      without `.exe`).
4. Switch it **On**. The status line under it should say **Running**.
5. Go to **Automation** › **Actions**, open the action that should run, click **+ Add trigger** and add the matching
   trigger: **File created**, **File changed**, **File deleted**, **File renamed**, **File tail line**, **Process
   started** or **Process stopped** (all in the **System** group).
6. In the trigger's **Watcher** box, type the watcher's name. Leave it empty to run for **every** watcher of that kind.

## How each kind behaves

**Folder watchers**

- **Fire on:** picks which changes count: **Created**, **Changed**, **Deleted**, **Renamed**.
- Changes to the same file that come very close together (within a quarter of a second) count as one.
- **File changed** also reads small text files (up to 256 KB): `%fileSize%`, `%lineCount%`, and each line as
  `%line0%`, `%line1%`, ...
- A folder that does not exist (yet) is tried again every 5 seconds. The status says `Waiting: Folder not found: …`.

**File tails**

- Only lines added **after** the tail starts count. The lines already in the file are skipped.
- If the file gets emptied or replaced by a shorter one, Cuebot starts reading again from the top.
- The file is checked twice a second. A missing file shows `Waiting: File not found: …` until it appears.

**Process watchers**

- **Process started** fires for the first copy of the program, **Process stopped** when the last copy closes.
- Programs already running when Cuebot starts do not fire "started".
- Programs are checked every 2 seconds. On Linux, a program is found by its short name (at most 15 letters).

Paths may use environment variables, like `%APPDATA%\Game\log.txt` on Windows.

## Every setting

All three kinds have these:

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | The name you type in the trigger's **Watcher** box. | `Folder watcher`, `File tail` or `Process watcher` |
| **On** / **Off** | On: start watching. Off: pause it without deleting it. | Off |
| **Duplicate** | Makes a copy of this watcher to change. | — |
| **Remove** | Deletes this watcher. | — |

And per kind:

| Setting | Kind | What it does | Default |
| --- | --- | --- | --- |
| **Folder** (+ **Browse…**) | Folder | The folder on your computer to keep an eye on. | empty |
| **Files** | Folder | Which files to watch, like `*.txt;*.log` (several with `;`). Empty means every file. | empty |
| **Include subfolders** | Folder | Also watch the folders inside the folder. | Off |
| **Fire on:** **Created** / **Changed** / **Deleted** / **Renamed** | Folder | Which changes run the trigger. | all ticked |
| **File** (+ **Browse…**) | File tail | The text file to read new lines from, like a game's log file. | empty |
| **Skip empty lines** | File tail | Ignore lines with nothing on them. | Ticked |
| **Process** | Process | The program's file name, like `obs64`. | empty |

## Triggers and variables

| Trigger | Gives the action |
| --- | --- |
| **File created** | `%fileName%`, `%filePath%`, `%folder%`, `%watcherName%` |
| **File changed** | the same, plus `%fileSize%`, `%lineCount%`, `%line0%`, `%line1%`, ... |
| **File deleted** | `%fileName%`, `%filePath%`, `%folder%`, `%watcherName%` |
| **File renamed** | `%fileName%`, `%oldFileName%`, `%filePath%`, `%oldFilePath%`, `%watcherName%` |
| **File tail line** | `%line%` (the new line), `%fileName%`, `%filePath%`, `%watcherName%` |
| **Process started** | `%processName%`, `%processId%`, `%path%`, `%watcherName%` |
| **Process stopped** | `%processName%`, `%processId%`, `%watcherName%` |

All the details: [System triggers](../../reference/triggers/system.md).

## Something wrong?

| Problem | Fix |
| --- | --- |
| Nothing happens | New watchers start **Off**: switch it **On**. Then check that the trigger's **Watcher** box has the watcher's exact name (or is empty). |
| The status says `Off` or `Stopped` | Switch the watcher **On**. |
| `Waiting: Folder not found: …` or `Waiting: File not found: …` | The path is wrong, or the folder or file does not exist yet. Use **Browse…**. Cuebot keeps trying. |
| `Error: No file selected` or `Error: No process name` | Fill in the **File** or the **Process** box. |
| The file tail misses the first lines | Lines that were in the file before the tail started are skipped on purpose. Only new lines count. |
| **Process started** does not fire for a program that is already open | It only fires when the program starts while Cuebot runs. Close and reopen the program. |
| The process watcher never fires on Linux | Use the program's short name, as `ps` or `top` shows it (at most 15 letters). |
