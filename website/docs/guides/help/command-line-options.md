# Command-line options

Most people never need this page. Command-line options are extra words you add when you start Cuebot, to change how it
starts. For example, `--minimized` starts Cuebot hidden in the tray, so it is ready before you open OBS.

## Where to type them

- **Windows:** add them to a shortcut. Right-click the shortcut, choose **Properties**, and add them at the end of
  **Target**, after a space.
- **Mac:** close Cuebot first. Then type them in **Terminal** after `open -a Cuebot --args`, like
  `open -a Cuebot --args --minimized`. (If Cuebot is still running, `open` only brings it to the front and the options
  are not used.)
- **Linux:** add them after the program name in a terminal, or in your app menu's shortcut.

## The options

| Option | What it does |
| --- | --- |
| `--minimized` | Start hidden in the tray (or minimized when there is no tray). Same as the **Start minimized** box under **Settings** › **Settings** › **General** › card **Window and tray**. Also works as `--minimised` or `--tray`. |
| `--headless` | Start with no window at all. Everything else runs, and the log is written to the terminal and the log file. Good for a computer without a screen. Stop it with ++ctrl+c++ (or `--shutdown`, below). |
| `--data <folder>` | Use another [data folder](your-data.md). For a second setup or a USB stick. `--data=<folder>` works too. |
| `--profile <name>` | Open this [profile](../platforms/profiles.md) (persona), like `--profile "Night Owl"`. The profile's name or its id both work. If Cuebot is already running, it switches to that profile. One shortcut per persona makes switching a double-click. |
| `--reset-window` | Forget where the window was and how big it was. Use it when the window is off-screen. Also works as `--resetwindow`. |
| `--shutdown` | Close a Cuebot that is already running on the same data folder, with a window or headless. |
| `--mcp-stdio` | For AI apps: lets an app like Claude Desktop talk to a running Cuebot. See [AI apps](../ai/ai-apps.md). |
| `--backend=wayland` / `--backend=x11` | Linux only: choose how the window is drawn. Write it with `=`: `--backend x11` (with a space) does not work. See [Linux](linux.md#wayland-and-x11). |
| `--help` | List the options. Also works as `-h` or `-?`. |

Every option also works with `/` instead of `--`, like Streamer.bot's `/headless`, `/resetwindow` and `/shutdown`. The
one exception is `--backend=…` on Linux: it only works with `--`.

!!! tip "Where to find it in Cuebot"
    **Settings** (left rail, at the bottom) › **Settings** › **About** (a sub-page, listed under the page name) › card
    **Startup switches** lists every option with a short explanation. Or press ++ctrl+k++ and type "startup".

<!-- SHOT: Settings › About › card Startup switches showing the full option list (after PR 94) -->

## Environment variables

These are settings you put in your computer's environment instead of on the command line.

| Variable | What it does |
| --- | --- |
| `CUEBOT_DATA` | The data folder, like `--data`. `--data` wins if you use both. |
| `CUEBOT_BACKEND` | Linux: `wayland` or `x11`. `--backend=` wins if you use both. |
| `CUEBOT_WAYLAND_TIMEOUT` | Linux: seconds to wait for a Wayland window before trying X11 (20 if not set). |

## Only one Cuebot at a time

If you start Cuebot while it is already running, the running window comes to the front and the new one closes. (With
`--profile`, the running Cuebot switches to that profile instead.) That way two copies can never write the same files.
Copies with **different** data folders can run side by side.

## Something wrong?

- **"There is no profile '…' (--profile)" in the log.** The name is spelled differently. Check it under **Settings** ›
  **Settings** › **Profiles**; put names with spaces in quotes.
- **"--data needs a folder" or "--profile needs a profile name".** Write the folder or the name right after the option.
- **The option seems to do nothing on a Mac.** Cuebot was still running. Close it and try again.
