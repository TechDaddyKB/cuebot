# Event list

The **Event list** shows the latest things that happened on stream: "Bob followed", "Ann subscribed for 12 months",
"Cy tipped $5.00". New ones slide in at the top. It is a running thank-you list, from every platform at once.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Event list**. In
    the [designer](../overlay-designer.md): **+ Add** › **Event list**. To change it, click **Edit…** on its row.

![The event list in the widget editor](../../../assets/screens/widget-eventlist.png)

## Where the events come from

The same events as your [alerts](../alerts.md): follows, subs and gift subs, tips, cheers, raids, Super Chats, Kicks,
YouTube Jewels, charity donations, merch sales and channel point redemptions. They come from Twitch, YouTube, Kick and
Rumble and from every tip and shop service you connected (see [Tips and donations](../../services/tips-and-donations.md)).

When the overlay loads, the list starts with the most recent events Cuebot remembers, so it is not empty after you
restart OBS.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Event list**. It goes in the top right, 380 × 420 pixels on a
   1920 × 1080 canvas. Make it taller for more events, or give it more room if you turn on **Show messages with tips
   and Super Chats**.
2. Click **Edit…** on the event list's row. The widget editor opens in your browser.
3. Open the **Events** group and untick the events you do not want.
4. Open the **Layout** group and set **Events shown**.
5. Click **Save**.

![Every settings group of the event list](../../../assets/screens/widget-eventlist-settings.png)

## Every setting

### Events

| Setting | What it does | Default |
| --- | --- | --- |
| **Follows** | "Bob followed". | on |
| **Subs and gifts** | "Ann subscribed", "Ann subscribed for 12 months", "Cy got a gift sub from Ann", "Ann gifted 5 subs". | on |
| **Tips** | "Cy tipped $5.00". | on |
| **Cheers** | "Cy cheered 100 bits". | on |
| **Raids** | "Dee raided with 25". | on |
| **Super Chats** | "Ann sent a $5.00 Super Chat". | on |
| **Kicks** | "Ann sent 100 Kicks". | on |
| **YouTube Jewels** | "Ann sent 50 Jewels". | on |
| **Charity donations** | "Ann donated $10.00 to charity". | on |
| **Merch** | "Ann bought Hoodie ($45.00)". The items come from the shop; without them it says "merch". | on |
| **Channel point redemptions** | "Ann redeemed Hydrate". | off |

### Layout

| Setting | What it does | Default |
| --- | --- | --- |
| **Events shown** | How many events the list holds, 1 to 25. The oldest goes when a new one comes. | 6 |
| **Newest at the** | **Top** or **Bottom**. | Top |
| **Show the platform** | A small **TWITCH**, **KICK**, **RUMBLE** or **YOUTUBE** word on each event. Events from tip and shop services get no word. | on |
| **Show messages with tips and Super Chats** | Adds the message a viewer wrote with a tip, Super Chat or charity donation. | off |
| **Hide events after (seconds, 0 = never)** | Each event fades away after this many seconds, 0 to 3600. With a number here, the list starts empty when the overlay loads and only shows new events. | 0 |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Text size** | 10 to 48 pixels. | 18 |
| **Text colour** | Colour of "followed", "tipped $5.00" and the rest. | white (`#ffffff`) |
| **Name colour** | Colour of the viewer's name. | yellow (`#ffcc33`) |
| **Background** | The box behind each event. In `rgba(...)`, the last number is how solid it is (0 to 1). | dark, see-through (`rgba(16, 18, 24, 0.72)`) |
| **Corner rounding** | How round each box is, 0 to 24. | 10 |
| **Twitch colour** | The thin line on the left of Twitch events. | `#9146FF` |
| **Kick colour** | The line for Kick events. | `#53FC18` |
| **Rumble colour** | The line for Rumble events. | `#85C742` |
| **YouTube colour** | The line for YouTube events. | `#FF0033` |

## What it reacts to

Each **alert** as it happens, from every platform and service. The **Emulate** buttons in the editor add lines to the
preview. When you pause overlay alerts, the list waits too and catches up when you resume.

- A Twitch gift bomb shows both the gifter's line ("Ann gifted 5 subs") and one line for each viewer who got a sub.
- The message only shows for tips, Super Chats and charity donations.
- If you have no real events yet, the editor preview shows three sample events so you can see the look.

## Limits

- At most 25 events at a time.
- Money uses the currency of each tip or Super Chat. Only when an event has no currency does it use your
  currency (set under **Currency** on **On stream** › **Top Spenders**).
- One copy of the widget has one set of settings. For two different lists, add the widget twice.

## Try it

Pick a platform next to **Emulate** and click **Follow**, **Sub**, **Gift subs**, **Cheer**, **Raid** and so on.
Each one adds a line to the preview. Pick **Donations**, **Ko-fi** or **Fourthwall** for tips, merch and charity
donations.

![The event list preview after some emulated events](../../../assets/screens/widget-eventlist-emulated.png)

## Ideas

- **Only money:** untick everything except **Tips**, **Super Chats**, **Cheers**, **Kicks** and **Charity donations**.
  Tick **Show messages with tips and Super Chats**.
- **A pop-in feed:** set **Hide events after** to `10` and **Events shown** to `3`. Events show for 10 seconds, then
  fade, so the corner of your stream is empty when nothing happens.
- **Two lists:** add the widget twice (once for follows and subs, once for money) and place them side by side. Each
  copy has its own settings: use **Add Cuebot widget** again, not the same widget from the library.

## Something wrong?

- **The list is empty.** Nothing has happened yet, or the events you get are unticked. With **Hide events after** set,
  the list starts empty on purpose.
- **Events come late.** Overlay alerts may be paused (**Pause alerts** on **Overlays & Widgets**, or the **Pause, skip
  or mute overlay alerts** sub-action). The list waits with them and catches up when you resume.
- **A redemption is missing.** **Channel point redemptions** is unticked at first.
- **A gift bomb fills the whole list.** Each viewer who got a gift gets a line. Raise **Events shown**,
  or untick **Subs and gifts** and use an [alert](../alerts.md) for subs instead.
- **A tip has no platform word.** Tips from tip and shop services (Ko-fi, StreamElements, Streamlabs and so on) never get
  one.
