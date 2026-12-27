# Goal bar

A **Goal bar** is a bar that fills up as you get closer to a goal, like "50 / 100 followers" or "$120 / $500 for the
new microphone". When the goal is reached, the bar changes colour and can say "Goal reached!".

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Goal bar**. In
    the [designer](../overlay-designer.md): **+ Add** › **Goal bar**. To change it, click **Edit…** on its row.

![The goal bar in the widget editor](../../../assets/screens/widget-goal.png)

## Where the numbers come from

Most goals count Cuebot's **stream totals**: the follows, subs, tips, cheers, Super Chats, Kicks, Jewels, charity
donations and merch sales that reach your [alerts](../alerts.md), from every platform and tip service you connected.
You pick the period: this stream, this week, this month or all time. **This stream** starts over 15 minutes after you
went offline on every platform (see [Stream totals and test events](index.md#stream-totals-and-test-events)).

A few goals read a service instead. Their settings are on **Connect** › **Webhooks**:

| Counts | Where it comes from |
| --- | --- |
| **Ko-fi goal** | The Ko-fi goal Cuebot keeps for you (see [Ko-fi](../../services/ko-fi.md), "The Ko-fi goal"). Its title, target, progress and currency come from there. |
| **Patreon paying patrons (now)** / **Patreon monthly pledges (now)** | Your patrons right now (see [Patreon](../../services/patreon.md)). You set the target in **Goal**. Monthly pledges use Patreon's currency. |
| **Fourthwall members (now)** | Your Fourthwall members right now (see [Fourthwall](../../services/fourthwall.md)). You set the target in **Goal**. |
| **Shopify merch goal** | The merch goal you set for Shopify: this stream's items sold or revenue, with its own title, target and currency (see [Shopify](../../services/shopify.md), "Merch counter and goal"). |

Want a goal with steps (a new emote at 10 points, another at 20)? That is the [Goal ladder](goal-ladder.md).

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Goal bar**. It goes in the top left under a label's spot,
   700 × 110 pixels on a 1920 × 1080 canvas. The title sits above the bar; make the widget taller if you make the title
   or the bar bigger.
2. Click **Edit…** on the goal bar's row. The widget editor opens in your browser.
3. Open the **Goal** group. Pick what it **Counts**, the **Counting** period and the **Goal**.
4. Type a **Title**, like `Sub goal`.
5. Click **Save**.

![Every settings group of the goal bar](../../../assets/screens/widget-goal-settings.png)

## Every setting

### Goal

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The words above the bar. Empty: no title (or, for the Ko-fi and Shopify goals, the title set there). | `Follower goal` |
| **Counts** | What fills the bar: **Followers**, **Subscribers**, **Tips**, **Cheers (bits)**, **Super Chats**, **Kicks**, **YouTube Jewels**, **Charity donations**, **Merch**, **Revenue (tips, Super Chats, charity and merch added up)**, or one of the service goals in the table above. | Followers |
| **Measure** | **How many** (each tip counts as 1) or **Amount** (a $5 tip counts as 5). The first choice, **Amount for money, bits and Kicks; otherwise how many**, picks for you: the amount for tips, Super Chats, charity, merch, revenue, bits, Kicks and YouTube Jewels; how many for the rest. Not used by the service goals. | the first choice |
| **Counting** | **This stream**, **This week**, **This month** or **All time**. Not used by the service goals. | This stream |
| **Goal** | The target, 1 or more. The Ko-fi and Shopify goals use their own target instead; only when that target is 0 is **Goal** used. | 100 |
| **Already counted before (added to the progress)** | A head start, 0 or more. Got 30 subs before you set this up? Put `30`. It is added to every goal, the service goals too. | 0 |

### Text

| Setting | What it does | Default |
| --- | --- | --- |
| **Numbers on the bar** | `12 / 100 (12%)`, `12 / 100`, `12%`, or **None**. | `12 / 100 (12%)` |
| **When reached (empty: keep the numbers)** | The text on the bar once the goal is reached. Empty keeps showing the numbers. | `Goal reached!` |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 0 to 80 pixels. 0 hides the title. | 24 |
| **Bar text size** | Size of the numbers on the bar, 8 to 60 pixels. | 20 |
| **Bar height** | How thick the bar is, 8 to 200 pixels. | 40 |
| **Corner rounding** | How round the bar's ends are, 0 (square) to 100. | 20 |
| **Text colour** | Colour of the title and numbers. | white (`#ffffff`) |
| **Bar colour** | Where the filled part starts. | purple (`#9146ff`) |
| **Bar end colour (gradient)** | Where the filled part ends: it fades from **Bar colour** to this. Use the same colour twice for a flat bar. | pink (`#ff4fa3`) |
| **Track colour** | The empty part of the bar. | see-through black (`rgba(0, 0, 0, 0.55)`) |
| **Bar colour when reached** | The colour of the whole bar once the goal is reached. | green (`#2bd576`) |

## What it reacts to

The goal bar reads the **stream totals** (or the service goal) and changes every time they change. The bar gives a
little bump each time it grows. It does not react to single alerts, so the **Emulate** buttons in the editor do not
move it. A test tip from a tip service's test button does count for this stream.

## Limits

- **Money shows in your currency** for stream-total goals (tips, Super Chats, charity, merch, revenue): the one set
  under **Currency** on **On stream** › **Top Spenders** (US dollars at first). Cuebot adds amounts without converting
  them: a 5 USD tip and a 5 EUR tip make 10. The Ko-fi, Patreon and Shopify goals use their own currency.
- Bits, Kicks and Jewels show as plain numbers, without a sign.
- The bar stops at full; the numbers keep counting past the goal (`120 / 100 (100%)`).

## Try it

The Emulate buttons do not change your stream totals, so the bar does not move when you click them. To see how a full
bar looks, put a big number in **Already counted before**, look at the preview, then set it back before you click
**Save**.

A wrong value, or a test event that still shows? Fix it on **Chat** › [Stream Data](../../chat/stream-data.md).

## Ideas

**A sub goal that starts over each stream:** **Counts** Subscribers, **Counting** This stream, **Goal** `20`, **Title**
`Sub goal`. Every new stream starts at 0.

**A monthly tip goal for a new microphone:** **Counts** Revenue, **Measure** Amount, **Counting** This month,
**Goal** `300`, **Title** `New mic`, **When reached** `Thank you!`.

**A follower goal you started on another app:** **Counts** Followers, **Counting** All time, **Goal** `1000`,
**Already counted before** the followers you had when you started using Cuebot.

**Your Ko-fi goal:** **Counts** Ko-fi goal, and empty the **Title** so the goal's own title shows.

## Something wrong?

- **The bar stays empty.** Nothing of that type has been counted in that period yet. Check that the platform or tip
  service is connected and that Cuebot ran during the stream.
- **The bar started over.** **This stream** starts over after you were offline on every platform for 15 minutes. Use
  **This week**, **This month** or **All time** for goals that should last.
- **Measure or Counting does nothing.** The Ko-fi, Patreon, Fourthwall and Shopify goals ignore both.
- **The title is wrong for the Ko-fi or Shopify goal.** The widget's **Title** wins. Empty it to show the goal's own
  title.
- **The wrong money sign.** Set your currency under **Currency** on **On stream** › **Top Spenders**.
- **Emulate does nothing.** That is expected: Emulate never changes stream totals.
