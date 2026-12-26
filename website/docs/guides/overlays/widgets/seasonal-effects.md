# Seasonal effects

**Seasonal effects** put weather and decorations over your stream: falling snow, autumn leaves, rising hearts,
confetti, cherry blossoms, bubbles or twinkling stars. With every alert, a burst of extra pieces joins in.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Seasonal
    effects**. In the [designer](../overlay-designer.md): **+ Add** › **Seasonal effects**. To change it, click
    **Edit…** on its row.

![The seasonal effects in the widget editor](../../../assets/screens/widget-seasonal.png)

## Where it comes from

The effect runs on its own: nothing to connect. Only the bursts react to your stream: every alert (the same events as
your [alerts](../alerts.md)) adds a burst.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Seasonal effects**. It covers the whole canvas. Make it
   smaller to keep the effect in one part of the screen, like only over your game.
2. Click **Edit…** on the widget's row. The widget editor opens in your browser.
3. Open the **Effect** group and pick an **Effect**.
4. Change **How many**, **Speed** and **Wind** until it looks right in the preview.
5. Click **Save**.

![Every settings group of the seasonal effects](../../../assets/screens/widget-seasonal-settings.png)

## Every setting

All settings are in the **Effect** group.

| Setting | What it does | Default |
| --- | --- | --- |
| **Effect** | **Snow**, **Autumn leaves**, **Hearts** (float up), **Confetti**, **Cherry blossoms**, **Bubbles** (float up) or **Twinkling stars** (stay in place and twinkle; **Wind** does not move them). | Snow |
| **How many** | How many pieces are on screen at once, 5 to 400. | 80 |
| **Speed** | How fast they move, 0.2 to 4. 1 is normal, 0.5 is half speed, 2 is double. | 1 |
| **Size** | How big they are, 0.3 to 4. 1 is normal. | 1 |
| **Wind** | Blows them sideways, −3 to 3. Positive to the right, negative to the left, 0 straight down. Pieces that blow off one side come back on the other. | 0.3 |
| **Opacity** | How solid the whole effect is, from 0.1 (almost see-through) to 1 (solid). Bubbles are drawn at half of this. | 0.9 |
| **Colours (hearts, confetti, bubbles; comma separated)** | The colours to pick from, like `#ff4fa3, #ffcc33`. Only hearts, confetti and bubbles use them; snow is always white, and leaves, blossoms and stars have their own colours. | `#ff4fa3, #ffcc33, #3d8bfd, #2bd576, #ffffff` |
| **A burst for every alert** | Every alert adds extra pieces for a moment. | on |
| **Extra in a burst** | How many extra pieces one alert adds, 0 to 400. They leave again as they fall (or float) off the screen; a burst's stars go away after about 6 seconds. | 60 |

## What it reacts to

Every alert sets off a burst: follows, subs (and each gifted sub), tips, cheers, raids, Super Chats, Kicks, YouTube
Jewels, channel points, charity donations and merch. Chat messages do nothing. If overlay alerts are paused, the
bursts wait and come when you resume.

## Limits

- **Older seasonal widgets.** A seasonal effects widget added before a Cuebot update keeps its old code: there,
  **Wind** moves twinkling stars, and with **Wind** `0` each alert's burst stars stay for good. Add the widget again
  to get the fix (copy your settings over first).
- Many pieces (a high **How many** plus big bursts) can make OBS slow on older computers.

## Try it

Change **Effect** and watch the preview. To see a burst, pick a platform next to **Emulate** and click **Follow** or
**Sub**.

## Ideas

| Season | Set |
| --- | --- |
| Winter | **Snow**, **How many** `150`, **Wind** `0.5` |
| Autumn | **Autumn leaves**, **How many** `40`, **Speed** `0.8` |
| Valentine's Day | **Hearts**, **Colours** `#ff4fa3, #ff0033, #ffffff` |
| Spring | **Cherry blossoms**, **How many** `60`, **Wind** `1` |
| A celebration | **Confetti**, **Extra in a burst** `150` |
| A calm night stream | **Twinkling stars**, **How many** `120`, **Opacity** `0.6`, **A burst for every alert** off |

Put the widget on the overlay of one scene only (like "Just chatting") if you do not want it over your game.

## Something wrong?

- **The stream looks busy or OBS is slow.** Lower **How many** and **Extra in a burst**.
- **My colours do nothing.** Only hearts, confetti and bubbles use **Colours**.
- **The stars move, or more and more stars stay after each alert.** Your widget was added before the fix (see
  [Limits](#limits)). Add it again. Until then, reloading the overlay (for example clicking **Save**) clears the extra
  stars.
