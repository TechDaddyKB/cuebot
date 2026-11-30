# The Dashboard

**Home > Dashboard** is the first page you see. It tells you whether you are ready, what just happened and why, and
keeps the actions you need at hand.

![The Dashboard](../../assets/screens/page-dashboard.png)

## The setup checklist

![The checklist on a new profile, with the first command and its preview](../../assets/screens/dashboard-setup.png)

A new [profile](../platforms/profiles.md) starts with **Get ready for your first stream**. Do the steps in any order,
stop any time and go on later:

1. **Sign in to a platform.** Pick Twitch, YouTube, Kick or Rumble; the button opens its sign-in. Afterwards the step
   shows who signed in.
2. **Connect OBS.** The button opens the [OBS](../apps/obs.md) connection. Only want chat? **Skip OBS**.
3. **Make your first command.** Change the word and the answer if you like, and read the preview: it uses a made-up
   viewer, and nothing is sent. **Make it, off** makes the command and its action together, both switched off.
   **Turn on** switches both on.
4. **Add an overlay to OBS.** Makes an [overlay](../overlays/overlays.md) with a chat box and copies its link for an OBS
   browser source. The step is done once the overlay's page connects. You can skip this one too.

Each step says **To do**, **Done**, **Skipped** or **Blocked** (and why). Doing a step again never makes anything twice.
**Hide this checklist** puts it away; **Setup checklist**, below the right column, brings it back. A profile that was
set up before does not get the list by itself.

## Connected

**Connected** counts only what you use: "2 of 3 you use". A connection counts when you signed in, saved its key, set it to
connect by itself, or used it since Cuebot started. The **Connections** tab lists all of them.

**Connect all** connects everything you set up that is not connected, and says what did not work. Services you never set
up are left alone.

## Live readiness

![The readiness card: Twitch chat passes, OBS is blocked](../../assets/screens/dashboard-readiness.png)

The checks for this profile: chat on each platform you use, OBS, and each overlay.

| It says | That means |
| --- | --- |
| **Passing** | Cuebot saw it work, not long ago. |
| **Blocked** | It does not work now, or it failed and is being tried again. The line says what that stops. |
| **Stale** | It worked, but that was a while ago or before a reconnect. |
| **Unverified** | Nothing has been seen yet, like a chat nobody has written in. |

- Under each check is when it was last **checked**, and one button that helps, like **Reconnect**. If reconnecting fails,
  the button opens that service's page.
- **Chat** passes when a real message arrives; test messages do not count. Write one in your own chat to check.
- **OBS** is asked which scene it shows. That happens when it connects and when you click **Refresh checks**; it
  changes nothing.
- **Overlays** pass while their page is connected, in OBS or in a browser.
- **Choose checks** leaves out what this profile does not need.

Checks only look. They never run an action and never go live.

## Pinned actions

Pick an action and click **Pin**. Pins stay where you put them (⋯ moves or unpins them), also when you rename the
action. **Run** really runs it.

When a pinned action cannot run, its button is off and the line says why: it was deleted, it is turned off, it has no
steps, or it needs OBS and OBS is not connected. Each profile has its own pins.

## What just happened

**Events** has one line for each thing that happened: when, where, what, who. Little labels add more, like **first
words**, **mod**, the command that was used, **on cooldown** or **not allowed**. On the right is how many actions it
started, or that one failed.

- The buttons above the list show only **Chat**, **Follows**, **Subs**, **Tips**, **Raids**, **Other** or **Problems**
  (an action failed).
- **Why?** opens the [Trigger viewer](../actions/history.md#trigger-viewer) at that event: which actions it started, and
  why the others did not run.

Other tabs: **Log** (warnings and errors), **Runs** (the actions that ran) and **Connections**.
