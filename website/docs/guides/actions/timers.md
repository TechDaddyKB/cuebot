# Timers

A **timer** starts actions on a clock, like "post my Discord link every 15 minutes". Use it for anything that should
happen by itself while you stream. For a fixed time of day, like "every Friday at 20:00", you can use a timer with a
cron schedule, or the [Cron schedule trigger](#the-cron-schedule-trigger), which needs no timer at all.

!!! tip "Where to find it"
    **Chat** (left rail) › **Timers**. Or press ++ctrl+k++ and type "timers".

![Chat > Timers with Social links, Hydration reminder and Discord plug](../../assets/shots/actions/chat-timers.png)

## Post a reminder in chat

The quick way to a message every so many minutes:

1. Go to **Chat** › **Timers**.
2. Under **Post a reminder in chat**, type the message, like `Enjoying the stream? A follow helps a lot!`
3. Pick the minutes, like `15`, and click **Make the reminder**.

Cuebot makes the timer and the action that posts the message. It posts only while you are live, and only when someone
has chatted since the last one, so it never talks to an empty room.

## Take turns with a timer group

Have several reminders? Put them in one group. Each time the wait is over, the next one gets its turn, so chat never
gets them all at once.

1. Open the **Timer groups** card and click **+ Timer group**. Give it a name, like `Reminders`.
2. Set **Every … seconds**, like `600` for 10 minutes. The first turn comes after one full wait.
3. Click **+ Message** and type a text to post, or click **+ Action** and pick an action you already made. Use the
   arrows to change the order.

If you like, set the extras:

- **Shuffle**: takes the items in random order. Each one gets a turn before any comes back.
- **Min chat lines**: also waits until viewers wrote this many messages since the last turn. If the wait is over and
  chat is quiet, the turn comes as soon as the lines are there. Commands count. Cuebot's own messages do not.
- **Only while live**: skips turns while you are offline.
- **Platforms**: where the group posts. Tick none to use every connected platform. With **Only while live** on, you
  must be live on one of the ticked platforms.
- The platform list **next to an item**: where only that item posts. Tick none to use the group's platforms.

Good to know:

- Messages are posted exactly as you typed them. For variables like `%user%`, make an action and add that.
- For an action, the platforms work on its **Send chat message (any platform)** steps. A step set to a platform that is
  not ticked posts nothing. Steps made for one platform, like the Twitch ones, always post there.
- Items that are off, empty or deleted are skipped. An action that fails uses up its turn.
- A group never runs two items at once. The next wait starts when the item is done.
- After a restart, the group goes on where it was, after one full wait.

The switch next to the name pauses one group. **All groups** pauses every group.

Actions can control a group too. **Set timer group state** turns it on or off, and this is saved. **Run next timer group
item** gives the next item its turn without the wait; the chat and live rules still count. Then `%timerGroupStarted%`
says if a turn started. An action in a group gets `%timerGroupName%`, `%timerGroupId%` and `%chatLines%`.

To share a group, tick it on the **Export** tab of **Import / Export**. Keep **Include what the
selected actions use** ticked to bring its actions along. An imported group starts switched off, unless you choose to switch it on.

## Make a timer

For everything else a timer can start:

1. Go to **Chat** › **Timers** and click **+ Timer**. A new timer called `Timer 1` (or the next number)
   appears, switched **On**.
2. Click its name box (it says **Timer name** when empty) and type a name, like `Social links`.
3. Pick how often it goes off. Choose **one** of these:
    - **Every** … **seconds**: a fixed wait, like `900` for 15 minutes.
    - **Random interval**: tick it, then fill in **Between** … **and** … **seconds**. Each round waits a different,
      random time in between.
    - **Cron**: a schedule, like `0 20 * * 5` (every Friday at 20:00). See [Cron schedules](#cron-schedules). When
      it is filled in, it is used instead of the seconds, and **Random interval** is greyed out.
4. If you like, add the extras:
    - **Min chat lines**: only go off when at least that many chat messages came in since last time, so it does not
      post into an empty chat.
    - **Only while live**: skip rounds while you are offline. Tick platforms to count only those; with none ticked,
      being live on any connected platform is enough.
5. Go to **Automation** › **Actions** and open the action that should run. Click **+ Add trigger**, type `timer`, pick
   **Core › Timer** and click **Add**.
6. In the trigger's **Timer** box, type (or pick) the timer's name, like `Social links`.

The status line under the timer tells you what happens next, like `Next in 12:30 (07:36:17) · 13 chat lines · every
900 s`. With **Min chat lines** set, it counts up, like `3/5 chat lines`.

## When does it go off?

- The **first** time is one full wait **after** you switch the timer on or start Cuebot, not at once.
- Changing how often it goes off (the seconds, **Random interval**, **Cron** or **Repeat**), or switching it off and
  on, starts the countdown again.
- **Min chat lines**: when fewer chat messages came in, the timer **skips that round** and tries again one whole wait
  later. It does not go off the moment the lines arrive. Every chat message Cuebot sees counts, on any platform,
  but someone other than Cuebot must have written too.
- **Only while live**: while you are offline, the timer skips the round the same way. A platform Cuebot has not heard
  from yet counts as offline.

### A timer that goes off once

Untick **Repeat (untick to run only once)** for a reminder like "stream ends in 10 minutes". The timer then goes off
once, one wait after you switch it on or start Cuebot, and then waits until you switch it on again. So it goes off
once **each time Cuebot starts**.

## Cron schedules

A cron schedule has five parts with spaces between them: **minute**, **hour**, **day of the month**, **month** and
**day of the week**. It uses your computer's own time. A `*` means "every".

| Schedule | Means |
| --- | --- |
| `*/15 * * * *` | every 15 minutes |
| `0 20 * * *` | every day at 20:00 |
| `0 20 * * 5` | every Friday at 20:00 |
| `30 18 * * MON-FRI` | at 18:30 on weekdays |
| `0 9,21 * * *` | at 9:00 and at 21:00 |
| `0 0 1 * *` | at midnight on the first day of every month |
| `@hourly` | once an hour (also `@daily`, `@weekly`, `@monthly`, `@yearly`) |

- Days of the week go from `0` (Sunday) to `6` (Saturday); `7` is Sunday too. Names work as well: `SUN`, `MON`, ...
  and for months `JAN`, `FEB`, ...
- `a-b` is a range, `a,b,c` a list, `*/n` and `a-b/n` mean "every n".
- If you fill in both a day of the month and a day of the week, a day that matches either one counts.

Under the **Cron** box Cuebot shows when it goes off next (`Next: …`), says `This schedule never fires.` when it
never can, or tells you what is wrong, like `A cron schedule needs 5 fields: minute hour day-of-month month
day-of-week`. Cron follows the standard [crontab format](https://man7.org/linux/man-pages/man5/crontab.5.html).

## The Cron schedule trigger

You don't need a timer for a fixed time of day. The **Cron schedule** trigger carries its own schedule:

1. Open your action on **Automation** › **Actions**.
2. Click **+ Add trigger**, type `cron`, pick **Core › Cron schedule** and click **Add**.
3. In **Cron expression**, type the schedule, like `0 20 * * 5`. It starts as `0 * * * *` (every full hour).

It runs at the start of each minute that matches, in your computer's time. It has no **Min chat lines** and does not
show on the Timers page. It gives the action `%expression%` (the schedule) and `%triggeredAt%` (the minute it ran).
Use **Only while live** on the trigger to skip it while you are offline.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Timer name** | The name you pick in an action's **Timer** trigger. | `Timer 1`, `Timer 2`, ... |
| **On** | On: the timer runs. Off: it is paused, not deleted. | On |
| **Repeat (untick to run only once)** | Ticked: goes off again and again. Unticked: once after it is switched on (or Cuebot starts). | Ticked |
| **Remove** | Deletes the timer. Actions that used it are no longer started by it. | — |
| **Random interval** | Wait a random time between **Between** and **and** each round. Not available with **Cron**. | Off |
| **Every … seconds** | The wait between rounds. At least 1. | `300` |
| **Between … and … seconds** | The shortest and longest random wait. At least 1. If the first is bigger, it says `The minimum is above the maximum.` | `60` and `300` |
| **Min chat lines** | Skip a round unless at least this many chat messages came in. `0` means it always goes off. | `0` |
| **Only while live** | Skip rounds while you are offline. Tick **Twitch**, **YouTube**, **Kick** or **Rumble** to count only those. | Off |
| **Cron** | A schedule, used instead of the seconds. | empty |

Keys on this page: ++delete++ removes the timer that has the focus, ++ctrl+o++ switches it on or off.

## Triggers and variables

The **Timer** trigger (**Core › Timer**) runs each time a timer goes off. Its **Timer** box takes the timer's name;
leave it **empty** to run for **every** timer. It gives the action:

| Variable | What it holds |
| --- | --- |
| `%timerName%` | The name of the timer that went off |
| `%timerId%` | The timer's id (rarely needed) |
| `%interval%`, `%timerInterval%` | How many seconds the timer waits between runs |
| `%timerCron%` | The timer's cron schedule, or empty |
| `%chatLines%` | How many chat messages came in since the timer last went off |

Two steps in the **Timers** group control timers while the stream runs:

- **Set timer state**: pick the **Timer**, a **State** (**Enable**, **Disable**, **Toggle** or **No change**) and, if you like, a new
  **Interval (seconds)**. The Timers page shows the change at once, but it is **not saved**: after a restart the timer
  is as you set it on the page.
- **Get timer state**: reads a timer into `%timerEnabled%`, `%timerInterval%`, `%timerRepeat%`, `%timerChatLines%`,
  `%timerNextFire%` and `%timerSecondsRemaining%` (`-1` when it is not scheduled).

All the details: [Core triggers](../../reference/triggers/core.md#timer), [Cron schedule](../../reference/triggers/core.md#cron-schedule)
and [Timers sub-actions](../../reference/sub-actions/timers.md).

## Something wrong?

| Problem | Fix |
| --- | --- |
| The timer never goes off | Check that it is **On**, and that an action has a **Timer** trigger with its exact name (or an empty **Timer** box). The status line should say `Next in …`. |
| It keeps saying `Not scheduled yet` | Right after you start Cuebot this shows for a moment. If it stays, the **Cron** schedule is wrong: read the red text under it and fix it, or empty the **Cron** box. |
| It skips rounds | **Min chat lines** is higher than the chat traffic, or **Only while live** is ticked while you are offline. |
| It went off only once | **Repeat** is unticked. |
| The cron timer goes off at the wrong hour | Cron uses your computer's own time. Check the clock and time zone of the computer Cuebot runs on. |
| `No timer named '...'` (from **Set timer state** or **Get timer state**) | The **Timer** box must hold the exact name from the Timers page. |
