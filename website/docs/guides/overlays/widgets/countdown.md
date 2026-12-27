# Countdown

The **Countdown** is a clock that counts down to zero: "Starting soon 04:59". It can count down a number of minutes,
or to a time of day, like 20:00. Put it on your "Starting soon" or "Be right back" scene.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Countdown**. In
    the [designer](../overlay-designer.md): **+ Add** › **Countdown**. To change it, click **Edit…** on its row.

![The countdown in the widget editor](../../../assets/screens/widget-countdown.png)

## Where the time comes from

From the widget's own settings. Nothing else to connect. The countdown remembers when it will end, so reloading OBS or
switching scenes does not start it over.

It is not the same as a [Subathon timer](subathon-timer.md), which events add time to.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Countdown**. It goes in the middle of the canvas,
   640 × 260 pixels on a 1920 × 1080 canvas.
2. Click **Edit…** on the countdown's row. The widget editor opens in your browser.
3. Open the **Timer** group. Type a **Title**, pick **Count down**, and fill in **Minutes** or **Time**.
4. Click **Save**.

## Every setting

![Every settings group of the countdown](../../../assets/screens/widget-countdown-settings.png)

### Timer

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The words above the clock. | `Starting soon` |
| **Count down** | **A number of minutes** or **To a time**. | A number of minutes |
| **Minutes** | For **A number of minutes**: how long, in steps of half a minute, like `10` or `2.5` (two and a half minutes). 0 or more. | 10 |
| **Time (20:00, or 2026-11-01 20:00)** | For **To a time**: a time of day in 24-hour time, like `20:00`, or a date and time. | `20:00` |
| **Timer name (countdowns with the same name share one timer)** | A name for the countdown. Two countdown widgets with the same name show the same clock, even on different overlays. Give each countdown its own name to keep them apart. | `countdown` |
| **When it reaches zero** | What replaces the clock at zero. Empty: it stays at `00:00`. | `Starting now!` |
| **A finished timer starts again when loaded this many hours later** | For **A number of minutes**: once the countdown has finished, it starts again from the top when the overlay loads this many hours later, 0 to 168. So next stream it is fresh, but a reload just after it finished does not restart it. | 1 |

How the clock knows where it is:

- **A number of minutes** starts when the overlay first loads, and Cuebot saves the end time under the **Timer name**.
  When the overlay loads again (OBS restarts, you switch scenes), it carries on from where it was. Changing **Minutes**
  starts it again.
- **To a time** always counts to that time on your computer's clock. `20:00` means today at 20:00. Once 20:00 has
  passed by more than 12 hours, it means tomorrow.

The clock shows minutes and seconds (`09:59`), and hours too when there is more than an hour left (`1:09:59`).

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 0 to 120 pixels. 0 hides the title. | 32 |
| **Time size** | 16 to 300 pixels. | 96 |
| **Title colour** | Colour of the title. | white (`#ffffff`) |
| **Time colour** | Colour of the clock. | white (`#ffffff`) |
| **Align** | **Left**, **Centre** or **Right**. | Centre |

### Controls

**Start the countdown again** starts a minutes countdown from the top in the preview. It also saves the new end time,
so your overlay in OBS shows it the next time it loads (for example when you click **Save**).

## What it reacts to

Nothing: the countdown only counts. Alerts, chat and the **Emulate** buttons do not change it. Only the **Start the
countdown again** button in the editor, a change of **Minutes**, or the restart rule above start it over.

!!! warning "OBS may start the clock before you show the scene"
    A minutes countdown starts when OBS first **loads** the browser source, not when you switch to its scene. OBS
    loads browser sources when it starts, even on hidden scenes. So a 5-minute "Starting soon" may already be at zero
    when you switch to it. Fix it in OBS: right-click the browser source, choose **Properties**, and tick
    **Shutdown source when not visible** or **Refresh browser when scene becomes active** (both are off at first).
    See OBS's [Browser Source](https://obsproject.com/kb/browser-source) guide.

## Limits

- **To a time** uses the clock of the computer that shows the overlay (the one running OBS).
- `20:00` means today; once 20:00 is more than 12 hours ago, it means tomorrow. For anything further away, type a
  date and time.
- The clock never shows days: 30 hours left shows as `30:00:00`.

## Try it

Set **Minutes** to `0.5`, watch the preview count down 30 seconds and show your **When it reaches zero** text. Then put
your real number back and click **Save**.

## Ideas

**Starting soon, 5 minutes:** **Title** `Starting soon`, **Count down** A number of minutes, **Minutes** `5`,
**When it reaches zero** `Here we go!`.

**A countdown to a time of day:** stream starts at 8 pm every day? **Count down** To a time, **Time** `20:00`,
**Title** `Live at 8 pm`. You can open the overlay whenever you like; it always counts to 20:00.

**A countdown to an event:** **Time** `2026-12-31 23:59` for a New Year's Eve stream. Use a date and time when it is
more than a day away.

**A "Be right back" timer:** a second countdown with **Timer name** `brb` and **Minutes** `5`, on your BRB scene. In
OBS, tick **Refresh browser when scene becomes active** on that browser source, and set **A finished timer starts again
when loaded this many hours later** to `0`. Now every time you switch to the BRB scene after the last break ended, it
starts 5 fresh minutes.

## Something wrong?

- **It shows `--:--`.** **To a time** could not read the time. Write `20:00`, or a full date like `2026-11-01 20:00`.
- **It does not start over.** A minutes countdown carries on after a reload on purpose. Click **Start the countdown
  again** in the editor and **Save**, change **Minutes**, or set the hours setting to `0`.
- **Two countdowns show the same time.** They have the same **Timer name**. Give each its own.
- **The time of day is off.** **To a time** uses the clock of the computer running OBS.
- **It is already at zero when I switch to the scene.** OBS loaded it earlier. See the warning under
  [What it reacts to](#what-it-reacts-to).
