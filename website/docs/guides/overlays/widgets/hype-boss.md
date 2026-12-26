# Hype boss

The **Hype boss** turns support into a game. A "boss" sits on screen with a health bar. Every follow, sub, cheer, tip
and raid hits the boss and takes health away. Whoever lands the final hit becomes the next boss, with more health, and
everyone else now attacks them.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Hype boss**. In
    the [designer](../overlay-designer.md): **+ Add** › **Hype boss**. To change it, click **Edit…** on its row.

![The hype boss in the widget editor](../../../assets/screens/widget-hypeboss.png)

## Where the hits come from

The same events as your [alerts](../alerts.md), from every platform and tip service: follows, subs and gift subs,
bits, Kicks, tips, Super Chats, Rumble rants, charity donations, merch and raids. For a gift sub, the person who gave
the gift attacks, not the one who got it.

When the boss supports the stream themselves, they heal instead (if **The boss's own support heals them** is ticked).

The fight is saved under the **Fight name**. Reloading OBS keeps the current boss and their health.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Hype boss**. It goes at the top in the middle, 640 × 140
   pixels on a 1920 × 1080 canvas.
2. Click **Edit…** on the widget's row. The widget editor opens in your browser.
3. Open the **Boss** group and put your own name in **First boss**.
4. Open the **Controls** group and click **Start over with the first boss**, so the saved fight uses your new boss.
5. Click **Save**.

![Every settings group of the hype boss](../../../assets/screens/widget-hypeboss-settings.png)

## Every setting

### Boss

| Setting | What it does | Default |
| --- | --- | --- |
| **First boss** | The name of the first boss. Put your own name in. | `The streamer` |
| **Fight name (bosses with the same name share one fight)** | The name the fight is saved under. Two hype boss widgets with the same name show the same fight. A new name starts a new fight. | `hype-boss` |
| **First boss health** | How much health the first boss has, 1 or more. | 1000 |
| **Extra health for each new boss** | Each new boss has this much more health than the last one had at most, so the fight gets harder. 0 or more. | 500 |
| **The boss's own support heals them** | When the boss follows, subs or tips, they get back as much health as the hit would have taken (never above their maximum). Untick it to ignore the boss's own support. | on |

!!! note "Changes to the boss settings wait for a new fight"
    **First boss**, **First boss health** and **Extra health for each new boss** do not change a fight that is
    already saved under the **Fight name**. **First boss** and **First boss health** only apply after **Start over with
    the first boss**; **Extra health** applies the next time a boss falls.

### Damage

| Setting | What it does | Default |
| --- | --- | --- |
| **Damage per follow** | 0 or more. | 10 |
| **Damage per sub (each gift counts)** | 0 or more. A gift of 5 subs does 5 × 100. | 100 |
| **Damage per bit or Kick** | 0 or more, in steps of 0.1. 500 bits do 500 damage. | 1 |
| **Damage per 1.00 tipped or Super Chat** | 0 or more. A $5 tip does 500 damage. Charity donations, merch and Rumble rants count the same way. | 100 |
| **Damage per raiding viewer** | 0 or more, in steps of 0.1. A raid of 50 viewers does 100 damage. | 2 |

Damage is rounded to a whole number.

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | The boss's name font, a [Google Font](https://fonts.google.com) name. | Inter |
| **Name size** | 10 to 80 pixels. | 30 |
| **Text colour** | Colour of the name, level and numbers. | white (`#ffffff`) |
| **Health colour** | Where the health bar starts. | red (`#e8364f`) |
| **Health end colour (gradient)** | Where the health bar ends: it fades from the first colour to this one. | orange (`#ff8a3d`) |
| **Health track colour** | The empty part of the health bar. | see-through black (`rgba(0, 0, 0, 0.6)`) |
| **Background** | The box behind the boss. | dark, see-through (`rgba(16, 18, 24, 0.75)`) |
| **Damage numbers** | Colour of the `-100` that pops up. | yellow (`#ffcc33`) |
| **Heal numbers** | Colour of the `+100` that pops up. | green (`#2bd576`) |

The boss's profile picture shows when the platform sends one with the event; otherwise the first letter of their name.
**Boss level** goes up by one with each new boss. The numbers under the bar read like `750 / 1000`.

### Controls

| Button | What it does |
| --- | --- |
| **Test a hit** | A "Test hero" hits for a quarter of the boss's health. Four hits make Test hero the boss. |
| **Start over with the first boss** | Back to the **First boss** with full health, level 1. |

!!! note "Which buttons change the real fight"
    The fight is saved under its **Fight name**. The preview starts from that saved fight, but **Test a hit** and the
    **Emulate** buttons only hit the boss in the preview: your overlay in OBS keeps the real fight. **Start over with
    the first boss** is different: it restarts the real fight too, and your overlay in OBS shows that the next time it
    loads (for example when you click **Save**).

## What it reacts to

| Event | Damage | Who attacks |
| --- | --- | --- |
| Follow | **Damage per follow** | The follower |
| Sub, resub | **Damage per sub** | The subscriber |
| Gifted sub | **Damage per sub** | The gifter |
| Gift bomb (many gifts at once) | **Damage per sub** × the number of gifts, once (the single gifts that belong to it add nothing more) | The gifter |
| Cheer (bits), Kicks | **Damage per bit or Kick** × the amount | The person who sent them |
| Tip, Super Chat, charity donation, merch, Rumble rant | **Damage per 1.00 tipped** × the amount | The person who paid |
| Raid | **Damage per raiding viewer** × the raiders | The raiding streamer |
| YouTube Jewels, channel points | None | |

The boss is matched by name, ignoring capitals, on every platform. So a viewer with the same name as the boss on
another platform heals the boss too. The hit that brings the boss to 0 makes the attacker the next boss; damage beyond
0 is lost.

## Limits

- **Older hype bosses count gift bombs twice.** A hype boss added before Cuebot learned to count a gift bomb once
  keeps its old code: 5 gifted subs do 1000 damage instead of 500. Add the widget again to get the fix (use the same
  **Fight name** to keep the fight).
- **The fight only moves while the overlay is open.** The counting happens in the overlay page itself. Support while
  OBS is closed does no damage.
- **Money is not converted.** A $5 tip and a €5 tip do the same damage.
- If overlay alerts are paused, the hits wait and land when you resume.

## Try it

Click **Test a hit** a few times, or pick a platform next to **Emulate** and click **Sub** or **Cheer**. Then click
**Start over with the first boss** only if you want the real fight to start over (see the note above).

## Ideas

- **A fresh fight each stream:** click **Start over with the first boss** before you go live, then **Save**.
- **A long fight:** **First boss health** `5000` and **Extra health for each new boss** `2500`, for a big community.
- **Tips matter most:** set **Damage per follow** to 0 and raise **Damage per 1.00 tipped or Super Chat**.

## Something wrong?

- **The real fight is stuck on an old boss.** Click **Start over with the first boss** in the widget editor, then
  **Save**.
- **I changed First boss or its health, and nothing changed.** The saved fight keeps going. Click **Start over with
  the first boss**, then **Save**.
- **The boss does not take damage from someone.** That person is the boss (or has the same name on another platform):
  their support heals them.
- **Two bosses fight together.** They have the same **Fight name**. Give each its own.
- **Hits arrive late.** Overlay alerts may be paused; the boss waits with them.
- **A gift bomb did double damage.** Your hype boss was added before the fix (see [Limits](#limits)). Add it again.
