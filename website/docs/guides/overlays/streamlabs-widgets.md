# Streamlabs widgets

Have a custom widget made for **Streamlabs**? Cuebot runs Streamlabs custom code too, so you can bring it along. For
example, an alert box or a chat box you bought for Streamlabs. This page says how Cuebot spots it, what works and what
it changes. It builds on [Writing your own overlay widgets](widget-code.md); read that first if you are new to widget
code.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add widget…** (pick the Streamlabs
    `.zip`). In the [designer](overlay-designer.md): **+ Add** › **StreamElements or Streamlabs widget (.zip)…**.

## Add one

1. Go to **On stream > Overlays & Widgets**.
2. On your overlay's row, click **Add widget…**.
3. Pick the Streamlabs `.zip` (the file picker calls it "StreamElements or Streamlabs widget (.zip)").
4. The widget covers the whole canvas at first: change its **X**, **Y**, **W** and **H** to fit.
5. Click **Edit…** on its row to change its settings.

Only have the code, no zip? Add a **Blank custom widget (write your own code)**, paste the code into the HTML, CSS, JS
and Fields tabs of the editor (see [Make a new widget](widget-code.md#make-a-new-widget)), then click **Save**.

## What works

| Kind of widget | Works? | Notes |
| --- | --- | --- |
| Chat box | Yes | Gets chat from every platform. Never gets alerts. |
| Event list | Yes | Shows the latest alerts. Never gets chat. |
| Alert box | Yes | Alerts wait their turn, one after another. Never gets chat. |
| Goal | Yes | Shows this stream's progress (see [Goals](#goals)). |
| Plain widget (only `onLoad` / `onEventReceived`) | Yes | Gets alerts, never chat. |
| Boss battle, spin wheel | No | Streamlabs' boss battle and spin wheel events are not sent. |

## How Cuebot spots Streamlabs code

Cuebot looks at the code by itself, when you import a zip, when you save in the editor, and for the editor's live
preview:

| If the code has… | Cuebot treats it as… |
| --- | --- |
| `chatlist_item` in the HTML | A chat box |
| `eventlist_item` in the HTML | An event list |
| `"goalLoad"` or `"goalEvent"` (in quotes) in the JS | A goal |
| `alert-wrap` in the HTML | An alert box |
| `document.addEventListener("onLoad"…)` or `("onEventReceived"…)` (also `bossLoad`, `bossDamaged`, `bossKilled`) | A plain widget |

Code that uses `onWidgetLoad` is StreamElements code, and Cuebot leaves it alone.

## What Cuebot does for Streamlabs code

- It changes Streamlabs field types to Cuebot's: `textfield` and `textinput` become `text`, `fontpicker` becomes
  `googleFont`, a field with no type becomes `text`, and a slider's `steps` becomes `step`.
- It adds the settings Streamlabs normally gives (see [The settings Cuebot adds](#the-settings-cuebot-adds)).
- It fires `onLoad` (with the settings) and `onEventReceived` on `document`, like Streamlabs. A goal gets `goalLoad`
  instead of `onLoad`.
- **Chat box**: each message is drawn from your `#chatlist_item` template into `#log`, with `{from}`, `{messageId}`,
  `{color}` and `{message}` filled in. At most 100 messages stay. A deleted message, or all messages of a banned
  viewer, are taken out of `#log` (the items with that `data-id` or `data-user-id`).
- **Event list**: each alert is drawn from `#eventlist_item` with `{eventType}`, `{tag}`, `{from}`, `{message}` and
  `{amount}`. It shows at most **Events shown** (10 at first) and fills itself with recent alerts when it starts.
- **Alert box**: each alert fills `{name}`, `{amount}`, `{count}`, `{message}`, `{userMessage}`, `{product}`, `{img}`
  and `{messageTemplate}` in your HTML, then runs your JS. The alert stays for **Alert duration (seconds)** (8 at
  first; change it on the **Settings** tab, in the **Alerts** group), and the next alert waits until then. Streamlabs'
  own custom widget has no such line, so in Cuebot alerts never pile on top of each other. Alerts Cuebot learnt about
  late ([catch-up alerts](alerts.md#missed-alerts-catch-up)) are skipped, unless the widget has a `showCatchUp`
  setting that is ticked. **Skip alert** ends the alert on screen.
- **Goal**: `goalLoad` when it starts, and `goalEvent` each time the totals change.

### The settings Cuebot adds

| Kind | Settings (group) |
| --- | --- |
| Chat box | **Background color**, **Text color**, **Font size** (`20px`), **Hide messages after** (Streamlabs settings) |
| Event list | **Background**, **Text color**, **Font** (`Open Sans`), **Font size**, **Events shown** (10), **Show animation** (`fadeIn`), **Hide animation** (`fadeOut`), **Animation speed** (`1s`), **Rotate X**, **Rotate Y**, **Hue**, **Saturation**, **Brightness** (Streamlabs settings) |
| Alert box | **Alert duration (seconds)** (8), and **Message (follow)**, **Message (subscription)**, **Message (donation)**, **Message (bits)**, **Message (raid)**, **Message (superchat)**, **Message (merch)** (Alerts) |
| Goal | **Goal** (Tips, Followers, Subscribers, Bits or Super Chats), **Title** (`My Goal`), **Target** (100), **Starting amount** (0) (Goal) |

Charity donations use a built-in message with no setting. Channel points, Kicks and Jewels have no message setting:
`{messageTemplate}` is then just the viewer's name.

### Goals

A Streamlabs goal shows **this stream's** count (followers, subs, bits) or amount (tips, Super Chats), plus the
**Starting amount**. Its target is **Target**; when that is empty, the goal you set in Cuebot (with the **Set a stream
total's goal** sub-action) is used. With a start of 50, a target of 100 and 10 new ones it stands at 60 (60%). Streamlabs counts from when you started the goal; Cuebot counts from the start of
the stream, because that is the closest total it has.

## Streamlabs events

Alert events look like this: `{ type, from, name, message, amount, formattedAmount, currency, tag, isTest, createdAt,
platform, … }`.

- `type` is `follow`, `subscription`, `donation`, `bits`, `raid`, `superchat`, `merch`, `twitchcharitydonation`,
  `redemption`, `kicks` or `jewels`.
- For `superchat`, `amount` is in millionths, as on Streamlabs: $25 is `25000000`. Use `displayString` or
  `formattedAmount` to show it.
- `platform` is `twitch_account`, `youtube_account`, `kick_account` or `rumble_account` for alerts from those
  platforms, as in Streamlabs' own examples. Tips and orders carry the raw service name instead, like `donations` or
  `kofi`.
- `currency` and `formattedAmount` use the alert's own currency when it has one, otherwise your currency from
  **On stream > Top Spenders** › **Currency**.

Chat events (chat box only) look like this: `{ command: "PRIVMSG", from, body, platform, messageId, owner,
subscriber, userType, tags }`, with `platform` like `twitch_account`.

## On the Streamlabs side

Streamlabs explains its custom widget code in
[How to get started with Streamlabs custom widgets](https://streamlabs.com/content-hub/post/how-to-get-started-with-streamlabs-custom-widgets).
Cuebot follows that guide: `document.addEventListener("onEventReceived", …)`, with the data in `obj.detail`. Streamlabs
does not publish everything (for example `onLoad`, `chatlist_item` or the `fontpicker` type), so those parts follow
how Streamlabs widgets are usually written.

## Something wrong?

| What you see | What to do |
| --- | --- |
| The widget shows nothing at all | Its code may not match any row in [How Cuebot spots Streamlabs code](#how-cuebot-spots-streamlabs-code). Check it uses `document.addEventListener("onLoad"…)` or one of the templates. |
| A chat box never shows alerts, or an alert box never shows chat | That is how Streamlabs widgets work: chat only reaches chat boxes. |
| Alerts stay too long or too short | Change **Alert duration (seconds)** on the **Settings** tab. |
| A Channel points or Kicks alert shows only a name | Those types have no message setting. Change the widget's own HTML or JS. |
| A boss battle or spin wheel does nothing | Not supported. |
