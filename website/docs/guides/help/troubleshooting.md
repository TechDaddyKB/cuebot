# Troubleshooting

Something does not work the way you expected? This page helps you find out why, lists common problems with their
fixes, and shows how to ask for help.

## Something does not happen

Your action did not run when it should have? For example, nobody got a thank-you message after a follow. Check these,
in order:

1. **Is it connected?** The top bar has a chip for each service you use, with its state. Look at the Twitch chip: it
   should say **Connected** (with a green dot). No Twitch chip at all means you never set Twitch up. With more than four
   services the chips shrink to small letter badges; point at one to see its name and state.
2. **Is it switched on?** The action must be **On**, and its trigger's switch must be on too. For a chat command, its
   switch on **Chat** › **Chat Commands** must be **On** too ("On: viewers can use this command").
3. **Did the trigger fire?** Open **Home** › **History** › tab **Trigger viewer**, and click the event. **Why did (or
   didn't) this run** names the setting that did not match, like "Minimum viewers is 10, but this event has viewers = 3"
   (see [History](../actions/history.md#trigger-viewer)). The event is not there at all? Then the platform did not send
   it: check the connection. No event yet? Use **Check trigger match** in the
   [Test trigger window](../actions/action-editor.md#testing-run-and-test-trigger) with values you type.
4. **Did a step fail?** In **History** › tab **Action history**, click the run. **Steps** shows the failed step in red,
   and **Open failed step** opens it. Then look at the log: **Home** › **Dashboard** › tab **Log**. Warnings show up
   there, for example a Twitch permission you did not give.
5. **Is the queue paused?** Look at **Automation** › **Queues** (see [Queues](../actions/queues.md)).

![Home › History › Trigger viewer: every event that came in, with its variables](../../assets/shots/actions/home-history-trigger-viewer.png)

## Common problems

### Installing and starting

**Windows says "Windows protected your PC".**
Windows does not know Cuebot well yet, because it is new. Click **More info**, then **Run anyway**. See
[Installing Cuebot](../start/installing.md) and
[Microsoft's note on SmartScreen](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation).

**The window does not show up on Linux.**
Start Cuebot from a terminal to see what it says, or try `--backend=x11`. An AppImage that does not start at all may
need FUSE. See [Linux](linux.md).

**I lost the window.**
Start Cuebot again: the running copy comes to the front. Still off-screen? Close Cuebot and start it with
`--reset-window` (see [Command-line options](command-line-options.md)).

**Hotkeys stopped working after updating on a Mac.**
Cuebot is signed since 1.0.5, so macOS sees it as a new app once when you come from 1.0.4 or older. See "After updating
on a Mac" on [Installing Cuebot](../start/installing.md#mac).

### Signing in and connecting

**Google says "Google hasn't verified this app".**
This happens when you sign in to YouTube. Google is still checking Cuebot's YouTube access. Click **Advanced**, then
**Go to Cuebot (unsafe)**. See
[Google's explanation](https://developers.google.com/apps-script/api/troubleshoot-authentication-authorization).

**A platform says "sign in again".**
The platform ended the sign-in, for example after you changed your password or removed Cuebot's access there. Open
the platform's page under **Connect** and sign in again (see [Your platforms](../platforms/index.md)).

**The bot signed in as me (or the other way round).**
Your browser was logged in as the wrong account. Log in as the right one on the platform's website first, or use a
private window, then sign in again.

**OBS does not connect.**
In OBS, check **Tools › WebSocket Server Settings**: **Enable WebSocket server** must be ticked, and the port (4455 at
first) and password must match Cuebot's (**Show Connect Info** in OBS shows them). If OBS runs on another computer, use
that computer's address as **Host** and allow the port through its firewall. See [OBS Studio](../apps/obs.md) and
[obs-websocket](https://github.com/obsproject/obs-websocket).

### The phone app, decks and other computers

**The phone app says "Can't reach Cuebot".**
The phone app shows this checklist. Go through it on your computer:

1. **Is Cuebot running on your computer?**
2. **May other devices connect?** Go to **Connect** (left rail) › **Servers** › card **Network and security**, tick **Allow LAN
   connections (servers may listen on 0.0.0.0 or a LAN address)**, then click **Apply and restart servers** at the top.
3. **Are the phone and the computer on the same Wi-Fi?** A phone on mobile data, or on a guest Wi-Fi, cannot reach your
   computer.
4. **Does the computer's firewall let Cuebot in?** It needs the REST API port (7475 at first) for the phone app and the
   HTTP server port (7474 at first) for decks.
5. **Does the phone allow it?** On Android, allow **Nearby devices** (local network access) for Cuebot Companion: tap
   **Device settings** on that screen. On iPhone and iPad, turn on **Local Network** for Cuebot Companion: tap
   **Device settings**.

Then tap **Retry**. Still nothing? Pair again: **Buttons** › **Pair the Cuebot phone app** › **Show pairing code**. See
[The phone app](../mods/phone-app.md).

![The phone app's "Can't reach Cuebot" screen with its checklist and Retry button](../../assets/shots/mobile/phone-error-cant-reach-cuebot.png){ width="320" }

![The Network and security card on Connect › Servers, with Allow LAN connections](../../assets/shots/apps/card-servers-network-and-security.png)

**The phone app, a deck or another computer can't reach Cuebot, but the firewall is set up.**
Some apps block connections at a deeper level than the firewall, so even turning the Windows firewall off does not help.
One known case is the ChatGPT / Codex app on Windows: its sandbox service can block every connection that comes in to
your computer. To check, open PowerShell as administrator and run
`Stop-Service "CodexSandboxService.OpenAI.Codex"`, then try again. If that fixes it, stop the service (or close Codex)
while you stream; `Start-Service "CodexSandboxService.OpenAI.Codex"` turns it back on. VPN apps with a "kill switch" or
"block LAN" setting can do the same.

To test without the phone, run this in PowerShell on the computer itself, with your computer's network address:
`Test-NetConnection <your computer's address> -Port 7475` (the phone app) or `-Port 7474` (decks).
**TcpTestSucceeded : False** there means something on the computer is blocking it (see
[Microsoft's Test-NetConnection page](https://learn.microsoft.com/powershell/module/nettcpip/test-netconnection)).

### Overlays

**My overlay is empty in OBS.**
If **On stream** › **Overlays & Widgets** says the overlay server is off or not running, click **Start overlay server**.
Copy the link again with **Copy link**: if someone clicked **New link**, the old link stopped working. Right-click the
browser source in OBS and choose **Refresh**. See [Cuebot's servers](../developers/servers.md) and
[Overlays](../overlays/overlays.md).

**An overlay opened from a file stopped connecting.**
Overlays with **Local file** ticked in OBS, or with an address that starts with `file://`, are no longer let in by
themselves. See [Overlays opened from a file](../developers/servers.md#overlays-opened-from-a-file).

### Chat and commands

**Chat gets two answers to one command.**
Two actions react to it. Often it is the example **!hello** action in the **Examples** group. Turn one of them off.

**`!sr` adds a YouTube video and a Spotify song.**
The **Media Requests** page answers `!sr` too. See [Song requests](../sound/song-requests.md) and
[Media requests](../sound/media-requests.md).

### Sound and speech

**Text-to-speech is silent on Linux.**
Install `espeak-ng`, and one of `pw-play` (PipeWire), `paplay` or `aplay`. See [Linux](linux.md#sound-and-speech).

**Text-to-speech or a sound plays on the wrong device, or not at all, on Windows.**
The log says the output device is busy, for example `Unable to init device Chat (GoXLR). Result: Busy`. That means
another app keeps that device to itself (exclusive mode). So Cuebot plays on your default device instead, rather than
not at all. To get your chosen device back, close the app that uses it, or:

1. In Windows, open **Sound settings › More sound settings › Playback**.
2. Open the device's **Properties › Advanced**.
3. Untick **Allow applications to take exclusive control of this device**
   ([Microsoft's note](https://learn.microsoft.com/windows/win32/coreaudio/exclusive-mode-streams)).

### Everything else

**A feature does not work at all.**
Check whether it is on the [What's experimental](experimental.md) list. Those features have not been tried (or not
fully) with the real app or service, so a report helps a lot.

## Asking for help

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Support** › tab **Report a problem**. Or press ++f1++ anywhere in Cuebot.

![Settings › Support › Report a problem with the form, Include options and report preview](../../assets/shots/help/settings-support.png)

**Report a problem** builds a report for you: your Cuebot version, your system and the recent log.

1. In the card **What went wrong?**, type a short **Title (a short summary)**, like "Follow alert does not show".
2. Fill in the other boxes as well as you can: **What were you doing when it happened?**, **Steps to reproduce**,
   **What did you expect?** and **What did you see instead?** Copy any error message word for word: the log often can't
   show what was on your screen, such as a message in the Assistant chat. Example: "I asked the Assistant to make a
   !lurk command. It showed:" and then the error, copied exactly. Cuebot won't send a report that has only a title,
   unless a crash is attached.
3. Leave the boxes in the **Include** card as they are, unless you have a reason to change them: **Connection states**,
   **App settings (app.json)**, **Module settings files** (tokens, keys and passwords removed), **Recent log lines** and
   **Include account names**. **Refresh collected info** reads them again.
4. Read the **Preview (exactly what will be sent)** card on the right. That is exactly what will be sent. You can
   change or delete anything in it. Once you edit it, the form no longer changes it; **Rebuild preview** throws your
   edits away and builds it again.
5. Click **Send report**. You do not need a GitHub account. **Open the issue** then shows your report in the browser.

Good to know:

- Tokens, passwords, stream keys and private web links are **always removed**. Account names are replaced too, unless
  you tick **Include account names (logins, channel names, user ids)**.
- Reports become **public** issues on GitHub, so anyone can read them.
- Prefer to send it yourself? **Open GitHub issue in browser** opens GitHub with the report filled in, for your own
  GitHub account. **Submit with gh…** shows a command for the [GitHub command-line tool](https://cli.github.com/) and
  runs it with your account when you click **Run command**. You can also **Copy report** or **Save report**. **Open
  reports folder** shows the reports you saved.

!!! warning
    Never paste tokens, passwords or stream keys into an issue or a chat by hand.

### Something went wrong, but Cuebot kept running

Most errors in the Cuebot window do not close Cuebot: your actions, chat and overlays keep going. Cuebot shows a small
**Something went wrong** notice for 20 seconds and writes the details to the log and to a file. **Send report** on the
notice opens the **Report a problem** form with the error filled in. Nothing is sent until you click **Send report**
there. Click anywhere else on the notice to close it. If a page looks wrong afterwards, open another page, or restart
Cuebot when you can.

Missed the notice? **Settings** › **Support** › tab **Report a problem** still works: describe what happened, and the
recent log lines go along.

Some errors still close Cuebot: one while it starts, running out of memory, or the same error over and over.

### Cuebot closed unexpectedly

If Cuebot closed unexpectedly, a bar at the top says so the next time it starts:

- **Send report** sends the crash details and a cleaned-up log (passwords and keys removed) right away, as a public
  GitHub issue. **Open issue** then shows it.
- **Review first…** opens the **Report a problem** form so you can read and change the report before anything is sent.
- **Always send**: tick it to send crash reports by themselves from now on, without asking.
- **Dismiss** hides the bar without sending anything.

**Always send** is the same as **Send crash reports automatically** on the **Report a problem** tab, where you can turn
it off again. It is only for these crashes, never for errors Cuebot kept running through.

Trying an [experimental feature](experimental.md)? Please report how it went, even when it worked.

## Where the log is

![Home › Dashboard › Log: the warnings and errors, with Clear](../../assets/shots/start/home-dashboard-log.png)

- **Home** › **Dashboard** › tab **Log** shows the current log, with the warnings and errors.
- The count of warnings and errors at the bottom right of the window (in the status bar) opens that tab when you click
  it. **Clear** on the **Log** tab empties the list and sets the count back to zero.
- The log files are in the `logs` folder inside your [data folder](your-data.md). ++ctrl+alt+l++ opens it.
