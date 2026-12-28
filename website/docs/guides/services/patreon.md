# Patreon

Patreon tells Cuebot when someone joins, pledges, changes or stops their pledge, and when you publish a post. Each one
becomes a trigger, and new patrons show up in the activity feed, spoken events, alerts, credits, top spenders and
subathon timers. Example: a new Gold patron joins, and Cuebot shows a Subscriber alert and thanks them in chat.

Patreon reaches Cuebot through a relay. Set one up first: see [Webhooks](webhooks.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **Webhooks** › tab **Services** › card **Patreon**, and below it the card **Patreon
    extras** (the optional Patreon API). The address to give Patreon is on tab **Relay** › card **Webhook URLs**. Or
    press ++ctrl+k++ and type "patreon".

![The Patreon card with the webhook secret box](../../assets/screens/card-patreon.png)

## Set it up

1. In Cuebot, open **Connect › Webhooks** and click the **Relay** tab.
2. In the **Webhook URLs** card, click **Copy** next to **Patreon**.
3. On Patreon, add a webhook with that address and copy its secret (see
   [On the Patreon side](#on-the-patreon-side)).
4. Back in Cuebot, click the **Services** tab and open the **Patreon** card.
5. Paste the secret into **Webhook secret**, and make sure the switch in the card's header is **On**.
6. On Patreon, send a test from the webhook page. The Patreon card shows the last delivery.

To try your actions without Patreon, pick a kind in the list (**pledgeCreated**, **pledgeUpdated**, **pledgeDeleted**,
**followCreated**, **followDeleted**, **postPublished**, **postUpdated** or **postDeleted**) and click **Send test
event**. This makes a pretend event inside Cuebot only.

!!! tip "Or let Cuebot make the webhook"
    With the Patreon API connected (below), open **Patreon extras** and click **Create webhook**. Cuebot creates the
    webhook for the address on the Relay tab, with every member, pledge and post event, and saves its secret for you.

## On the Patreon side

You need a Patreon creator account with a campaign.

1. Open Patreon's webhook page in the Patreon Platform Portal:
   [patreon.com/portal/registration/register-webhooks](https://www.patreon.com/portal/registration/register-webhooks).
2. Add a webhook and paste the Cuebot address.
3. Tick the `members:*` and `members:pledge:*` events (and `posts:*` if you want post triggers). Do **not** rely on the
   old `pledges:*` events: Patreon retired API v1 on 2026-10-07 (creators with an extension keep them until
   2027-01-20), and Cuebot ignores them.
4. Copy the webhook's **secret**.
5. To check it, click **Send test** next to an event on the same page.

Patreon's docs: [Webhooks](https://docs.patreon.com/#webhooks). Patreon signs each message with your secret
(`X-Patreon-Signature`), and Cuebot checks it.

If the address stops working, Patreon retries (after about 30 seconds, 5 and 15 minutes, 1 and 3 hours, 1 day and 1
week) and then **pauses** the webhook. Resuming it sends everything held back at once. See
[When the relay stops working](#when-the-relay-stops-working).

## Connect the Patreon API (optional)

![The Patreon extras card](../../assets/screens/card-patreon-extras.png)

Webhooks alone work. Connecting the API adds your campaign's currency, your tier list, the patron count, the whole
member list (so patron perks survive messages that were missed), upgrade/downgrade detection and the webhook's health.

1. Open [patreon.com/portal/registration/register-clients](https://www.patreon.com/portal/registration/register-clients)
   and create a client for yourself. Any name works.
2. Copy its **Client ID**, **Client Secret**, **Creator's Access Token** and **Creator's Refresh Token** into the
   boxes of the same names on **Patreon extras**. They are hidden as dots, stored locked on your computer and never
   written to the log.
3. Click **Connect**. Cuebot shows your campaign, tiers, patron count and currency.

Cuebot reads the member list again every 6 hours (or click **Sync members**). When the access token runs out, Cuebot
gets a new one with the refresh token. If Patreon refuses both, Cuebot stops asking and the card says so: paste new
tokens and click **Connect**. Patreon's docs: [Clients and API keys](https://docs.patreon.com/#clients-and-api-keys).

## Every setting

**Patreon card**

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** switch (header) | When off, Patreon messages are checked but ignored. | On |
| **Webhook secret** | The webhook's secret from Patreon. Without it, deliveries are refused. Hidden as dots. | Empty |
| Test kind list + **Send test event** | Makes a pretend Patreon event inside Cuebot. | pledgeCreated |

**Patreon extras card**

| Setting | What it does | Default |
| --- | --- | --- |
| **Client ID**, **Client Secret** | Your Patreon client's id and secret. Needed to renew the access token. | Empty |
| **Creator's Access Token**, **Creator's Refresh Token** | The client's tokens. Hidden as dots. | Empty |
| **Connect** | Reads your campaign, tiers and member list. | — |
| **Sync members** | Reads the member list now (Cuebot also does it every 6 hours). | — |
| **Create webhook** | Creates the Patreon webhook for the Cuebot address on the Relay tab, with every event, and saves its secret. | — |
| **Check webhook** | Asks Patreon whether the webhook Cuebot created works or is paused. | — |
| **Resume webhook** | Shown when Patreon paused the webhook. Un-pauses it; the backlog then arrives, old pledges marked stale. | — |
| **Disconnect** | Removes the tokens. Webhooks keep working. | — |
| **Currency when unknown** | Your campaign's currency, used when neither the message nor the API names it. | Empty (unknown) |
| **Stale after (hours)** | A new pledge that started and was charged longer ago than this is marked stale. 0 to 720; 0 turns it off. | 6 |
| **Tag linked viewers as patrons** | Sets user variables for patrons who linked Twitch or YouTube on Patreon. | On |

## Triggers and variables

| Trigger | When it runs | Settings |
| --- | --- | --- |
| **Follow Created** | Someone joins as a free member, or gets a gifted membership or free trial. | Include test events, Skip stale deliveries |
| **Follow Deleted** | Someone leaves completely, free or paying. | Include test events, Skip stale deliveries |
| **Pledge Created** | A new paying pledge. | Tier, Minimum amount, Maximum amount (0 = no limit), Currencies, Include test events, Skip stale deliveries |
| **Pledge Updated** | A patron changes their pledge. | Tier, **Change** (Any change, Upgrades only, Downgrades only), plus the Pledge Created settings |
| **Pledge Deleted** | A patron stops their pledge. | Include test events, Skip stale deliveries |
| **Member Updated** | Anything about a member changes. | Include test events, Skip stale deliveries |
| **Post Published**, **Post Updated**, **Post Deleted** | You publish, change or delete a post. | Include test events, Skip stale deliveries |

**Include test events** is on by default: untick it so tests do not run that action. **Skip stale deliveries** is on by
default and is on every Patreon trigger, but only a new pledge (**Pledge Created**) is ever marked stale, so on the
other triggers it changes nothing.

Member triggers give `%user%`, `%amount%` (per month), `%currency%`, `%formattedAmount%`, `%chargeAmount%`,
`%formattedCharge%`, `%pledgeCadence%`, `%lifetimeSupport%`, `%tier%`, `%tiers%`, `%patronStatus%`, `%isFreeTrial%`,
`%isGifted%`, `%isAnonymous%`, `%privateName%`, `%avatarUrl%`, `%profileUrl%`, `%isStale%`, `%ageHours%`, the campaign
totals and `%isTest%`. **Pledge Updated** adds `%direction%`, `%previousAmount%` and `%previousTier%`. Posts give
`%title%`, `%url%`, `%isPaid%`, `%isPublic%` and (with the API) `%tierNames%`.

All triggers, variables and steps: [Patreon triggers](../../reference/triggers/patreon.md) and
[Patreon sub-actions](../../reference/sub-actions/patreon.md).

## Money and currency

- `%amount%` is the pledge **per month**. A yearly pledge of $60 is `%amount%` 5. The real charge is in
  `%chargeAmount%` and `%formattedCharge%`, and `%pledgeCadence%` is 12 for yearly. The **Minimum amount** filter, the
  feed, top spenders and subathon timers all use the monthly value.
- `%currency%` is your campaign's currency. Cuebot reads it from the message, or from the API when connected. Until it
  knows, type it into **Currency when unknown**. While it is unknown, the **Currencies** filter lets every pledge
  through.

## Free members, gifts and trials

Patreon replaced "following" with free membership. The **Follow Created** trigger (Streamer.bot's name) runs when
someone joins as a free member, and for a gifted membership or a free trial (`%isGifted%`, `%isFreeTrial%`). Gifted
memberships send no "pledge created". The feed says "joined your Patreon as a free member".

Patreon may send "member created" twice for the same person. Cuebot runs the trigger once.

## Upgrades and downgrades

**Pledge Updated** has a **Change** setting: **Any change**, **Upgrades only** or **Downgrades only**. `%direction%`
is `upgrade`, `downgrade` or `same`, with `%previousAmount%` and `%previousTier%`. With the API connected, Cuebot reads
them from the patron's pledge history; otherwise it compares with the member list it keeps (empty if it has never seen
the patron before).

## Tiers

The **Tier** box on **Pledge Created** and **Pledge Updated** suggests your tiers once the API is connected, like
`Gold #1234567`. A picked tier is matched by its number, so renaming it on Patreon keeps your trigger working. You can
also type names with commas, like `Gold, Silver`. A tier title that itself has a comma works when it is the only one.

## Patrons who hide their identity

A patron can hide their identity on Patreon. Then `%user%` is "An anonymous patron", `%isAnonymous%` is True and
`%avatarUrl%` is empty. Their name is only in `%privateName%`: never put that on stream. Give overlays a fallback
picture for an empty `%avatarUrl%`.

## Overlay alerts

Patreon reaches the overlay [alert box](../overlays/alerts.md) without an action:

- A new paying patron (**Pledge Created**) is a **Subscriber** alert. `{name}` is the patron, the tier name and the
  monthly price come along (`tierName`, `price`, `currency`). Patreon sends both "member created" and "pledge created"
  for a new patron; only the pledge is an alert, so a join pops up once.
- An **upgrade** to a higher pledge is a **Subscriber** alert too, with `upgrade: true`, `previousTier` and
  `previousAmount` for a variation of its own. Patreon sends no message for monthly renewals, so there is no "resub";
  a downgrade is no alert.
- A free member joining (and a gifted membership or free trial) is a **Follow** alert.
- A patron who hides their identity shows as "An anonymous patron" with no picture; their real name is never sent.

Try them with **Emulate › Patreon** in the alert box's editor.

## Patron perks in chat

When a patron linked Twitch or YouTube on Patreon, Cuebot tags that viewer with user variables: `isPatron`,
`patreonTier`, `patreonStatus`, `patreonAmount` and `patreonSince`. Use them in conditions, like "if the user variable
isPatron is True". Or add **Get Patreon patron** to a chat command: it fills `%isPatron%`, `%patreonTier%` and more
for the chatter. Untick **Tag linked viewers as patrons** to turn the user variables off.

The member list (and so the tagging) is complete only with the API connected. Without it, Cuebot knows only the
patrons it got a message about.

## Totals and goals

`%patreonPatronCount%`, `%patreonPaidCount%` (patrons paying now) and `%patreonMonthly%` (their pledges per month
added up) are global variables, updated with every message and sync. **Get Patreon campaign totals** puts them in an
action. The **Goal** widget can count **Patreon paying patrons** or **Patreon monthly pledges**, with the target set
in the widget (Patreon's own goals no longer work for apps).

## When the relay stops working

If the address Patreon sends to stops working (the relay is down, or you changed or deleted your own relay's route),
Patreon retries for up to a week, then **pauses** the webhook. When you resume it, Patreon sends everything it held back
at once. So that this does not set off a pile of old alerts mid-stream:

- A new pledge that started and was charged longer ago than **Stale after (hours)** is marked `%isStale%`, and
  **Skip stale deliveries** (ticked by default) skips it. Stale pledges still count in the member list and totals, and
  the alert box does not pop them up (see [Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)).
- With the API connected and a webhook Cuebot created, **Check webhook** shows whether Patreon paused it, and **Resume
  webhook** un-pauses it. Patreon's API only lists webhooks that your own client made, so a webhook made by hand on
  the portal cannot be checked from Cuebot: resume it on the
  [webhook page](https://www.patreon.com/portal/registration/register-webhooks).

## Something wrong?

Look at the **Last delivery** line on the Patreon card, or **Recent deliveries** on the **Relay** tab.

| You see | What to do |
| --- | --- |
| "No deliveries received yet" after Patreon's test | Check that a relay is on and that the address on Patreon is exactly the one from **Copy**. Cuebot must be running: the shared relay drops messages while it is closed. |
| **NotConfigured**: "Enter the Patreon webhook secret in Cuebot to accept Patreon webhooks." | Paste the webhook's secret into the Patreon card, or click **Create webhook** on Patreon extras. |
| **Rejected**: "The Patreon webhook secret did not match; the delivery was dropped." | The secret is wrong or belongs to another webhook. Copy it again. |
| **Ignored**: "Patreon is switched off." | Switch the Patreon card **On**. |
| **Ignored**: "Nothing to do for this event type." | Patreon sent an event Cuebot does not use, such as the old `pledges:*` events. Tick `members:pledge:*` instead. |
| **Ignored**: "Duplicate delivery (already handled)." | Patreon sends the same test again when you click **Send test** twice. The first one arrived, so all is well. |
| A pile of old pledges arrived at once and no alerts showed | The webhook was paused and resumed: those are stale. That is on purpose. |
| Upgrades are reported as "same" | Without the API, Cuebot only knows patrons it saw before. Connect the API. |
| The card says Patreon refused the tokens | Make new tokens on the register-clients page, paste them and click **Connect**. |

## What is not checked yet

No real Patreon message has reached Cuebot yet; everything was built from Patreon's documentation and example
messages. These need a real campaign to confirm:

- whether webhook messages name the campaign's currency;
- whether a free trial also sends a "pledge created";
- the amounts Patreon sends for a yearly pledge and for a cancelled one;
- which fields are empty when a patron hides their identity;
- how far apart a repeated "member created" arrives;
- how long a creator's access token lasts.

See [What's experimental](../help/experimental.md).
