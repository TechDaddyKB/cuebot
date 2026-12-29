# Credits roll

The **Credits roll** is the end of a film, for your stream. A big "Thanks for watching!" scrolls up the screen,
followed by everyone who subscribed, followed, tipped, bought merch, cheered, sent Kicks or raided this stream. Put it
on your "Ending" scene.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Credits roll**.
    In the [designer](../overlay-designer.md): **+ Add** › **Credits roll**. To change it, click **Edit…** on its row.

![The credits roll in the widget editor](../../../assets/screens/widget-credits.png)

## Where the names come from

The credits roll reads Cuebot's **stream totals**: everyone who reached your [alerts](../alerts.md) this stream, from
every platform and tip service. Names appear in the order people first showed up. If one person tipped twice, they are
listed once, with their amounts added up.

"This stream" starts over 15 minutes after you went offline on every platform (see
[Stream totals and test events](index.md#stream-totals-and-test-events)).

!!! note "Not the same list as Chat > Credits"
    The widget does not use the list on [**On stream > Credits**](../../chat/credits.md). That page's settings (**Credit
    everyone who chatted**, **Never credit (bots)**, **Reset credits**, **Show test data**) and the credits
    sub-actions do not change what this widget shows. People who only chatted are not in the roll.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Credits roll**. It covers the whole canvas, so the names roll
   from the bottom edge to the top edge. To roll in just a part of the screen, make it narrower or shorter.
2. Click **Edit…** on the credits roll's row. The widget editor opens in your browser.
3. Open the **Content** group. Change the **Title** and the headings; empty a heading to leave that section out.
4. Open the **Rolling** group and pick a **Scroll speed (pixels per second)**.
5. Click **Save**.

![Every settings group of the credits roll](../../../assets/screens/widget-credits-settings.png)

## Every setting

### Content

Every heading's label ends in "(empty: leave out)": empty the heading and that section is left out.

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The big line at the top. | `Thanks for watching!` |
| **Subscribers heading (empty: leave out)** | The heading above subs (new subs, resubs and gift subs). | `Subscribers` |
| **Followers heading (empty: leave out)** | The heading above new followers. | `New followers` |
| **Tips heading (tips, Super Chats and charity; empty: leave out)** | The heading above tips, Super Chats and charity donations together. | `Tips` |
| **Merch heading (empty: leave out)** | The heading above merch buyers. | `Merch` |
| **Cheers heading (empty: leave out)** | The heading above people who cheered bits. | `Cheers` |
| **Kicks heading (empty: leave out)** | The heading above people who sent Kicks. | `Kicks` |
| **Raiders heading (empty: leave out)** | The heading above raiders. | `Raiders` |
| **Show amounts (tips, bits, Kicks, raid size)** | Adds what each person gave, like "Ann · $15.00", "Bob · 500 bits" or "Cy · 25 viewers". | off |
| **When nobody is in the credits yet** | The line shown when nobody is in any section. | `Thanks to everyone in chat!` |
| **Closing line** | The last line. | `See you next stream!` |

A section with nobody in it is left out, heading and all.

### Rolling

| Setting | What it does | Default |
| --- | --- | --- |
| **Scroll speed (pixels per second)** | How fast the names move up, 10 to 400 in steps of 5. 60 is calm; 150 is quick. | 60 |
| **Start over at the end** | When everything has rolled off the top, start again. Off: it rolls once. | on |
| **Pause before starting over (seconds)** | The wait before the next roll, 0 to 120. | 3 |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 16 to 160 pixels. | 56 |
| **Heading size** | 12 to 120 pixels. | 36 |
| **Name size** | 10 to 100 pixels. | 28 |
| **Name colour** | Colour of the names. | white (`#ffffff`) |
| **Title and heading colour** | Colour of the title and the headings. | yellow (`#ffcc33`) |

### Test

| Setting | What it does | Default |
| --- | --- | --- |
| **Start the roll again** | A button: starts the roll in the preview from the bottom. | |

## What it reacts to

The credits roll reads the **stream totals**. People who join during a roll are added at the next start, so the roll
never jumps. The **Emulate** buttons do not add names, because they do not change your stream totals. A test tip from a
tip service's test button does count for this stream.

When there are no names yet, the editor preview shows a few sample names for subs, followers, tips and raids, so you
can see the look.

## Limits

- **Money shows in your currency**: the one set under **Currency** on **On stream** › **Top Spenders** (US dollars at
  first). Amounts are not converted: a 5 USD tip and a 5 EUR tip from the same person show as 10.
- Only these sections exist: subs, followers, tips (with Super Chats and charity), merch, cheers, Kicks and raids.
  YouTube Jewels, channel point redemptions and people who only chatted are not in the roll.
- Cuebot keeps up to 1000 people per type for this stream.

## Ideas

- **An ending scene:** make an overlay called `Ending`, add only the credits roll, and put that overlay in your OBS
  "Ending" scene. In the OBS browser source, tick **Refresh browser when scene becomes active**, so it starts from the
  top each time the scene shows (see the [OBS browser source guide](https://obsproject.com/kb/browser-source)).
  Without it, OBS loads the page when OBS starts, and the roll may be half way when you switch to the scene.
- **Start it from an action:** use **Show, hide or change a layer** to **Hide** the credits roll, wait a
  second, then **Show** it. It rolls from the start each time it appears.
  See [Change an overlay from an action](../overlays.md#change-an-overlay-from-an-action).
- **Just the supporters:** empty **Followers heading** to leave out followers, and tick **Show amounts**.
- **A slow, single roll:** untick **Start over at the end** and set **Scroll speed** to `40`.

## Something wrong?

- **Only the "nobody yet" line shows.** Nobody has reached your alerts this stream, or every heading with people in it
  is empty.
- **Last stream's names are gone.** This stream's list starts over 15 minutes after you went offline on every
  platform.
- **The roll is already over when I switch to the scene.** Tick **Refresh browser when scene becomes active** in the
  OBS browser source.
- **Someone who only chatted is missing.** The roll only has people who reached your alerts. The chat list is on
  **On stream > Credits**.
- **The wrong money sign.** Set your currency under **Currency** on **On stream** › **Top Spenders**.
