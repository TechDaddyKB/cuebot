# Hype cup

The **Hype cup** is a glass that fills up with coloured balls. Every follow, sub, cheer, tip and raid drops balls into
it, each kind in its own colour. Viewers can watch the cup fill up during the stream, until it says "The cup is full!".

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Hype cup**. In
    the [designer](../overlay-designer.md): **+ Add** › **Hype cup**. To change it, click **Edit…** on its row.

![The hype cup in the widget editor](../../../assets/screens/widget-hypecup.png)

## Where the balls come from

The same events as your [alerts](../alerts.md), from every platform and tip service: follows, subs and gift subs,
bits, Kicks, tips, Super Chats, Rumble rants, charity donations, merch and raids.

The cup remembers what is in it, under the **Cup name**. Reloading OBS or restarting your computer keeps the balls. It
only empties when you click **Empty the cup**.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Hype cup**. It goes in the bottom right, 320 × 500 pixels on
   a 1920 × 1080 canvas: a tall glass. Change the size and the cup changes shape with it.
2. Click **Edit…** on the widget's row. The widget editor opens in your browser.
3. Open the **Cup** group and set **Balls when full**.
4. Open the **What fills it** group and choose how many balls each kind of support drops.
5. Click **Save**.

![Every settings group of the hype cup](../../../assets/screens/widget-hypecup-settings.png)

## Every setting

### Cup

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The words above the cup. | `Hype cup` |
| **Cup name (cups with the same name share their contents)** | The name the balls are saved under. Two hype cups with the same name (on two overlays) hold the same balls. A new name is a new, empty cup. | `hype-cup` |
| **Balls when full** | How many balls fill the cup, 10 to 400. When it is full, no more balls go in, and the title shows the **When full** text. | 150 |
| **When full** | The title once the cup is full. It gently pulses. | `The cup is full!` |
| **Ball size** | In pixels, 12 to 120. Bigger balls fill the glass sooner, so match it to **Balls when full** and the widget size. | 36 |

### What fills it

| Setting | What it does | Default |
| --- | --- | --- |
| **Balls per follow** | 0 to 50. | 1 |
| **Balls per sub (each gift counts)** | 0 to 50. A gift of 5 subs drops 5 × 3 balls. | 3 |
| **Balls per 100 bits or Kicks** | 0 to 50. 500 bits drop 5 balls. | 1 |
| **Balls per 1.00 tipped or Super Chat** | 0 to 50. A $10 tip drops 10 balls. Charity donations, merch and Rumble rants count the same way. | 1 |
| **Balls per raid** | 0 to 50, whatever the raid size. | 5 |
| **Balls from one event at most** | 1 to 200. So one huge tip does not fill the whole cup. | 30 |

0 means that kind of event drops no balls. Balls are rounded to whole balls: with the defaults, a $0.40 tip or 40 bits
drop none.

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Follow colour** | The colour of follow balls. | pink (`#ff4fa3`) |
| **Sub colour** | The colour of sub balls. | purple (`#9146ff`) |
| **Bits and Kicks colour** | The colour of bits and Kicks balls. | green (`#53fc18`) |
| **Tip and Super Chat colour** | The colour of tip balls (also charity, merch and rants). | yellow (`#ffcc33`) |
| **Raid colour** | The colour of raid balls. | blue (`#3d8bfd`) |
| **Cup colour** | The colour of the glass outline. | see-through white (`rgba(255, 255, 255, 0.85)`) |
| **Font** | The title's font, a [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 0 to 80 pixels. 0 hides the title. | 28 |
| **Title colour** | The title's colour. | white (`#ffffff`) |

### Controls

| Button | What it does |
| --- | --- |
| **Add test balls** | Drops 4 balls of each kind. |
| **Empty the cup** | Takes every ball out. |

!!! note "Which buttons change the real cup"
    The cup is saved under its **Cup name**. The preview starts from that saved cup, but **Add test balls** and the
    **Emulate** buttons only fill the preview: your overlay in OBS keeps its real cup. **Empty the cup** is different:
    it empties the real cup too, and your overlay in OBS shows that the next time it loads (for example when you click
    **Save**).

## What it reacts to

| Event | Balls |
| --- | --- |
| Follow | **Balls per follow** |
| Sub, resub, gifted sub | **Balls per sub** |
| Gift bomb (many gifts at once) | **Balls per sub** × the number of gifts, once (the single gifts that belong to it add nothing more) |
| Cheer (bits), Kicks | **Balls per 100 bits or Kicks** × the amount ÷ 100 |
| Tip, Super Chat, charity donation, merch, Rumble rant | **Balls per 1.00 tipped** × the amount |
| Raid | **Balls per raid** |
| YouTube Jewels, channel points | None |

Each event drops at most **Balls from one event at most**, and never more than still fit in the cup.

## Limits

- **Older cups count gift bombs twice.** A hype cup added before Cuebot learned to count a gift bomb once keeps its
  old code, and drops balls for the bomb **and** for each gift in it. Add the widget again to get the fix (use the same
  **Cup name** to keep the balls).
- **The cup only fills while the overlay is open.** The counting happens in the overlay page itself. Events that
  happen while OBS is closed (or the scene's browser source is not loaded) drop no balls.
- **Money is not converted.** A $5 tip and a €5 tip both drop 5 balls.
- If overlay alerts are paused, the balls wait and drop when you resume.

## Try it

Click **Add test balls**, or pick a platform next to **Emulate** and click **Follow**, **Sub**, **Cheer** or **Raid**.
Then click **Empty the cup** only if you want the real cup to empty too (see the note above).

## Ideas

- **A cup per stream:** click **Empty the cup** in the editor before you go live, then **Save**.
- **A subs-only cup:** set every **What fills it** number to 0 except **Balls per sub**, and **Balls when full** to the
  number of subs you want × 3.
- **A bigger celebration:** put the [Emote rain](emote-rain.md) on the same overlay, so every ball comes with a shower
  of emotes.

## Something wrong?

- **Balls stopped coming.** The cup is full. Click **Empty the cup**.
- **The cup is full in OBS.** Real events filled it. Click **Empty the cup** in the widget editor, then **Save**.
- **Two cups fill together.** They have the same **Cup name**. Give each its own.
- **Balls arrive late.** Overlay alerts may be paused; the cup waits with them.
- **Support during the stream is missing from the cup.** The overlay was not open in OBS at that moment. Keep the
  scene's browser source loaded (do not tick **Shutdown source when not visible** in OBS for it).
- **A gift bomb dropped twice the balls.** Your cup was added before the fix (see [Limits](#limits)). Add it again.
