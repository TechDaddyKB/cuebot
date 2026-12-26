# Dashboard

The Dashboard is the first page you see when Cuebot starts. It tells you at a glance whether you are ready to go live,
what just happened on your stream and why, and keeps the actions you need while streaming one click away. For example:
a viewer typed `!hello` and nothing answered? The Dashboard shows the message, and **Why?** tells you which action
should have run.

!!! tip "Where to find it"
    **Home** (left rail) › **Dashboard**. Or press ++ctrl+k++ and type "dashboard".

![The Dashboard: four tiles at the top, the checklist and the Events list on the left, Ready to stream?, Pinned actions and Runs on the right](../../assets/shots/start/home-dashboard.png)

From top to bottom, the Dashboard has:

1. four **tiles** and the **Connect all** button;
2. on the left: the checklist **Get ready for your first stream** (only on a new profile), then the **Events** and
   **Log** tabs;
3. on the right: the cards **Ready to stream?** and **Pinned actions**, then the **Runs** and **Connections** tabs, and
   the **Setup checklist** link.

New to the parts of the window, like cards and tabs? See [Finding your way around](finding-your-way.md).

## The four tiles

| Tile | What it shows |
| --- | --- |
| **CONNECTED** | How many of the services you use are connected, like "2 of 3 you use". Under it: "Everything you use is connected", or which ones are not ("Not connected: OBS"), or which has an error. "None yet" means you have not set up anything. |
| **RUNS TODAY** | How many times your actions ran today, and how many of those failed ("No failures", "1 failed"). |
| **EVENTS TODAY** | How many things happened today that can start an action: chat messages, follows, hotkeys and so on, and the time of the last one. |
| **PROBLEMS** | How many warnings and errors Cuebot wrote to the **Log** tab. Open that tab to read them. |

A service counts as "one you use" once you signed in to it, saved its key, set it to connect by itself, or it was
connected since Cuebot started. Services you never set up are not counted.

### Connect all

When something is set up but not connected, **Connect all** shows under the tiles, with the list of what it would
connect ("Set up, but not connected: OBS, Kick").

1. Click **Connect all**.
2. Cuebot connects them all at once. The line beside the button then says how it went, like "All 2 are connected." or
   "1 of 2 connected. OBS: It did not answer in time."

Services you never set up are left alone.

## The setup checklist

![The checklist on a new profile: sign in, the first command with its preview, OBS, and an overlay](../../assets/shots/start/home-dashboard-first-run.png)

A new [profile](../platforms/profiles.md) starts with the card **Get ready for your first stream**. It takes you
through the four things most streamers do first. Do the steps in any order, stop any time and go on later. The card
title shows how far you are, like "1 of 4 done".

1. **Sign in to a platform.** Pick Twitch, YouTube, Kick or Rumble in the list, then click **Sign in to …**. It opens
   the sign-in card of that platform's page. Afterwards the step shows who you signed in as.
2. **Make your first command.** Change the word (`!hello`) and the answer if you like. The preview below shows what
   Cuebot would write to a made-up viewer; nothing is sent. **Make it, off for now** makes the command and its action
   together, both switched off until you say so. **Turn on** switches both on. **Edit the command** and **Edit the action** open what was made.
3. **Connect OBS (optional).** It lets Cuebot switch scenes; chat and overlays work without it. **Set up OBS** opens the [OBS](../apps/obs.md) connection card. Only want chat? Click **Skip OBS**;
   **Do it after all** puts the step back.
4. **Add an overlay to OBS.** The button says **Make an overlay** when you have none: it makes an
   [overlay](../overlays/overlays.md) with a chat box. Then it says **Copy its link**: paste the link into an OBS browser
   source, at the size Cuebot tells you. The step is done once the overlay's page connects. **Open Overlays** opens the
   Overlays page, and **Skip the overlay** skips it.

Each step says **To do**, **Done**, **Skipped** or **Not working**, and why. For example, step 4 is **Not working** while the
overlay server is off; its button then says **Start overlay server**. Doing a step again never makes anything twice.

At the bottom of the card:

- **Import your actions** (next to "Coming from Streamer.bot?") opens **Import / Export**. See
  [Moving from Streamer.bot](moving-from-streamer-bot.md).
- **Hide this checklist** puts the card away. The **Setup checklist** link, at the bottom of the right side, brings it
  back.

A profile that was set up before the checklist existed does not get it by itself; click **Setup checklist** if you
want it.

## Ready to stream?

![The Ready to stream? card, with a line for chat and for each overlay](../../assets/shots/start/card-dashboard-live-readiness.png)

The card **Ready to stream?** answers "will my stream work right now?". Its title line shows the result, like "2 of 3
ready", and names what does not work in red. The card stays folded until there is something to check. It checks, for this profile:

- **chat** on each platform you signed in to (or one **Chat** line that says no platform is signed in);
- **OBS**, when you use it;
- each **overlay**.

Each check says one of these:

| It says | That means |
| --- | --- |
| **Ready** | Cuebot saw it work, not long ago. |
| **Not working** | It does not work now, or it failed and is being tried again. The line says what that stops, like "Scene switching and every other OBS step do not work." |
| **Check again** | It worked, but that was a while ago or before a reconnect. |
| **Not checked yet** | Nothing has been seen yet, like a chat nobody has written in since Cuebot started. |

Under each check is when it was last checked ("Checked 2 minutes ago.", or "Never checked."), and one button that
helps:

- **Sign in** opens the platform's sign-in card.
- **Reconnect** tries again. If that fails, the button becomes **Open …** and takes you to that service's page.
- **Open Chat**: **chat** is ready only when a real message arrives; test messages do not count. Write one in your own
  chat to check.
- **Check now** / **Check again**: **OBS** is asked which scene it shows ("It showed the scene "Gameplay" when asked.").
  That happens when it connects and when you click the button; it changes nothing in OBS.
- **Copy link** / **Start server**: an **overlay** is ready while its page is connected, in OBS or in a browser.

Below the checks:

- **Refresh checks** asks OBS again and looks at every check again.
- **Choose checks** opens a list: ticked means this profile needs it. Untick what you do not use.

![Choose checks: tick the checks this profile needs](../../assets/shots/start/home-dashboard-choose-checks.png)

Checks only look. They never run an action and never go live.

## Pinned actions

**Pinned actions** are your own buttons for the actions you need while streaming, always in the same place.

1. Pick an action in **Pick an action** (the ones that ran recently are at the top).
2. Click **Pin**. It is added below the others.
3. Click **Run** beside it to really run it, right now.

Each pin shows when it last ran ("Last run 21:05:12", or "(failed)"). **⋯** has **Move up**, **Move down** and
**Unpin**. A pin follows its action when you rename it. Each profile has its own pins.

When a pinned action cannot run, its **Run** button is greyed out and the line says why:

- "This action was deleted." Unpin it, or bring it back on the Actions page.
- "This action is turned off."
- "This action has no steps that are on."
- "Needs OBS, which is not connected." (the same for VTube Studio), or "Needs Twitch, and you are not signed in to it."
  (the same for YouTube, Kick, Rumble and Spotify).

## What just happened: Events and Log

### Events

The **Events** tab has one line for each thing that happened, newest first: the time, where it came from (like
**Twitch** or **Core**), what it was, who did it, and the details. Little labels add more, like **first words**,
**mod**, the command that was used, **on cooldown**, **not allowed**, the amount, or **test**.

On the right of each line is what it started: "No action ran", "1 action", "2 actions, 1 failed" or "A trigger could
not be checked". Problems are red.

- The buttons above the list show only some events: **All**, **Chat**, **Follows**, **Subs** (subscriptions, gifts and
  memberships), **Tips** (tips, bits, Super Chats, Kicks and rants), **Raids** (raids and hosts), **Other** (everything
  else, like OBS and hotkeys) or **Problems** (events where an action failed).
- **Why?** opens the [Trigger viewer](../actions/history.md) at that event: which actions it started, and why the
  others did not run.

### Log

![The Log tab: Cuebot's warnings and errors, with Clear](../../assets/shots/start/home-dashboard-log.png)

The **Log** tab lists Cuebot's own messages, with the warnings and errors that the **PROBLEMS** tile and the status bar
count, like a missing Twitch permission. **Clear** empties the list and sets the problems count back to 0; nothing else
is deleted. Clicking the problems count in the status bar opens this tab.

Need the full log files? Press ++ctrl+alt+l++ to open the log folder.

## Runs and Connections

- **Runs** lists the actions that ran, newest first, with what started them (like **Manual** or a trigger) and, in
  red, **Failed** and the error. "No actions have run yet." until the first one. For every step of a run, open
  [History](../actions/history.md).
- **Connections** lists every service Cuebot can connect to, with its state. Hover one to read its last message.

![The Connections tab: every service and its state](../../assets/shots/start/home-dashboard-connections.png)

## Every setting

The Dashboard has only a few things you choose. Cuebot remembers them per profile (in `dashboard.json`). The **Events** filter is not remembered: it starts on **All**.

| Setting | What it does | Default |
| --- | --- | --- |
| Checklist shown | **Hide this checklist** / **Setup checklist** | Shown on a new profile |
| Platform (checklist step 1) | Which platform the **Sign in** button opens | Twitch |
| Skip OBS / Skip the overlay | Marks the step **Skipped** | Not skipped |
| **Choose checks** | Which readiness checks this profile needs | All |
| Pinned actions | Your pins and their order | None |

## Something wrong?

- **CONNECTED says "None yet" but I signed in.** Signing in counts once the sign-in is saved. Open the platform's page
  and check its card says it is connected; then look again.
- **Chat stays Not checked yet.** It is ready only when a real chat message arrives. Write one in your own chat.
- **OBS is Not working: "No reply within … seconds."** Check that OBS is open and its WebSocket server is on. See
  [OBS](../apps/obs.md).
- **An overlay stays Not checked yet.** Its page has not connected since Cuebot started. Open OBS (or the link in a
  browser); **Copy link** gives you the link again.
- **A pin's Run button is grey.** Read the line under it; it says why.
- **A viewer used a command and nothing happened.** Find the message under **Events** and click **Why?**. See also
  [Troubleshooting](../help/troubleshooting.md).

## On your phone

The phone app has a **Dashboard** too, with your connections, pinned actions, subathon timers, goals and top spenders.
See [The phone app](../mods/phone-app.md).

![The phone app's Dashboard: profile, connection chips, quick actions and a running subathon timer](../../assets/shots/mobile/phone-dashboard-top.png){ width="320" }
