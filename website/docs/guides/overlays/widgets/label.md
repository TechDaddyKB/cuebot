# Label

A **Label** is one line of text that keeps itself up to date. "Latest follower: Bob", "Subs this stream: 12",
"Top tipper: Ann $50.00", or the last five people who raided you. You pick what it counts, and it changes by itself as
things happen on stream.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Label**. In the
    [designer](../overlay-designer.md): **+ Add** › **Label (latest, totals, top donor)**. To change it, click
    **Edit…** on its row.

![The label in the widget editor](../../../assets/screens/widget-label.png)

## Where the numbers come from

Cuebot keeps **stream totals**: every follow, sub, tip, cheer, raid, Super Chat, Kicks gift, Jewel, charity donation,
merch sale and channel point redemption that reaches your [alerts](../alerts.md), from every platform and every tip
service you connected (see [Tips and donations](../../services/tips-and-donations.md)). The label reads those totals.

Totals are kept for **this stream**, **this week**, **this month** and **all time**:

- **This stream** starts over 15 minutes after you went offline on every platform (unless you set it to reset only by
  hand, see [Stream totals and test events](index.md#stream-totals-and-test-events)).
- **This week** and **this month** start over with the calendar (weeks start on Monday).
- **All time** never starts over.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Label**. It goes in the top left, 700 × 70 pixels on a
   1920 × 1080 canvas. Make it wider if your text is long: text that does not fit is cut off.
2. Click **Edit…** on the label's row. The widget editor opens in your browser.
3. Open the **What it shows** group and pick the **Alert type** and what to **Show**.
4. Open the **Text** group and change **Text before** so it matches what you picked.
5. Click **Save**.

![Every settings group of the label](../../../assets/screens/widget-label-settings.png)

## Every setting

### What it shows

| Setting | What it does | Default |
| --- | --- | --- |
| **Alert type** | What to look at: **Followers**, **Subscribers**, **Tips**, **Cheers (bits)**, **Raids**, **Super Chats**, **Kicks**, **YouTube Jewels**, **Charity donations**, **Merch**, **Channel points**, or **Revenue (tips, Super Chats, charity and merch added up)**. | Followers |
| **Show** | **Latest name** (the newest one), **Latest name and amount** ("Ann $5.00"), **Count** (how many), **Amount (money, bits...)** (added up), **Top single donation** (the biggest one), **Top donator (added up)** (who gave the most in total), or **Recent names** (a list). | Latest name |
| **For counts, amounts and tops** | The period: **This stream**, **This week**, **This month** or **All time**. Only **Count**, **Amount** and the two tops use it. | This stream |
| **Recent names shown** | How many names **Recent names** lists, 1 to 25. | 5 |
| **Between recent names** | What goes between the names. | ` • ` (a dot with a space on each side) |

### Text

| Setting | What it does | Default |
| --- | --- | --- |
| **Text before** | Words in front of the value. Leave a space at the end. | `Latest follower: ` |
| **Text after** | Words after the value, like ` subs today`. | empty |
| **When there is nothing yet** | What to show before anything happened, like `Be the first!`. | `—` |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Text size** | 10 to 120 pixels. | 32 |
| **Weight** | **Regular**, **Semi-bold**, **Bold** or **Black** (thickest). | Bold |
| **Text colour** | Colour of the text before and after. | white (`#ffffff`) |
| **Value colour** | Colour of the value itself (the name or number). | yellow (`#ffcc33`) |
| **Align** | **Left**, **Centre** or **Right** in the widget's box. | Left |
| **Text shadow** | A soft shadow, so the text is easy to read on a busy game. | on |
| **Flash when it changes** | A short flash each time the value changes. | on |

## What it reacts to

The label reads the **stream totals** and changes every time they change. It does not react to single alerts, so the
**Emulate** buttons in the editor do not move it.

- **Latest name**, **Latest name and amount** and **Recent names** ignore the period: they always show the newest.
- Cuebot keeps the last 25 names per type, so **Recent names** can show at most 25.
- **Top single donation** and **Top donator (added up)** only work for types with an amount: Tips, Cheers, Super
  Chats, Kicks, YouTube Jewels, Charity donations, Merch and Revenue. For Followers, Subscribers, Raids and Channel
  points they always show the "nothing yet" text.
- **Count** and **Amount** are the same number for follows, raids and other things that have no amount.
- For **Channel points**, **Amount** is the total points that viewers spent on Twitch or Kick rewards. Rewards bought in
  Cuebot's own [points store](../../chat/store.md) are not counted.

## Limits

- **Money shows in your currency, but is not converted.** Counts, amounts and tops of money use the currency you set
  on **On stream** › **Top Spenders**, section **Currency** (US dollars at first). Cuebot adds amounts as they come: a 5 USD
  tip and a 5 EUR tip make 10. **Latest name and amount** uses the tip's own currency.
- Bits, Kicks and Jewels show as plain numbers, without a sign.
- One label shows one value. Want several? Add several labels and line them up in the designer.

## Try it

The Emulate buttons do not change your stream totals (see [What it reacts to](#what-it-reacts-to)). To check your
settings, change **When there is nothing yet** and look at the preview, or wait for a real follow. The preview shows
your real totals. A test tip from a tip service's test button does count for this stream.

A wrong value, or a test event that still shows? Fix it on **Chat** › [Stream Data](../../chat/stream-data.md), or
with the [Stream totals sub-actions](../../../reference/sub-actions/stream-totals.md) (for example **Set or clear a
latest entry**).

## Ideas

| You want | Set |
| --- | --- |
| "Latest follower: Bob" | **Alert type** Followers, **Show** Latest name, **Text before** `Latest follower: ` |
| "Subs this stream: 12" | **Alert type** Subscribers, **Show** Count, period **This stream**, **Text before** `Subs this stream: ` |
| "Top tipper this month: Ann $50.00" | **Alert type** Tips, **Show** Top donator (added up), period **This month** |
| "Raided by: Ann • Bob • Cy" | **Alert type** Raids, **Show** Recent names, **Recent names shown** `3` |
| "Raised today: $120.00" | **Alert type** Revenue, **Show** Amount, period **This stream** |

## Something wrong?

- **It shows the "nothing yet" text.** Nothing of that type has happened in that period. Remember that **This stream**
  started over after your last stream. With a top, check that the type has amounts (see above).
- **The count is too low.** Only events that reach Cuebot count. A tip service must be connected (**Connect > Donations**),
  and Cuebot must be running during the stream.
- **It shows $ but I take euros.** Set your currency on **On stream** › **Top Spenders**, section **Currency** (for example
  `EUR`), then reload the overlay in OBS.
- **The Show alert sub-action does not change it.** That sub-action only plays an alert; it does not add to your
  stream totals.
- **Emulate does nothing.** That is expected: Emulate never changes stream totals.
