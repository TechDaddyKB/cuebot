# Webhooks

Ko-fi, Patreon, Throne, Fourthwall, Shopify, Buy Me a Coffee and Kick can tell Cuebot about tips, memberships, gifts and
orders, and each one becomes a trigger. Example: someone tips $5 on Ko-fi, and Cuebot thanks them in chat and shows an alert. This
page explains how those messages reach Cuebot, and links to each service's own page. For Streamlabs, StreamElements and
the other tip sites, see [Tips and donations](tips-and-donations.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **Webhooks**. The page has two tabs: **Services** and **Relay**. Or press ++ctrl+k++ and type
    "webhook".

![Connect > Webhooks, tab Services: one card per service, each with an On/Off switch](../../assets/shots/webhooks/connect-webhooks.png)

Some services do not "call" Cuebot directly. Instead they send a **webhook**: a small message to a web address. Your
computer has no public web address, so these services need a helper in between, called a **relay**. You can use
Cuebot's shared relay, which needs no setup, or set up your own.

- Tab **Services**: one card per service (**Ko-fi**, **Patreon**, **Fourthwall**, **Shopify**, **Throne**, **Buy Me a
  Coffee**), each with an **On/Off** switch in its header. Below them: **Ko-fi extras**, **Patreon extras**, **Fourthwall extras**,
  **Shopify extras**, **IFTTT key**, **Custom webhooks** (for IFTTT, Zapier and your own scripts) and **Last events**.
- Tab **Relay**: **The easy way: Cuebot's shared relay**, **Or your own relay**, **Webhook URLs** (the address to give
  each service) and **Recent deliveries**.

## What you enter for each service

| Service | What it sends | What you enter in Cuebot | Page |
| --- | --- | --- | --- |
| **Ko-fi** | Donations, memberships, commissions, shop orders | The **Verification token** | [Ko-fi](ko-fi.md) |
| **Patreon** | New, changed and ended memberships, posts | The **Webhook secret** (or connect the Patreon API) | [Patreon](patreon.md) |
| **Fourthwall** | Donations, orders, memberships, stream gifts | The **Webhook secret** (the shop's webhook secret key) | [Fourthwall](fourthwall.md) |
| **Shopify** | Paid orders, cancellations, refunds, stock changes | The **Webhook signing key** | [Shopify](shopify.md) |
| **Throne** | Wishlist gifts, contributions, crowdfunded gifts | Nothing (an optional URL token) | [Throne](throne.md) |
| **Buy Me a Coffee** | Donations, shop orders, commissions, wishlist payments, memberships | The **Signing secret** | [Buy Me a Coffee](buy-me-a-coffee.md) |
| **Kick** | Kick events, when you use your own Kick developer app | Set up on the Kick page | [Kick](../platforms/kick.md) |
| **Custom webhook** | Anything another program sends | A hook name (Cuebot makes the token) | [Custom webhooks](custom-webhooks.md) |

## Set it up: the shared relay (the easy way)

1. Open **Connect › Webhooks** and click the **Relay** tab.
2. Open the card **The easy way: Cuebot's shared relay** and tick **Use the shared relay**. The line under it says
   whether it is connected.
3. Open the card **Webhook URLs**. Click **Copy** next to a service.
4. Paste that address into the service's webhook settings (each service's page says where).
5. Click the **Services** tab, open the service's card, paste its secret and leave the switch **On**.

![Connect > Webhooks, tab Relay, with the shared relay card and your own relay card](../../assets/shots/webhooks/connect-webhooks-relay.png)

![The Webhook URLs card: one address and a Copy button per service, Kick included](../../assets/shots/webhooks/card-webhooks-webhook-urls.png)

Until a relay is on, each address box says "Turn on the shared relay, or enter your own relay's URL and route secret".
While both relays are set, the **Webhook URLs** card shows the **shared** relay's addresses.

The shared relay passes each message straight to your Cuebot, locked so that only your Cuebot can read it. It keeps
nothing:

- A message that arrives while Cuebot is closed is **dropped**, so you never get a flood of old alerts at the start of
  a stream. If you want missed messages delivered later, use your own relay.
- It always answers "OK" (200) to the service, whatever happens. So the service never sees a failure and never sends
  the message again.
- It passes on at most **300 messages a minute** (plus a daily data limit) and at most **1 MB** per message. Anything
  above that is dropped without a word.

!!! warning "Dropped means gone for Ko-fi and Throne"
    Ko-fi and Throne do not send a message again, and have no way to look it up later. A Ko-fi payment or a Throne gift
    made while Cuebot is closed is missing from your totals, goals, subathon timers and credits for good. Your own relay
    keeps it for 24 hours instead. Fourthwall and Shopify can catch up when their API is connected (see their pages).

## Or: your own relay

Your own relay is a tiny program that runs on **your own free Cloudflare account**. The services send their messages to
the relay, and Cuebot picks them up from there. While Cuebot is closed, the relay keeps them (up to 500 messages, for
at most 24 hours) and hands them over when Cuebot comes back.

!!! note "This part is a bit technical"
    You need the Cuebot source folder from GitHub, **Node.js 20 or newer** and a free Cloudflare account. If that sounds
    like too much, use the shared relay.

1. From the Cuebot source folder, run `services/relay/setup.ps1` (Windows) or `services/relay/setup.sh` (Linux or
   macOS). It asks you to sign in to Cloudflare in your browser.
2. At the end it shows three values. In Cuebot, open **Connect › Webhooks**, tab **Relay**, card **Or your own relay**.
3. Type them into **Relay URL**, **Connect token** and **Route secret**. After saving, the two secrets show as
   "Saved connect token: ••••••••abcd" (the last four letters).
4. If **Use the shared relay** is ticked and you want only your own, untick it.
5. Click **Connect**. This also ticks **Use the webhook relay** for you. The status line says **Connected**.
6. Open **Webhook URLs**, click **Copy** next to each service and paste the address into that service.

The full steps are in the
[relay instructions](https://github.com/TechDaddyKB/cuebot/blob/main/services/relay/README.md). Your own relay's
addresses look like `https://<your relay>/hook/<route secret>/<service>`.

Running the script again (for example after updating Cuebot) keeps the same addresses. `setup.ps1 -Rotate` or
`setup.sh --rotate` makes new values: then **every** service address changes, and you must paste the new ones into
every service.

Unlike the shared relay, your own relay answers **404** when the route secret in the address is wrong. That is why
Shopify deletes a webhook after a route-secret change: see [Shopify](shopify.md).

## Every setting

| Setting | Where | What it does | Default |
| --- | --- | --- | --- |
| **Use the shared relay** | Relay › The easy way: Cuebot's shared relay | Receives webhooks through Cuebot's shared relay. The addresses in Webhook URLs change to the shared ones. | Off |
| **Relay URL** | Relay › Or your own relay | Your relay's web address, shown by the setup script. | Empty |
| **Connect token** | Relay › Or your own relay | The secret that lets Cuebot collect messages from your relay. Hidden as dots. | Empty |
| **Route secret** | Relay › Or your own relay | The secret built into every webhook address. Hidden as dots. | Empty |
| **Use the webhook relay** | Relay › Or your own relay | Collects messages from your own relay. **Connect** ticks it. | Off |
| **Connect automatically on startup** | Relay › Or your own relay | Connects to your relay as soon as Cuebot starts. | On |
| **On / Off** switch | Services › each service card's header | When off, the service's messages are still checked but then ignored. | On |
| Secret box | Services › each service card | The service's secret, so Cuebot can check messages are real. See each service's page. | Empty |
| **Send test event** | Services › each service card | Makes a pretend event of the kind picked in the list next to it, inside Cuebot only. | — |
| **IFTTT key** | Services › IFTTT key | Your IFTTT Webhooks key, for *sending* to IFTTT. Every IFTTT step with an empty key box uses it. See [IFTTT](ifttt.md). | Empty |

## See what arrived

Each service card shows its last delivery ("Last delivery 20:15:02: Handled ..."). The **Relay** tab's **Recent
deliveries** card lists everything that came in since Cuebot started, newest first, with what happened to it. The
**Last events** card on the **Services** tab lists the events (real and test) that reached your triggers.

![The Recent deliveries card, empty: "Nothing received since Cuebot started."](../../assets/shots/webhooks/card-webhooks-recent-deliveries.png)

| Result | Meaning |
| --- | --- |
| **Handled** | Checked and turned into triggers. |
| **Ignored** | Checked, but nothing to do: the service is switched off, a duplicate, or a kind of message Cuebot does not use. |
| **Rejected** | The secret or signature did not match. Probably not from the service, so it was thrown away. |
| **NotConfigured** | No secret entered yet in Cuebot, so the message could not be checked. (Throne needs none.) |
| **Failed** | The message could not be read. |

Going the other way, Cuebot can also *send* to a web service: see [IFTTT](ifttt.md), and the Discord **Basic
webhook** step in [Discord bot](discord-bot.md).

## Something wrong?

| Problem | What to do |
| --- | --- |
| The address boxes say "Turn on the shared relay, or enter your own relay's URL and route secret" | No relay is on yet. Tick **Use the shared relay**, or fill in your own relay and click **Connect**. |
| "No deliveries received yet" after the service's test | Check that the address in the service is exactly the one from **Copy**, and that Cuebot was running. The shared relay drops messages while Cuebot is closed. |
| **NotConfigured** | Paste the service's secret into its card on the **Services** tab. |
| **Rejected** | The secret in Cuebot is wrong or old. Copy it again from the service. |
| Shopify or Patreon stopped sending after you changed your own relay | You rotated the route secret or deleted the relay. Paste the new addresses into every service straight away: Shopify deletes a failing webhook, Patreon pauses it. |
| `setup.sh` says "Node.js 20 or newer is required" | Install Node.js 20 or newer from nodejs.org and run the script again. |
| Many messages at once go missing | The shared relay passes on at most 300 messages a minute. For a big event, use your own relay. |

!!! warning "Treat webhook addresses like passwords"
    Anyone who knows one could send fake messages. Cuebot checks every message with the service's secret (for Throne,
    with Throne's signature) and throws fakes away, but keep the addresses private anyway, and never show them on
    stream.

!!! warning "Partly checked"
    The test buttons of Ko-fi, Patreon and Throne were tried for real, through the shared relay, and reached Cuebot.
    Fourthwall and Shopify were only checked with their documented example messages. No real payment, pledge, gift or
    order has come in yet. See
    [What's experimental](../help/experimental.md).
