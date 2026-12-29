# Subathon timers

A **subathon timer** counts down. Subs, bits, tips, Kicks and other events add time to it. When it reaches
`0:00:00`, the subathon is over. People also call this a donothon or a marathon timer.

It works on every platform you connected, and it remembers where it is between streams. You can have as many timers as
you like, each with its own name. The same page also has [goals](goals.md): a ladder of steps that events add points to.

!!! tip "Where to find it"
    **On stream** (left rail) › **Subathon & Goals** › tab **Timers**. Or press ++ctrl+k++ and type "subathon".

![Subathon & Goals with Settings and What events add (seconds) open under the timer](../../assets/shots/services/on-stream-subathon-goals.png)

## Make a timer

1. Click **On stream** in the left rail, then **Subathon & Goals**. The tab **Timers** is open.
2. Click **Add a timer**. A timer called **Subathon** appears, set to 4 hours. Click its name to rename it.
3. Open **Settings**. Set the **Starting length (minutes)**, like `240` for 4 hours.
4. Open **What events add (seconds)** and check what each event is worth (see [below](#what-events-are-worth)). A new
   timer already has sensible numbers.
5. Click **Start**.

Under the clock you see the state (like **Not started**, **Running** or **Paused**) and how long it ran and how much
events added. The buttons there work at any time:

- **Start** (also carries on after a pause) and **Pause**.
- **Reset**: stops the timer and puts back its starting length. It turns into "Click again to reset": click it a second
  time to be sure.
- A minutes box (5 at first) with **Add**, **Take away** and **Set time left**. These changes are yours, so the
  multiplier does not touch them.
- **Delete** (top right) removes the timer, also with a second click.

## Every setting

**Settings**

| Setting | What it does | Default |
| --- | --- | --- |
| **Starting length (minutes)** | How long a new or reset timer starts with. | 240 (4 hours) |
| **Longest in total (hours, 0 = no limit)** | The time already run plus the time left can never pass this. Extra time is not added. | 0 (no limit) |
| **Multiplier** | Everything events add is multiplied by it (see [below](#too-much-or-too-little-the-multiplier)). | 1 |
| **Start or carry on when I go live** | Starts the timer, or carries on after a pause, when a platform goes live. | Off |
| **Pause when my stream ends** | Pauses it when your last live platform goes offline. | Off |
| **Events add time while it is paused** | Lets events count while the timer is paused. A timer that has not started, or has ended, never takes event time. | Off |

**What events add (seconds)**: see [What events are worth](#what-events-are-worth) for the defaults.

## What events are worth

Every timer and every goal has its own list under **What events add**. A timer's list is in seconds. A goal's list is
in points. 0 means the event does not count.

| Box | What the number is for | New timer (seconds) | New goal (points) |
| --- | --- | --- | --- |
| **Twitch sub, tier 1** / **tier 2** / **tier 3** | Each sub or resub | 300 / 600 / 1500 (5, 10, 25 minutes) | 1 / 2 / 5 |
| **Kick sub** | Each Kick sub | 300 | 1 |
| **YouTube membership** | Each membership | 300 | 1 |
| **Other subscriptions** | Each sub that comes without a price, like Rumble's. Ko-fi, Patreon and Fourthwall memberships come with a price, so they count as money | 300 | 1 |
| **Each 100 bits** | 500 bits count 5 times | 60 | 0 |
| **Each 100 Kicks** | Kick's Kicks, the same way | 60 | 0 |
| **Each 100 Jewels** | YouTube Jewels, the same way | 60 | 0 |
| **Each 1 of money** | Tips, Super Chats, Super Stickers, rants, donations and shop orders. A service can have its own number (see [below](#money-by-service)) | 60 | 0 |
| **Follow** | Each new follower | 0 | 0 |
| **Raid**, **Raid, per viewer** | A raid of 25 viewers counts *Raid* + 25 × *Raid, per viewer* | 0, 0 | 0, 0 |
| **Gift subs count like subs (one for each sub gifted)** | Ticked: gift subs count like subs. Untick to leave them out | On | On |
| **Channel point rewards (one per line, like Add a minute = 60)** | One reward per line, any platform | Empty | Empty |

Money is counted in your currency from the [Top spenders](../chat/top-spenders.md) settings. A €5 Super Chat counts
as its value in your currency, with the exchange rate of that stream. Charity donations only count when **Count
charity donations** is ticked there. Test events from a platform or donation site (their test buttons) never count.
Sample events you send from Cuebot itself (the AI assistant's **emulate event** with "everything") do count, so you can
try your timers and goals before the stream; they are shown as tests in the activity feed.

You can change any number at any time, even in the middle of a subathon. The new numbers count from then on. Time and
points already added stay as they are.

### Money by service

Not every dollar is the same to you:

- **Throne** doesn't pay you. A viewer buys you something from your wishlist.
- **Fourthwall** and **Shopify** sell your merch, and you only keep part of each sale.
- A **Ko-fi** or **Streamlabs** donation is money in your pocket.

So under **Money by service** every service has its own box: YouTube, Rumble, Twitch, Ko-fi, Patreon, Fourthwall,
Shopify, Throne, Buy Me a Coffee, Streamlabs, StreamElements, TipeeeStream, TreatStream, Pally.gg, DonorDrive and Manual.

- **Empty box:** money from that service uses **Each 1 of money**.
- **A number:** money from that service uses that number instead.
- **0:** money from that service doesn't count at all.

For example: **Each 1 of money** is `60` (a minute per dollar), **Throne** is `30` and **Fourthwall** is `20`. A $10
donation adds 10 minutes, a $10 Throne gift adds 5 minutes, and a $10 hoodie sale adds a bit over 3 minutes.

![Money by service, with its own number for Throne and Fourthwall](../../assets/screens/subathon-money.png)

**Manual** is money you add yourself on the [Top spenders](../chat/top-spenders.md) page, like cash at a meetup.

[StreamLoots](streamloots.md) chests and [Crowd Control](crowd-control.md) coins are not money, so they never count.
To make them add time, use the **Add time to a subathon timer** step in an action for their trigger.

### Too much or too little: the multiplier

Each timer and goal has a **Multiplier**. Everything events add is multiplied by it:

- `2` is a double-time happy hour.
- `0.5` halves what events add, when the timer is filling up too fast.
- `1` is normal.

The multiplier only changes what **events** add. Time you add with the buttons does not change. The **Add time to a
subathon timer** step only uses it when **Use the timer's multiplier** is ticked (it is off at first).

The **Set a subathon timer's multiplier** sub-action changes it from an action. For example, a Stream Deck button
can start a happy hour, and a second action can end it an hour later with a **Delay**.

## History: see and fix what added time

The **History** tab lists every change to your timers and goals, newest first. For each one you see:

- who it was
- where it came from (Twitch, Throne, Ko-fi... or **By hand** for a change you made)
- what it was, like `Wishlist gift, $10.00`
- how much time or how many points it added

![The History tab, with its filters and a list of subs added to a goal](../../assets/shots/services/on-stream-subathon-goals-history.png)

### Look at a day, a week, a month or a year

Pick a timer or goal (**Every timer and goal** at first), then a period: **All time** (the default), **Today**, **This
week**, **This month**, **This year** or **Dates below**. With **Dates below**, type your own dates in **From** and
**To**, like `2026-11-01` and `2026-11-30`. You can also type a **Name** or pick a source (**Every source** at first).

Two ticks change what is listed:

- **Test changes only**: shows only test and sample events. Off at first.
- **Show removed**: also shows changes you took back, faded. On at first.

The line above the list adds it all up. It shows how many changes there were, how much time they added, and how much
money came in, with a total for each source. **Export CSV…** saves what the list shows as a spreadsheet for your
records.

### Fix a mistake

Click a change, then:

- **Take it back:** its time comes off the timer and it stops counting in the totals. Use this for a chargeback, a
  refund or a test that slipped in. It stays in the list, faded, so you can still see it.
- **Put it back:** undoes **Take it back**.
- **Added:** type the right number of seconds (or points for a goal) and click **Save**. The timer moves by the
  difference.
- **Money:** type the right amount and click **Save**. The time follows at the same rate. A $50 entry that was really
  $5 then adds a tenth of the time.
- **Note:** write why, like `Refunded`. The note shows in the list and in the CSV.

**Take back all test changes** removes every test and sample event at once. **Take back the changes shown**
removes everything the list shows, like everything from one person on one day. Both ask you to click twice ("Click
again to ...").

Two things to know:

- **Time that has already counted down can't come back.** If a $10 donation added 10 minutes and only 4 are left,
  taking it back takes off those 4. The note says so.
- **A reset starts a new run.** After **Reset**, changes from before it stay in the list for your records, but fixing
  them doesn't move the clock any more. The list marks them **Before the last reset**.

### Add something Cuebot didn't see

Open **Add a change by hand** at the bottom of the History tab. Pick the timer or goal, type the seconds or points
(a negative number takes away), and add a name and a note, like `Cash at the meetup`. It's listed like any other
change.

The AI assistant can do all of this too: ask it "how much did Throne add to the donothon this week?" or "take back
the test donations".

## Closing Cuebot

If Cuebot closes while a timer runs, the timer is frozen. When Cuebot opens again it is paused, with the time it had
when Cuebot closed. After a crash it has the time from its last save, at most 10 seconds earlier, so a crash never
takes time away. If **Start or carry on when I go live** is ticked, it carries on when you go live.

## When time is up

The timer stops at `0:00:00` and the **Timer ended** trigger runs. Use it to end the stream, for example with the OBS
**Streaming** sub-action set to stop, or to thank everyone. Adding time by hand to an ended timer brings it back, paused.
**Start** on an ended timer starts over from the starting length.

The [phone app](../mods/phone-app.md) shows an ended timer as **Ended**, and its **Start** button starts it over too.

## Show it on stream

Add the **Subathon timer** widget to an overlay (see [Subathon timer widget](../overlays/widgets/subathon-timer.md)). In its settings, type the
timer's name, or leave it empty for the first one.

The **Subathon timer** shows the time left, and a `+5:00` that floats up when time is added. It says **Paused** when
paused.

<!-- PHONE-SHOT: dashboard subathon card in the Ended state on phone -->

## Triggers and variables

Triggers (under **Subathon timer**), each with a **Timer** box (empty = every timer):

| Trigger | When it runs | Extra variables |
| --- | --- | --- |
| **Timer started** | A timer starts. | |
| **Timer paused** / **Timer resumed** | A timer is paused, or carries on. | |
| **Timer ended** | A timer reaches `0:00:00`. | |
| **Time added** | Time is added or taken away. | `%seconds%`, `%formattedSeconds%` (like `+0:05:00`), `%user%`, `%platform%`, `%reason%` |

Every timer trigger also gives `%timer%`, `%timerId%`, `%state%`, `%remaining%` (seconds), `%formattedRemaining%`,
`%elapsed%`, `%formattedElapsed%` and `%multiplier%`.

Sub-actions (under **Subathon timer**), each with a **Timer** box (the timer's name; empty = the first one):

| Sub-action | What it does |
| --- | --- |
| **Get a subathon timer** | Gives `%subathonTimer%` (its name), `%subathonState%`, `%subathonRemaining%` (seconds), `%subathonFormatted%`, `%subathonElapsed%`, `%subathonFormattedElapsed%`, `%subathonAdded%` and `%subathonMultiplier%`. |
| **Start, pause or reset a subathon timer** | **Do**: **Start** (default), Pause, Resume, Pause or resume, or Reset. |
| **Add time to a subathon timer** | **Seconds** (default 60; a negative number takes time away) and **Use the timer's multiplier** (off). Gives `%secondsAdded%`. |
| **Set a subathon timer's time left** | **Seconds left** (default 3600). |
| **Set a subathon timer's multiplier** | **Multiplier** (default 2: double time). |

| You want | Use |
| --- | --- |
| `!timer` in chat | **Get a subathon timer**, then **Send chat message** with `%subathonFormatted% left!` |
| An alert when time is added | The **Time added** trigger. `%formattedSeconds%` is like `+0:05:00` |
| Time from your own event | The **Add time to a subathon timer** sub-action, in any action |
| A mod-only pause | A command that runs **Start, pause or reset a subathon timer** with **Pause or resume** |

Full details: [Subathon timer triggers](../../reference/triggers/subathon-timer.md) and
[sub-actions](../../reference/sub-actions/subathon-timer.md). Scripts can do the same with `subathon.*` (see
[Script functions](../../reference/script-functions/subathon.md)).

## Something wrong?

| What happens | Why, and what to do |
| --- | --- |
| Events add no time | The timer has not started or has ended, or it is paused and **Events add time while it is paused** is off. Or the event's box is 0. |
| A donation adds no time | Check **Money by service**: a 0 there means that service does not count. Test buttons on the donation site never count. |
| Chests or Crowd Control coins add no time | They are not money. Add an action with **Add time to a subathon timer**. |
| Too much time | Lower the **Multiplier**, or set **Longest in total**. Take back mistakes on the **History** tab. |
| The timer did not start when I went live | Tick **Start or carry on when I go live** in **Settings**. |
| Fixing an old change does not move the clock | It is from before the last **Reset** ("Before the last reset"). |
