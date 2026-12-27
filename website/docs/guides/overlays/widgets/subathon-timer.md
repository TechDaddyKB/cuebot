# Subathon timer

The **Subathon timer** shows a big clock that counts down. Every sub, bit, tip or other event adds time, and the added
time floats up over the clock when it does (`+5:00` for five minutes). When the clock reaches zero, the subathon is
over.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Subathon
    timer**. In the [designer](../overlay-designer.md): **+ Add** › **Subathon timer**. The timer itself is on
    **On stream** (left rail) › **Subathon & Goals**, tab **Timers**. Or press ++ctrl+k++ and type "subathon".

![The subathon timer in the widget editor](../../../assets/screens/widget-subathon.png)

## Where the time comes from

The widget shows a timer you made on **On stream > Subathon & Goals**, tab **Timers**. That is where you set how much time
each event adds, and where you start, pause and reset it. See [Subathon timers](../../services/subathon-timers.md).

![Subathon & Goals with Settings and What events add (seconds) open under the timer](../../../assets/shots/services/on-stream-subathon-goals.png)

The widget only shows the timer; it does not count anything itself. So you can show the same timer on several
overlays, and reloading OBS never loses time.

## Set it up

1. Go to **On stream > Subathon & Goals**, tab **Timers**, and click **Add a timer**.
2. Type a name in the timer's **Name** box, like `Subathon`.
3. Open its **Settings** and set **Starting length (minutes)**.
4. Open **What events add (seconds)** and set how many seconds each event adds.
5. Go to **On stream > Overlays & Widgets**. On your overlay's row, click **Add Cuebot widget** › **Subathon timer**.
   It goes at the top in the middle, 640 × 200 pixels on a 1920 × 1080 canvas. With **Time size** above 96, make it
   bigger.
6. Click **Edit…** on the widget's row and type the timer's name in **Timer name** (or leave it empty for the first
   timer). Click **Save**.
7. When you go live, click **Start** on the timer (or tick **Start or carry on when I go live** in its **Settings**).

## Every setting

Click **Edit…** on the widget's row.

![Every settings group of the subathon timer](../../../assets/screens/widget-subathon-settings.png)

### What it shows

| Setting | What it does | Default |
| --- | --- | --- |
| **Timer name (empty: the first timer)** | Which timer to show, by its name on **On stream > Subathon & Goals**. Capitals do not matter. Empty: the first timer in the list. | empty |
| **Title (empty: none)** | The words above the clock. | `Subathon` |
| **When paused** | The line under the clock while the timer is paused. | `Paused` |
| **Before it starts** | The line under the clock before you start it (and when no timer is found). | `Starting soon` |
| **When time is up** | What replaces the clock when it reaches zero. Empty: the clock shows `0:00:00`. | `Time's up!` |
| **Show added time (+5:00)** | The added time floats up over the clock each time time is added, as short as it can be: `+45`, `+5:00`, `+1:00:00`. | on |
| **Show days when over 24 hours (1d 02:03:04)** | Over a day left, show `1d 02:03:04` instead of `26:03:04`. | off |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 10 to 120 pixels. | 32 |
| **Time size** | 16 to 300 pixels. | 96 |
| **Title colour** | Colour of the title and the line under the clock. | white (`#ffffff`) |
| **Time colour** | Colour of the clock. | yellow (`#ffcc33`) |
| **Added time colour** | Colour of the floating added time. | green (`#5cff8a`) |
| **Align** | **Left**, **Centre** or **Right**. | Centre |
| **Text shadow** | A soft shadow for busy backgrounds. | on |

## What it reacts to

The widget follows the timer's data from **On stream > Subathon & Goals**. It does not react to alerts itself, so the
**Emulate** buttons in the editor do not add time.

- While the timer runs, the page counts down by itself from the end time, so it stays smooth and survives a reload.
- The clock always shows hours, without a leading zero: `0:09:59`, `4:30:00`, `26:03:04`. Unlike the
  [Countdown](countdown.md), it never hides the hours.
- The added time pops up for any time added: by an event, by the **Add** button, or by the **Add time to a subathon
  timer** sub-action. It does not pop up for **Take away** or **Set time left**.
- **Paused**: the clock stops and the **When paused** line shows. **Not started**: the **Before it starts** line shows.

## Control it from actions

| Sub-action | What it does |
| --- | --- |
| **Start, pause or reset a subathon timer** | Start the subathon from a Stream Deck button or a `!start` command. |
| **Add time to a subathon timer** | Add time for anything, like a channel point reward. |
| **Set a subathon timer's time left** | Put the clock at an exact time. |
| **Set a subathon timer's multiplier** | Double time for an hour, for example. |
| **Get a subathon timer** | Read the time left, for a `!timer` chat command. |

Details are in the [subathon timer sub-actions](../../../reference/sub-actions/subathon-timer.md). The timer also has
triggers (**Time added**, **Timer started**, **Timer paused**, **Timer resumed**, **Timer ended**): see the
[subathon timer triggers](../../../reference/triggers/subathon-timer.md).

## Limits

- One widget shows one timer. For two timers, add the widget twice.
- A subathon timer widget added before Cuebot's update with the short pop-up keeps its old code and shows the long
  format (`+0:05:00`). To get `+5:00`, add the widget again and copy your settings over.
- The editor preview gets the timer once, when the preview loads. It does not show pop-ups.

## Try it

The preview shows your real timer as it was when the preview loaded. To check the look with a different time, change
the timer on **On stream > Subathon & Goals** (**Add**, **Set time left**, **Start**, **Pause**), then click **Reset** in the
editor to reload the preview.

To see the added time pop up, open the overlay itself: on its row, click **Copy link** and paste the link in your
browser. Then click **Add** on **On stream > Subathon & Goals**.

## Ideas

- **Two timers:** make timers called `Main` and `Sleep` and add the widget twice, with **Timer name** `Main` and
  `Sleep`.
- **A clean ending:** set **When time is up** to `GG! Thank you all`.
- **A chat countdown:** a `!timer` command with **Get a subathon timer**, then **Send chat message** with
  `%subathonFormatted% left!`.

## Something wrong?

- **It shows a dash (—) and "Starting soon".** No timer has that name, or you have no timer yet. Check **Timer name**
  against **On stream > Subathon & Goals**, or leave it empty.
- **It says "Starting soon" and does not move.** The timer is not started. Click **Start** on **Chat > Subathon &
  Goals**, or use the **Start, pause or reset a subathon timer** sub-action.
- **Events do not add time.** That is set on the timer, not the widget: check **What events add (seconds)** and, if
  the timer is paused, **Events add time while it is paused**. See [Subathon timers](../../services/subathon-timers.md).
- **The pop-up says `+0:05:00`, not `+5:00`.** The widget was added before the update that shortened it, and it
  keeps its old code. Add the widget again (and copy your settings over).
