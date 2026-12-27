# StreamLoots

StreamLoots lets viewers buy **chests** (packs of cards) and play the **cards** on your stream, like "Hydrate" or "Play
with no HUD for 5 minutes". Cuebot listens to your StreamLoots alerts, and each purchase, gift and card becomes a
trigger. Example: a viewer plays the card "Hydrate", and Cuebot plays a gulping sound and shows a water bottle in OBS.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › sub-page **Apps & services** › card **StreamLoots**. Or press
    ++ctrl+k++ and type "StreamLoots".

![Connect > Apps & devices > Apps & services with the cards folded](../../assets/shots/start/connect-apps-devices-apps-services.png)

## What you need

- A StreamLoots account with a card collection.
- Your **Alerts widget URL**: the private web address of your StreamLoots alerts. StreamLoots has no other way for
  apps to connect, so this is what Cuebot uses.

## Set it up

**On the StreamLoots side** ([StreamLoots help: Alerts and Widgets](https://support.streamloots.com/hc/en-us/categories/360003682797-Alerts-and-Widgets)):

1. Sign in on [streamloots.com](https://www.streamloots.com) and open your dashboard.
2. Go to **Alerts & Widgets** › **Alerts**.
3. Show the alerts web link (it starts with `https://widgets.streamloots.com/alerts/`) and copy it.

**In Cuebot:**

1. Click **Connect** in the left rail, then **Apps & devices**, then **Apps & services** in the list under it.
2. Open the **StreamLoots** card.
3. Paste the link into **Alerts widget URL**. It stays hidden as dots.
4. Tick **Connect automatically on startup** if Cuebot should connect by itself every time it starts.
5. Click **Connect**. The status says "Connected to the StreamLoots alerts stream; waiting for alerts".
6. On the StreamLoots website, click the **Test** button for alerts. That real test alert comes through this
   connection, and the card shows it after **Last alert:**.

![The StreamLoots card, not connected yet, with the test alert list](../../assets/shots/services/card-apps-devices-streamloots.png)

StreamLoots accepts any alert id, even a wrong one, so "Connected" does not prove the link is right. The **Test**
button on the StreamLoots website does.

!!! warning "Treat the link like a password"
    Anyone with your Alerts widget URL can watch your alerts. Do not show it on stream.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Alerts widget URL** | Your private alerts link (or just the alert id at its end). Saved locked (encrypted). | Empty ("No Alerts widget URL saved") |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | Off |
| **Connect** / **Disconnect** | Connect now, or stop. | |
| **Last alert:** | The newest alert Cuebot heard. | "No alert yet" |
| Test list + **Send test alert** | Makes a pretend alert inside Cuebot only, so you can try your actions. Pick **purchase** (3 chests), **gift** (2 chests to a viewer), **communityGift** (5 chests) or **redemption** (the card **Hydrate**, rarity epic, message "Stay hydrated!"). Nothing is sent to StreamLoots. | purchase |

## Triggers and variables

| Trigger (under **StreamLoots**) | When it runs | Settings (default) |
| --- | --- | --- |
| **Card redeemed** | A viewer plays a card. This is where the card's fun effect happens. | **Card names** (empty = any card; several with commas), **Rarity** (**Any**, common, rare, epic, legendary) |
| **Pack purchased** | A viewer buys chests for themselves. | **Minimum chests** (1) |
| **Pack gifted** | Someone gifts chests, to one viewer or to the community. | **Minimum chests** (1), **Include community gifts (random viewers)** (on) |
| **Other alert (e.g. reactions)** | Any other StreamLoots alert. | **Alert types** (empty = any) |
| **Connected** / **Disconnected** | Cuebot connects, or the connection ends. | none |

Variables every alert gives: `%user%` (also `%userName%`), `%message%`, `%alertMessage%` (StreamLoots' own alert
text), `%alertType%`, `%imageUrl%`, `%soundUrl%`, `%videoUrl%`, `%fields%` and `%isTest%` (`True` for a pretend alert).

| Trigger | Extra variables |
| --- | --- |
| **Card redeemed** | `%cardName%`, `%cardId%`, `%cardSetId%`, `%cardDescription%`, `%cardRarity%`, `%longMessage%`, `%hasVideo%` |
| **Pack purchased** / **Pack gifted** | `%quantity%`, `%giftee%` (also `%recipient%`; empty for a community gift), `%communityGift%`, `%isGift%` |

Played cards go into the activity feed as redemptions, so they reach the credits. Purchases and gifts show as "3
chests", not as money: StreamLoots sends no money amount. So chests never add time to a
[subathon timer](subathon-timers.md) or count as money for a [goal](goals.md). To make them count, add a step to a
**Pack purchased** action, like **Add time** or **Add goal points**.

| Sub-action | What it does |
| --- | --- |
| **StreamLoots** › **Send test event** | Makes a pretend alert from an action. **Alert**: purchase, gift, communityGift or **redemption** (default). |

Full details: [StreamLoots triggers](../../reference/triggers/streamloots.md),
[StreamLoots sub-actions](../../reference/sub-actions/streamloots.md) and the script functions
[streamloots.*](../../reference/script-functions/streamloots.md).

## Examples

**One action per card**

1. Make an action called "Card: Hydrate".
2. Add the trigger **StreamLoots** › **Card redeemed** and type `Hydrate` into **Card names**.
3. Add a sound, an OBS source that shows a water bottle, a wait, and hide it again.
4. To try it, pick **redemption** on the StreamLoots card and click **Send test alert**. The pretend card is called
   "Hydrate", so this action runs.

**Thank chest buyers**

1. Make an action called "Chest thanks".
2. Add the trigger **StreamLoots** › **Pack purchased**.
3. Add **Send chat message (any platform)** with `Thank you %user% for %quantity% chests!`

**Legendary moment**

1. Make an action with **StreamLoots** › **Card redeemed**, **Rarity** `legendary`.
2. Add a big sound and a [Show alert](../../reference/sub-actions/overlays.md#show-alert) step with **Message**
   `%user% played %cardName%!`.

## Something wrong?

| You see | What to do |
| --- | --- |
| "Paste your StreamLoots Alerts widget URL first." or "No Alerts widget URL saved" | Paste the link, then click **Connect**. |
| "That does not look like a StreamLoots Alerts widget URL or alert id." | Copy the link again from **Alerts & Widgets** › **Alerts**. |
| "StreamLoots did not accept the alert id. Copy the Alerts widget URL again and click Connect." | The link is wrong. Copy it again. |
| **Reconnecting in ...** ("no data or keep-alive for 95 s") | StreamLoots went quiet. Cuebot reconnects by itself. |
| Connected, but the StreamLoots test alert never arrives | The link belongs to another account, or was renewed. Copy it again. |
| A card plays but the action does not run | Check the spelling in **Card names**, and the **Rarity** setting. |
| Chests do not add subathon time | That is expected: chests are not money. See above. |

!!! warning "Partly checked"
    Cuebot connected to StreamLoots for real. But no real card or chest has come in yet. See
    [What's experimental](../help/experimental.md).

## How it works (for the curious)

The link holds your alert id. Cuebot opens the same live event stream that StreamLoots' own alert overlay uses (a
"server-sent events" stream: a web page that never finishes loading and adds a line for each alert). StreamLoots does
not document this stream for other apps; Cuebot follows what its overlay does. StreamLoots sends a keep-alive every 30
seconds; after 95 seconds of silence Cuebot reconnects. Alerts sent while Cuebot was offline are not sent again. The
link is stored locked in `integrations.json` in your [profile folder](../help/your-data.md).
