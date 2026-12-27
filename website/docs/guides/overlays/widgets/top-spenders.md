# Top spenders

The **Top spenders** widget is a little leaderboard of the viewers who supported you the most: "1. Ann $50.00,
2. Bob $25.00, 3. Cy $10.00". It is a thank-you that also makes people want to climb the list.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Top spenders**.
    In the [designer](../overlay-designer.md): **+ Add** › **Top spenders**. To change it, click **Edit…** on its row.

![The top spenders widget in the widget editor](../../../assets/screens/widget-topspenders.png)

## Where the list comes from

The widget shows Cuebot's [Top spenders](../../chat/top-spenders.md) list (**On stream** › **Top Spenders**). That page adds
up bits, subs and gift subs, Super Chats, Jewels, memberships, Kicks, rants, tips and merch from every platform and tip
service, in your own currency. Everything you set there counts here too: your **Currency**, **What things are worth**,
the **Never list**, **Weeks start on**, and **Count charity donations**.

![On stream > Top Spenders, with the list on the left and the currency and counting settings on the right](../../../assets/shots/overlays/on-stream-top-spenders.png)

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Top spenders**. It goes on the left, 520 × 260 pixels on a
   1920 × 1080 canvas. Make it taller if you show more than 3 people, or wide and short if you use **Everyone on one
   line**.
2. Click **Edit…** on the widget's row. The widget editor opens in your browser.
3. Open the **What it shows** group. Pick the **Period** and **How many people**.
4. Open the **Text** group and change the **Title (empty: none)**.
5. Click **Save**.

![Every settings group of the top spenders widget](../../../assets/screens/widget-topspenders-settings.png)

## Every setting

### What it shows

| Setting | What it does | Default |
| --- | --- | --- |
| **Period** | **This stream**, **Today**, **This week**, **This month**, **This year** or **All time**. When a week starts is set on **On stream** › **Top Spenders**. | This stream |
| **Platform (empty: every platform; or Twitch, YouTube, Kick, Rumble, Ko-fi...)** | Empty for every platform together. Or one platform's name, typed as it shows in the platform column on **On stream** › **Top Spenders**, like `Twitch`, `YouTube`, `Kick`, `Rumble` or `Ko-fi`. Capitals do not matter. | empty |
| **How many people** | 1 to 10. | 3 |
| **Layout** | **A list, one person per line**, or **Everyone on one line** (good for a bar along the bottom). | A list |

### Text

| Setting | What it does | Default |
| --- | --- | --- |
| **Title (empty: none)** | The heading. | `Top spenders` |
| **Show the place (1., 2., 3.)** | The number in front of each name. | on |
| **Show how much they spent** | The amount, in your currency. | on |
| **Show the platform** | Where each person spent it. Useful when **Platform** is empty. | off |
| **When nobody has spent anything yet** | The line shown before anyone spent anything in that period. | `Be the first!` |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 10 to 120 pixels. | 36 |
| **Text size** | 10 to 120 pixels. | 28 |
| **Space between people** | The gap between lines, 0 to 60 pixels. | 6 |
| **Name colour** | Colour of the names. | white (`#ffffff`) |
| **Amount colour** | Colour of the amounts. | yellow (`#ffcc33`) |
| **Title colour** | Colour of the title. | yellow (`#ffcc33`) |
| **Align** | **Left**, **Centre** or **Right**. | Left |
| **Text shadow** | A soft shadow for busy backgrounds. | on |
| **Flash when the top spender changes** | A short flash when someone new takes first place. | on |

## What it reacts to

The widget changes by itself whenever the Top spenders list changes: when someone spends something, or when you change
a setting or remove a purchase on **On stream** › **Top Spenders**. It does not react to the **Emulate** buttons: test and
emulated events are never counted as spending.

## Limits

- At most 10 people.
- **This stream** has its own clock: it starts when a platform goes live and ends 15 minutes after the last one goes
  offline. It does not follow the stream totals of the label and goal bar. **Start a new stream now** on **On stream** ›
  **Top Spenders** (or the **Start a new stream for top spenders** sub-action) only starts a new top-spenders stream.
- Each account is listed on its own. **Count linked accounts as one** on **On stream** › **Top Spenders** only changes the
  list on that page, not the widget.
- Purchases in another currency wait until Cuebot has the exchange rates, then they count.
- Names on the **Never list** (`Anonymous, AnAnonymousGifter, Someone` at first) are left out.

## Try it

The preview shows your real list. To see a full list, pick **All time** for a moment.

## Ideas

- **This stream's heroes:** **Period** This stream, **How many people** `3`, **Title** `Today's heroes`.
- **A ticker along the bottom:** **Layout** Everyone on one line, **How many people** `5`, a wide and short widget.
- **One per platform:** add the widget three times with **Platform** `Twitch`, `YouTube` and `Kick`.
- **A chat command and an alert:** the **Get top spenders** sub-action and the **New top spender this stream** trigger
  work with the same list. See [Top spenders](../../chat/top-spenders.md), the
  [spending sub-actions](../../../reference/sub-actions/spending.md) and the
  [spending triggers](../../../reference/triggers/spending.md).

## Something wrong?

- **It shows the "nobody yet" line.** Nobody spent anything in that period, or you typed a **Platform** with no
  purchases. Type it as it shows in the platform column on **On stream** › **Top Spenders**, or empty it.
- **Someone is missing.** Their name may be on the **Never list**, or it was a test event. Charity donations only count
  when **Count charity donations** is ticked on **On stream** › **Top Spenders**.
- **The amounts look wrong.** Check your **Currency** and **What things are worth** on **On stream** › **Top Spenders**.
- **This stream's list did not start over.** It starts over 15 minutes after you went offline on every platform. Click
  **Start a new stream now** on **On stream** › **Top Spenders** to start over by hand.
