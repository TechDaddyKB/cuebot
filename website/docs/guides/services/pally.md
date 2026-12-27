# Pally.gg

Pally.gg lets viewers tip you on a campaign page (an address like `pally.gg/p/your-page`). Cuebot listens to Pally.gg,
and each tip becomes a trigger. Example: CozyCass tips $5 on your page, and Cuebot thanks her in chat and plays a tip
alert on your overlay.

!!! tip "Where to find it"
    **Connect** (left rail) › **Donations** › **Pally.gg** in the **Services** list. Or press ++ctrl+k++ and type
    "donations".

![Connect > Donations with Pally.gg picked: the API key box, the page slug box, Connect, Send test event and Test through Pally.gg](../../assets/shots/donations/connect-donations-pally-gg.png)

## What you need

- A Pally.gg account with at least one page.
- A Pally.gg **API key**: a secret code that lets Cuebot hear your tips. Make one just for Cuebot (see
  [On the Pally.gg side](#on-the-pallygg-side)).

## Set it up

1. Create an API key on Pally.gg (see [On the Pally.gg side](#on-the-pallygg-side)) and copy it.
2. In Cuebot, click **Connect** in the left rail, then **Donations**.
3. Click **Pally.gg** in the **Services** list.
4. Paste the key into **API key**. Under the box it now says **Saved token:** with dots and the last few letters.
5. Optional: type a page slug into **Page slug (optional; empty = all your pages)** to hear only one page. The slug
   is the last part of the page address: for `pally.gg/p/my-charity` it is `my-charity`. Leave it empty to hear
   tips from all your pages.
6. Click **Connect**. The status says "Connected to Pally.gg (all your pages)" or "Connected to Pally.gg (page
   my-charity)".
7. Click **Test through Pally.gg**. Cuebot asks Pally.gg's own server to send a sample tip back. In a moment it shows
   in the **Last events** card. This proves the real connection works.

The sample from **Test through Pally.gg** is a $5 tip from "Someone" to a page with the slug `pally` (Pally.gg's own
example). It is marked as a test (`%isTest%` = True, `%isEcho%` = True). A **Campaign tip** trigger set to your own
page's slug does **not** run for it; leave the trigger's page box empty while you test.

**Send test event** (with **campaignTip** in the list) makes the same pretend tip inside Cuebot only, without asking
Pally.gg. Use it to try your actions while you are not connected.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **API key** | The secret code from Pally.gg. Hidden as dots. | empty |
| **Page slug (optional; empty = all your pages)** | Only hear tips for this one page. Empty: all your pages. | empty |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | ticked |
| **Connect** / **Disconnect** | Starts or stops listening. Your settings stay. | |
| **Send test event** | A pretend tip inside Cuebot only. | |
| **Test through Pally.gg** | Asks Pally.gg to send a sample tip back over the real connection. Needs a connection. | |

## Triggers

| Trigger | When it runs | Useful variables |
| --- | --- | --- |
| **Campaign tip** | Someone tips on one of your Pally.gg pages, or you press **Replay Alert** in Pally.gg. | `%user%`, `%amount%`, `%formattedAmount%`, `%message%`, `%campaignTitle%`, `%campaignSlug%`, `%campaignUrl%`, `%tipNetAmount%`, `%isReplay%` |
| **Connected** / **Disconnected** | Cuebot connects, or the connection ends. | `%service%`, `%reason%` |

The **Campaign tip** trigger has these settings:

| Setting | What it does | Default |
| --- | --- | --- |
| **Pally page address (last part)** | Only tips for one page. Type the page's slug (the end of its address, like `my-charity`), not its title. | empty (all pages) |
| **Include replayed alerts** | Also run for tips sent again with **Replay Alert**. See [Replay Alert](#replay-alert). | ticked |
| **Minimum amount** / **Maximum amount (0 = no limit)** | Only tips in this range, in dollars. | `0` / `0` |
| **Currencies** | Pally.gg tips are always `USD` in Cuebot. | empty (any) |
| **Include test events** | Also run for **Send test event** and **Test through Pally.gg**. | ticked |

Pally.gg sends amounts in US cents; Cuebot turns them into dollars, so `%amount%` is `5` for a $5 tip. More
variables:

| Variable | What it holds |
| --- | --- |
| `%tipGrossAmount%` | The whole tip, like `%amount%` |
| `%tipNetAmount%` | What you get after Pally.gg's fee |
| `%tipProcessingFee%` | Pally.gg's fee (also `%tipProccessingFee%`, the spelling Streamer.bot uses) |
| `%campaignSlug%` | The page's slug, like `my-charity` |
| `%createdAt%` | When the tip was made |
| `%isEcho%` | True for the sample from **Test through Pally.gg** |

Each tip also shows a **Tip / donation** alert in your [alert box](../overlays/alerts.md), and goes into the activity
feed, the credits and spoken events. Full details: [Pally.gg triggers](../../reference/triggers/pally-gg.md) and the
script functions [pally.*](../../reference/script-functions/pally.md).

## Replay Alert

Pally.gg's activity feed has a **Replay Alert** button. It sends an old tip again, on purpose. Cuebot then:

- runs the **Campaign tip** trigger again, with `%isReplay%` = True;
- plays the alert in the alert box again, since that is what you asked for (other services' late alerts are skipped,
  but this one is not; see [Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)).

Cuebot knows a tip is a replay because it has seen that tip before. It remembers the last 5000 tips it saw, also
after a restart. A tip Cuebot never saw (for example one made while Cuebot was closed) arrives with `%isReplay%` =
False when you replay it.

Want an alert again but not the chat thank-you? Untick **Include replayed alerts** on the **Campaign tip** trigger of
that action. Or add an [**If**](../../reference/sub-actions/logic.md#if) step that checks `%isReplay%`.

## Examples

**Thank every tipper in chat (but not on replays)**

1. Make an action called "Pally thanks".
2. Add the trigger **Pally.gg > Campaign tip** and untick **Include replayed alerts**.
3. Add the sub-action **Send chat message (any platform)** with
   `Thank you %user% for %formattedAmount% to %campaignTitle%! %message%`.
4. Click **Send test event** on the Pally.gg panel to try it.

**One page, one sound**

1. Make an action called "Charity page tip".
2. Add the trigger **Pally.gg > Campaign tip** and type your page's slug into **Pally page address (last part)**.
3. Add a sound sub-action, or an OBS scene change, for tips to that page only.

## On the Pally.gg side

You need a Pally.gg account with a page. As Pally.gg's
[WebSocket guide](https://docs.pally.gg/advanced/websockets.md) describes:

1. Log in to pally.gg and open **Dashboard**.
2. Open **Settings**, then **API Keys**:
   [pally.gg/dashboard/settings/api-keys](https://pally.gg/dashboard/settings/api-keys).
3. Create a new key. Pally.gg suggests one key per program, so name it "Cuebot".
4. Copy the key.

Your page's slug is the last part of its address: `pally.gg/p/<slug>`. The **Replay Alert** button is in your
page's activity feed ([Activity feed](https://docs.pally.gg/features/activity-feed.md)). Pally.gg marks its event feed
as Beta.

## Something wrong?

| You see | What to do |
| --- | --- |
| "Enter your Pally.gg API key first." | Paste the key into **API key**, then click **Connect**. |
| "Pally.gg rejected the API key" | The key is wrong or was deleted on Pally.gg. Make a new one and paste it. Cuebot only retries this slowly. |
| "Connect to Pally.gg first." (after **Test through Pally.gg**) | Click **Connect** first; the test needs a live connection. |
| **Reconnecting** ("no pong from Pally.gg", "connect timed out") | The connection dropped. Cuebot tries again by itself. |
| A **Campaign tip** trigger with a page never runs | Type the page's slug (the end of its address), not its title. Leave it empty to check that tips arrive at all. |
| **Test through Pally.gg** arrives but the action does not run | The sample is for the page `pally`. Empty the trigger's page box while testing, and keep **Include test events** ticked. |
| A tip made while Cuebot was closed never showed up | Pally.gg sends each tip only once, to whoever is connected at that moment. It has no way to send missed tips later. Use **Replay Alert** in Pally.gg if you want to show it. |

!!! warning "Not checked yet"
    Connecting to Pally.gg has not been confirmed with a real account, and no real tip has come in through Cuebot.
    Cuebot was built from Pally.gg's own documentation (its event feed is still marked Beta). Please tell us if it
    does not work. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot opens a websocket (an always-open line) to `events.pally.gg` with your key: the "firehose" channel for all your
pages, or the page's activity feed when you typed a slug. The line itself sends a small keep-alive signal every 30
seconds. On top of that, Cuebot sends the text `ping` after 30 seconds without any message and expects `pong`.
(Pally.gg's guide asks for a `ping` every 60 seconds; while tips keep arriving more often than every 30 seconds,
Cuebot sends no text `ping`.) Pally.gg has no currency field, so Cuebot assumes US dollars. The key is stored locked
in `donations.json` in your [profile folder](../help/your-data.md) and is never written to the log.
