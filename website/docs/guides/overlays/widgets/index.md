# Widgets

A **widget** is one piece of an overlay: a chat box, a goal bar, a countdown, snow falling over your stream. Think of
your [overlay](../overlays.md) as a see-through sheet on top of your stream, and widgets as the stickers you put on it.
Each widget does one job, and you can move it, resize it and change how it looks.

Cuebot comes with ready-made widgets. You do not need to write any code to use them: you pick one, place it, and change
its settings in a form. They work with every platform you connected (Twitch, YouTube, Kick, Rumble) and with your tip
and shop services.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets**. Each overlay's row has the **Add Cuebot widget** button, and each
    widget gets its own row under the overlay. Or press ++ctrl+k++ and type "overlays".

![An overlay in OBS with a label, a goal bar, an event list, an alert and a chat box](../../../assets/screens/overlay-live.png)

## Add a widget

You need an overlay first. If you do not have one, see [Overlays](../overlays.md).

**From the Overlays page:**

1. Go to **On stream > Overlays & Widgets**.
2. On your overlay's row, click **Add Cuebot widget**.
3. Pick a widget from the list. Cuebot adds it in a good spot for that kind of widget, sized to your canvas (see
   [Where each widget goes](#where-each-widget-goes)).
4. The widget now has its own row under the overlay, with **X**, **Y**, **W** and **H** boxes. **X** and **Y** are
   how far it is from the left and top edges, **W** and **H** are its width and height, all in pixels (the tiny dots
   your screen is made of).

![The Overlays & Widgets page](../../../assets/screens/page-overlays-widgets.png)

**From the designer:**

1. On your overlay's row, click **Design…**. The overlay opens in your web browser.
2. Click **+ Add** in the toolbar and pick the widget.
3. Drag it where you want it, and drag its corners to resize it. See [The overlay designer](../overlay-designer.md).

The two menus are almost the same. Only the desktop **Add Cuebot widget** menu has **Blank custom widget (write your own
code)**. Only the designer's **+ Add** menu has **Chat box (YouTube popout layout)**, **StreamElements or Streamlabs widget (.zip)…**
and **Library…** (widgets you already have).

**Remove** on a widget's row takes it off the overlay. The widget stays in your widget library, so you can put it back
later with its settings.

## Change a widget's settings

1. Click **Edit…** on the widget's row (or select it in the designer and click **Edit widget…**).
2. The **widget editor** opens in your browser. The **Settings** tab on the left has the widget's settings, in groups.
   Click a group's name to open it.
3. The preview on the right shows your changes straight away.
4. Click **Save** (or press Ctrl+S). Overlays that use the widget reload with the new settings.

The **Emulate** row above the preview sends pretend events (a chat message, a follow, a sub, a tip...) to the preview
only. Pick a platform in the list, then click a button. It is the safe way to see how a widget reacts. **Reset**
reloads the preview. More on the editor in [The widget editor](../widget-editor.md).

!!! note "The Overlay server must be running"
    **Edit…** and **Design…** open pages that Cuebot's **Overlay server** serves. If it is off, click **Start overlay
    server** in the banner at the top of **Overlays & Widgets**, or turn it on at **Connect > Servers**, card **Overlay
    server**.

## Every widget

The **Reacts to** column says what makes a widget change. It matters when you test:

- **Alerts**: each follow, sub, tip and so on as it happens. The **Emulate** buttons in the editor move these widgets.
- **Stream totals**: the numbers Cuebot keeps for this stream, week, month and all time. The **Emulate** buttons do
  **not** change these (see [Stream totals and test events](#stream-totals-and-test-events)).
- **Its own data**: something you run in Cuebot, like a poll, a giveaway or a subathon timer.

| Widget | What it does | Reacts to |
| --- | --- | --- |
| [Chat box](chat-box.md) | Your chat from every platform, with badges, emotes and pronouns | Chat messages and alerts |
| **Alert box** | Pop-up alerts for follows, subs, tips and more. It has its own designer: see [Alerts](../alerts.md) | Alerts |
| [Label](label.md) | One line of text, like "Latest follower: Bob" or "Tips this stream: $40" | Stream totals |
| [Goal bar](goal-bar.md) | A bar that fills up towards a goal of followers, subs, tips, bits and more | Stream totals (or a Ko-fi, Patreon, Fourthwall or Shopify goal) |
| [Event list](event-list.md) | The latest follows, subs, tips, cheers and raids, newest first | Alerts |
| [Credits roll](credits-roll.md) | End-of-stream credits that scroll up the screen | Stream totals |
| [Top spenders](top-spenders.md) | Who spent the most this stream, today, this week or longer | Cuebot's spending list (On stream > Top Spenders) |
| [Subathon timer](subathon-timer.md) | A countdown that subs, bits and tips add time to | Its own data (On stream > Subathon & Goals) |
| [Goal ladder](goal-ladder.md) | A points goal with steps, like a new emote at 10 points | Its own data (On stream > Subathon & Goals) |
| [Countdown](countdown.md) | Counts down some minutes, or to a time like 20:00 | Nothing: it only counts |
| [Emote rain](emote-rain.md) | Emotes from chat fly across the screen | Chat messages and alerts |
| [Hype cup](hype-cup.md) | Follows, subs, bits and tips drop coloured balls into a cup | Alerts |
| [Hype boss](hype-boss.md) | Support hits a "boss"; whoever lands the final hit becomes the next boss | Alerts |
| [Poll and prediction](poll.md) | Live results of a poll or prediction | Its own data (polls and predictions) |
| [Giveaway](giveaway.md) | Your giveaway: the prize, how to enter, and a spinning winner reveal | Its own data (Community > Giveaways & Store) |
| [Viewer queue](viewer-queue.md) | Who waits to play with you, and who is next | Its own data (Community > Viewer queue) |
| [Media request player](media-player.md) | Plays the YouTube videos viewers asked for in chat | Its own data (Audio > Media Requests) |
| [Charity campaign](charity.md) | Progress of a charity drive | A Twitch charity campaign, or stream totals |
| [Product showcase](product-showcase.md) | Your merch, one product at a time, and who just bought something | Your products, and merch alerts |
| [Seasonal effects](seasonal-effects.md) | Snow, leaves, hearts, confetti, blossoms, bubbles or stars | Alerts (a burst for each one) |
| [Blank custom widget](custom-widget.md) | A widget you write yourself, in HTML, CSS and JavaScript | Whatever you write |

## Where each widget goes

When you add a widget, Cuebot puts it here. The sizes are for a 1920 × 1080 canvas; on other canvases they are scaled
to fit. You can move and resize it afterwards.

| Widget | Size (W × H) | Where |
| --- | --- | --- |
| Label | 700 × 70 | Top left |
| Goal bar | 700 × 110 | Top left, under the label |
| Event list | 380 × 420 | Top right |
| Top spenders | 520 × 260 | Left, under the goal bar |
| Countdown | 640 × 260 | Centre |
| Subathon timer | 640 × 200 | Top centre |
| Goal ladder | 620 × 280 | Bottom left |
| Hype cup | 320 × 500 | Bottom right |
| Hype boss | 640 × 140 | Top centre |
| Poll and prediction | 560 × 380 | Left, half way down |
| Giveaway | 600 × 280 | Bottom centre |
| Viewer queue | 380 × 300 | Right, under the event list |
| Media request player | 640 × 420 | Bottom right |
| Charity campaign | 700 × 150 | Top centre |
| Product showcase | 560 × 180 | Bottom left |
| Credits roll, emote rain, seasonal effects | The whole canvas | |
| Chat box | 480 × 600 | Lower left (on a tall, phone-shaped canvas: the lower half) |
| Alert box | 60% of the width, half the height | Top centre |
| Blank custom widget | 700 × 80 | Top left |

## Stream totals and test events

The label, goal bar, credits roll and charity campaign read Cuebot's **stream totals**. Cuebot counts every follow, sub,
tip, cheer, raid, Super Chat, Kicks gift, Jewel, charity donation, merch sale and channel point redemption that reaches
your alerts, from every platform and tip service you connected.

- **This stream** means since you went live. Cuebot starts a new stream 15 minutes after you went offline on every
  platform, unless you chose **Only by hand** with the **Choose when this stream's totals reset** sub-action (see
  [Stream totals sub-actions](../../../reference/sub-actions/stream-totals.md)).
- **Test events** (for example the test button of a tip service) count for **this stream** only, so you can try your
  overlay. They are cleared when the next stream starts. Tick **Count test events in week, month and all-time totals**
  on **On stream > Totals & Corrections** to count them everywhere.
- **Emulate** in the widget editor never changes your totals. It only talks to the preview.
- The **Show alert** sub-action plays an alert but does not add to your totals.
- Fix a wrong number, or remove a test event, on [Stream Data](../../chat/stream-data.md).

!!! note "Money and your currency"
    Overlays show money in the currency you set on **On stream** › **Top Spenders**, section **Currency** (US dollars at
    first). Cuebot does not convert stream totals: a 5 USD tip and a 5 EUR tip add up to 10. Lines about one event
    (like the event list or **Latest name and amount**) use that event's own currency.

## Good to know

- **Built-in widgets are normal widgets.** Their code is in the **HTML**, **CSS** and **JS** tabs of the editor, and
  you can change it. Want a different look without touching code? Put your own CSS in the **My CSS** tab.
- **A widget keeps the code it was added with.** When Cuebot gets a better built-in widget in an update, widgets you
  added before keep their old code. To get the new one, add the widget again and copy your settings over. The widget
  pages say when a fix only reaches widgets added after an update.
- **One widget, many overlays.** A widget lives in your library. If you add the same widget to two overlays, both use
  the same settings.
- **Paused alerts hold some widget events too.** When you pause overlay alerts (with **Pause alerts** in the **Alerts** card of the page, or
  the **Pause, skip or mute overlay alerts** sub-action), widgets that react to each alert (event list, emote rain,
  hype cup, hype boss, seasonal bursts, the alert lines of the chat box) wait as well, and catch up when you resume.
  Widgets that show totals (labels, goal bars, credits, top spenders, charity, subathon timer, goal ladder) keep
  updating.
- **Mods can help.** With the [mod portal](../../mods/mod-portal.md), your mods can change widget settings from their
  phone. They never see or change a widget's code.
