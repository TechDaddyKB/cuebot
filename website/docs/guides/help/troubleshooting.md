# Troubleshooting

Something does not work the way you expected? This page helps you find out why, lists common problems with their
fixes, and shows how to ask for help.

## Something does not happen

![Chat > History > Trigger viewer: every event that came in](../../assets/screens/history-trigger-viewer.png)

Your action did not run when it should have? Check these, in order:

1. **Is it connected?** The top bar shows a chip for each connection. No Twitch chip means Twitch is not connected.
2. **Is it switched on?** The action must be **On**, and its trigger's switch must be on too. For a command, the
   command must be **Enabled** on **Automation > Commands**.
3. **Did the trigger fire?** Open **Chat > History**, tab **Trigger viewer**, and click the event. **Why did (or didn't)
   this run** names the setting that did not match, like "Minimum viewers is 10, but this event has viewers = 3" (see
   [History](../actions/history.md#trigger-viewer)). The event is not there at all? Then the platform did not send it:
   check the connection. No event yet? Use **Check trigger match** in the
   [Test trigger window](../actions/action-editor.md#testing-run-and-test-trigger) with values you type.
4. **Did a step fail?** In **History**, tab **Action history**, click the run. **Steps** shows the failed step in red, and
   **Open failed step** opens it. Then look at the log: **Home > Dashboard**, tab **Log**. Warnings show up there, for
   example a Twitch permission you did not give.
5. **Is the queue paused?** Look at **Automation > Queues** (see [Queues](../actions/queues.md)).

## Common problems

**Windows says "Windows protected your PC".**
Windows does not know Cuebot well yet, because it is new. Click **More info**, then **Run anyway**.

**Google says "Google hasn't verified this app".**
Google is still checking Cuebot's YouTube access. Click **Advanced**, then **Go to Cuebot**.

**A platform says "sign in again".**
The platform ended the sign-in, for example after you changed your password or removed Cuebot's access there. Open
the platform's page under **Platforms** and sign in again (see [Your platforms](../platforms/index.md)).

**The bot signed in as me (or the other way round).**
Your browser was logged in as the wrong account. Log in as the right one on the platform's website first, or use a
private window, then sign in again.

**OBS does not connect.**
In OBS, check **Tools > WebSocket Server Settings**: **Enable WebSocket server** must be ticked, and the port and
password must match Cuebot's. If OBS runs on another computer, use that computer's address as **Host** and allow the
port through its firewall. See [OBS Studio](../apps/obs.md).

**The phone app, a deck or another computer can't reach Cuebot, but the firewall is set up.**
Some apps block connections at a deeper level than the firewall, so even turning the Windows firewall off does not help.
One known case is the ChatGPT / Codex app on Windows: its sandbox service can block every connection that comes in to
your computer. To check, open PowerShell as administrator and run
`Stop-Service "CodexSandboxService.OpenAI.Codex"`, then try again. If that fixes it, stop the service (or close Codex)
while you stream; `Start-Service "CodexSandboxService.OpenAI.Codex"` turns it back on. VPN apps with a "kill switch" or
"block LAN" setting can do the same. To test without the phone, run `Test-NetConnection <your computer's address> -Port 7475`
on the computer itself: **TcpTestSucceeded : False** there means something on the computer is blocking it.

**My overlay is empty in OBS.**
If **Overlays > Overlays & Widgets** says the overlay server is off or not running, click **Start overlay server**.
Copy the link again with **Copy link**: if someone clicked **New link**, the old link stopped working. Right-click the
browser source in OBS and choose **Refresh**. See [Cuebot's servers](../developers/servers.md) and [Overlays](../overlays/overlays.md).

**An overlay opened from a file stopped connecting.**
Overlays with **Local file** ticked in OBS, or with an address that starts with `file://`, are no longer let in by
themselves. See [Overlays opened from a file](../developers/servers.md#overlays-opened-from-a-file).

**Chat gets two answers to one command.**
Two actions react to it. Often it is the example **!hello** action in the **Examples** group. Turn one of them off.

**Text-to-speech is silent on Linux.**
Install `espeak-ng`, and one of `pw-play` (PipeWire), `paplay` or `aplay`. See [Linux](linux.md#sound-and-speech).

**Text-to-speech or a sound plays on the wrong device, or not at all, on Windows.**
The log says the output device is busy, for example `Unable to init device Chat (GoXLR). Result: Busy`. That means
another app keeps that device to itself (exclusive mode). So Cuebot plays on your default device instead, rather than
not at all. To get your chosen device back, close the app that uses it, or:

1. In Windows, open **Sound settings > More sound settings > Playback**.
2. Open the device's **Properties > Advanced**.
3. Untick **Allow applications to take exclusive control of this device**.

**The window does not show up on Linux.**
Start Cuebot from a terminal to see what it says, or try `--backend=x11`. See [Linux](linux.md).

**A feature does not work at all.**
Check whether it is on the [What's experimental](experimental.md) list. Those features have not been tried with the
real app or service yet, so a report helps a lot.

**`!sr` adds a YouTube video and a Spotify song.**
The **Media Requests** page answers `!sr` too. See
[Song requests](../sound/song-requests.md) and [Media requests](../sound/media-requests.md).

**The phone app does not connect.**
Open **Settings > Troubleshooting** in the app: it goes through the usual causes one by one. See
[The phone app](../mods/phone-app.md).

**Hotkeys stopped working after updating on a Mac.**
Cuebot is signed since 1.0.5, so macOS sees it as a new app once when you come from 1.0.4 or older. See "After updating on a Mac" on [Installing Cuebot](../start/installing.md#mac).

**I lost the window.**
Start Cuebot again: the running copy comes to the front. Still off-screen? Close Cuebot and start it with
`--reset-window`.

## Asking for help

![Settings > Support](../../assets/screens/page-support.png)

**Settings > Support**, tab **Report a problem**, builds a report for you: your Cuebot version, your system and the
recent log.

![The What went wrong? card with Title, What were you doing and the other boxes](../../assets/screens/card-what-went-wrong.png)

1. Type a short **Title**, like "Follow alert does not show".
2. Say what you were doing when it happened, and what you saw instead. Copy any error message word for word: the log
   often can't show what was on your screen, such as a message in the Assistant chat. Example: "I asked the
   Assistant to make a !lurk command. It showed:" and then the error, copied exactly. Cuebot won't send a report that has only a
   title, unless a crash is attached.
3. Leave the boxes in the **Include** card as they are, unless you have a reason to open the card and change them.
4. Read the **Preview** on the right. That is exactly what will be sent. You can change or delete anything in it.
5. Click **Send report**. You do not need a GitHub account. **Open the issue** then shows your report in the browser.

![The Preview card showing exactly what will be sent, with Send report](../../assets/screens/card-preview-exactly-what-will-be-sent.png)

Good to know:

- Tokens, passwords, stream keys and private web links are **always removed**. Account names are replaced too, unless
  you tick **Include account names**.
- Reports become **public** issues on GitHub, so anyone can read them.
- Prefer to send it yourself? **Open GitHub issue in browser** opens GitHub with the report filled in, for your own
  GitHub account. You can also **Copy report** or **Save report**. **Open reports folder** shows the reports you saved.

### Something went wrong, but Cuebot kept running

Most errors in the Cuebot window no longer close Cuebot: your actions, chat and overlays keep going. Cuebot shows a small
**Something went wrong** notice and writes the details to the log and to a file. **Send report** on the notice opens the
**Report a problem** form with the error filled in. Nothing is sent until you click **Send report** there. Click anywhere
else on the notice to close it. If a page looks wrong afterwards, open another page, or restart Cuebot when you can.

Some errors still close Cuebot: one while it starts, running out of memory, or the same error over and over.

### Cuebot closed unexpectedly

If Cuebot closed unexpectedly, it says so the next time it starts and offers to send a report. Tick **Send crash
reports automatically** to let Cuebot do that by itself. That is only for these crashes, never for errors Cuebot kept running through.

Trying an [experimental feature](experimental.md)? Please report how it went, even when it worked.

!!! warning
    Never paste tokens, passwords or stream keys into an issue or a chat by hand.

Press ++f1++ anywhere in Cuebot to open the Support page.

## Where the log is

![The Dashboard; its Log tab shows warnings](../../assets/screens/page-dashboard.png)

In the `logs` folder inside your [data folder](your-data.md). ++ctrl+alt+l++ opens it. The **Log** tab on
**Home > Dashboard** shows the current log.
