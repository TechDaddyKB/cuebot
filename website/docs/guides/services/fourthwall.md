# Fourthwall

Fourthwall tells Cuebot about shop orders, donations, memberships, stream gifts, thank-yous, products, discount codes
and collections. Each one becomes a trigger, and purchases, donations and new members show up in the activity feed,
spoken events, overlay alerts, credits, top spenders and subathon timers. Example: a viewer buys a hoodie, and Cuebot
plays a merch alert and thanks them in chat.

Fourthwall reaches Cuebot through a relay. Set one up first: see [Webhooks](webhooks.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **Webhooks** › tab **Services** › card **Fourthwall**, and below it the card **Fourthwall
    extras** (the optional Fourthwall API). The address to give Fourthwall is on tab **Relay** › card **Webhook
    URLs**. Or press ++ctrl+k++ and type "fourthwall".

![The Fourthwall card with the webhook secret box](../../assets/screens/card-fourthwall.png)

!!! note "The relay is required"
    Fourthwall only accepts a public `https` web address. A local address, another port than 443 or a tunnel's IP
    address is refused. Use the shared relay or your own.

## Set it up

1. In Cuebot, open **Connect › Webhooks** and click the **Relay** tab.
2. In the **Webhook URLs** card, click **Copy** next to **Fourthwall**.
3. In your Fourthwall admin, create a webhook with that address and copy the shop's webhook secret key (see
   [On the Fourthwall side](#on-the-fourthwall-side)).
4. Back in Cuebot, click the **Services** tab and open the **Fourthwall** card.
5. Paste the key into **Webhook secret**, and make sure the switch in the card's header is **On**.
6. In Fourthwall, click **Send test notification**. The Fourthwall card shows the last delivery, and the event is
   marked as a test (`%isTest%` True).

To try your actions without Fourthwall, pick a kind in the list and click **Send test event**. This makes a pretend
event inside Cuebot only. There is one for every Fourthwall trigger, plus **anonymousDonation**.

!!! tip "Or let Cuebot set up the webhook"
    With the Fourthwall API connected (below), open **Fourthwall extras** and click **Set up webhook**. Cuebot creates
    the webhook for the address on the Relay tab with every event it understands, or adds the ones missing. Fourthwall
    never gives the secret key through the API, so you still copy it by hand (step 3).

## On the Fourthwall side

You need a Fourthwall shop. Setting up the Open API needs the **SUPER ADMIN** role.

**Webhook** ([Fourthwall help: webhooks](https://help.fourthwall.com/manage-my-shop/apps-features-and-integrations/webhooks-for-memberships-and-orders)):

1. In your Fourthwall admin, open **Settings › For developers › Webhooks**.
2. Click **Create webhook**, paste the Cuebot address and tick the events you want.
3. Copy the shop's **webhook secret key**. It is one key for the whole shop.
4. **Send test notification** sends a test message (marked as a test).

Fourthwall signs each message with that key (`X-Fourthwall-Hmac-SHA256`), and Cuebot checks it. Fourthwall wants an
answer within 5 seconds and tries 4 times in all when it gets none; an error answer is not sent again
([retry policies](https://docs.fourthwall.com/webhooks/retry-policies)). The relay answers at once.

**Open API user** (optional; [Fourthwall: authentication](https://docs.fourthwall.com/guides/authentication.md)):

1. In your Fourthwall admin, open **Settings › For developers › Open API**.
2. Create an API user and copy its user name and password.

Fourthwall allows 100 requests every 10 seconds
([rate limits](https://docs.fourthwall.com/guides/rate-limiting.md)); some actions have tighter limits.

## Connect the Fourthwall API (optional)

![The Fourthwall extras card with the API connection buttons](../../assets/screens/card-fourthwall-extras.png)

Webhooks alone work. Connecting the API adds tier names and the member list, your shop's products in the Products
widget, catch-up of missed events, the webhook setup, the streaming status, gift draws, and these steps:
**Create Fourthwall promo code**, **End Fourthwall promo code**, **Show or hide Fourthwall product or collection**,
**Set Fourthwall streaming status**, **Get Fourthwall members**, **Get Fourthwall sales totals**,
**Create Fourthwall members post**, **Get Fourthwall thank-yous waiting**, **Send Fourthwall thank-you video**,
**Create Fourthwall giveaway links**, **Refresh Fourthwall showcase products** and **Catch up on missed Fourthwall
events**.

1. Make an API user (see above).
2. Open **Fourthwall extras** and paste its user name into **API user name** and its password into **API password**.
   They are hidden as dots, stored locked on your computer and never written to the log.
3. Click **Connect**. Cuebot shows your shop, tiers, member count and products.

Cuebot stays far below Fourthwall's limit, and waits and tries again if Fourthwall says it is busy. If Fourthwall
refuses the user name or password, Cuebot stops asking and the card says so.

## Every setting

**Fourthwall card**

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** switch (header) | When off, Fourthwall messages are checked but ignored. | On |
| **Webhook secret** | The shop's webhook secret key. Without it, deliveries are refused. Hidden as dots. | Empty |
| Test kind list + **Send test event** | Makes a pretend Fourthwall event inside Cuebot. | orderPlaced |

**Fourthwall extras card**

| Setting | What it does | Default |
| --- | --- | --- |
| **Hide supporter names on stream** | Shows "A supporter" instead of anyone's name in the feed, speech, alerts and `%user%`. `%fw.username%` keeps the name for private use. | Off |
| **Shop address** | Your shop's address (like `myshop.fourthwall.com`), for the gifts' own pages in `%fw.giftUrls%` (private, see [Stream gifts](#stream-gifts)). Filled in by the API. | Empty |
| **API user name**, **API password** | The Open API user. Hidden as dots. | Empty |
| **Connect** | Reads your shop, tiers, members and products. | — |
| **Sync members** | Reads the member list now (Cuebot also does it every 6 hours). | — |
| **Refresh products** | Reads the products the Products widget shows (also after every product change and every 30 minutes). | — |
| **Set up webhook** | Creates the webhook for the Cuebot address with every event Cuebot handles, or adds the missing ones. | — |
| **Check webhook** | Asks Fourthwall which events the webhook sends. | — |
| **Catch up now** | Asks Fourthwall which events it sent and runs those that never reached Cuebot. | — |
| **Disconnect** | Removes the API user. Webhooks keep working. | — |
| **Catch up every (minutes)** | How often Cuebot checks for missed events. 0 to 240; 0 turns it off. | 10 |
| **Showcase collection** | The collection (the end of its web address) the Products widget shows. Empty shows every public product. | Empty |
| **Tell Fourthwall when I am live on Twitch** | Sets the shop's streaming status when your Twitch stream goes live or offline. Viewers can only buy stream gifts while the shop is streaming. | Off |
| **Run gift draws from Twitch chat with** + command | Cuebot collects gift draw entries from Twitch chat and picks the winners. | Off, `!enter` |
| **Let Cuebot run gift draws** | Shows which platform runs your shop's gift draws, and gives that place to Cuebot after you confirm. | — |

## Triggers and variables

| Trigger | When it runs | Settings |
| --- | --- | --- |
| **Order Placed** | Someone orders from your shop. | **Order kind** (Purchases, Gift redemptions, Samples, Any; default Purchases), amount filters |
| **Order Updated** | An order changes. | **What changed** (Any, STATUS, SHIPPING.ADDRESS, EMAIL), **Order status** (like `SHIPPED, CANCELLED`), Order kind (default Any), Include test events |
| **Donation** | Someone donates. | **Donation status** (Completed, Not completed, Any; default Completed), amount filters |
| **Gift Purchase** | Someone buys stream gifts. | Amount filters |
| **Gift Draw Started**, **Gift Draw Ended** | A stream gift draw starts or ends. | Include test events |
| **Subscription Purchased** | Someone becomes a member. | **Tier name**, amount filters |
| **Subscription Changed** | A member changes tier, or cancels. | **Change** (Any, Cancellations, Not cancellations, Upgrades, Downgrades), Tier name, Include test events |
| **Subscription Expired** | A membership ends. | Include test events |
| **Thank You Sent** | You send a thank-you. | **For** (Any, ORDER, DONATION, GIFT_PURCHASE, MEMBERSHIP_PAYMENT_CHARGE), Include test events |
| **Newsletter Subscribed** | Someone signs up for your newsletter. | Include test events |
| **Product Created**, **Product Updated** | A product is added or changed. | **Only public ones** (on), Include test events |
| **Collection Updated** | A collection changes. | Only public ones (off), Include test events |
| **Promotion Created**, **Promotion Updated** | A discount code is made or changed. | Include test events |
| **Promotion Status Changed** | A discount code goes live, ends, is used up or is archived. | **New status** (Any, Live, Ended, AllUsed, Archived), Include test events |

"Amount filters" are Minimum amount, Maximum amount (0 = no limit), Currencies and Include test events. Every
Fourthwall trigger also has **Skip caught-up events** (off): see [Catch-up](#catch-up). **Include test events** is on
by default; untick it so tests do not run that action. **Tier name** takes names with commas; names need the API
connected (otherwise use the tier id).

Common variables: `%user%`, `%isAnonymous%`, `%fw.username%`, `%amount%`, `%currency%`, `%formattedAmount%`,
`%message%`, `%isTest%`, `%isReplay%` and `%delaySeconds%`. Each trigger adds its own, like `%fw.winners%`,
`%fw.gifts[0].redeemUri%`, `%tier%`, `%direction%` or `%fw.code%`. The full list: [Fourthwall triggers](../../reference/triggers/fourthwall.md)
and [Fourthwall sub-actions](../../reference/sub-actions/fourthwall.md).

## Overlay alerts

Fourthwall reaches the overlay [alert box](../overlays/alerts.md) without an action:

- An order and a stream gift purchase are a **Merch** alert (a gift is marked as a gift).
- A donation is a **Tip** alert once it is completed.
- A new membership is a **Subscriber** alert, with the tier name when the API is connected and the price per
  billing period.

## What counts as money

Only money that really arrived counts:

- **Donations:** Fourthwall also reports donations that were started but never paid (open, abandoned, cancelled or
  failed). Those have amount 0, never show in the feed or alerts, and the **Donation** trigger skips them. Change
  **Donation status** to run for them anyway, for example to log them.
- **Orders:** your own samples orders, and viewers claiming a stream gift or a giveaway link, are orders too. They
  have amount 0 and the **Order Placed** trigger skips them. A claimed gift shows in the feed as "redeemed a gift"
  (the gift itself already counted when it was bought). Pick another **Order kind** to run for them.
- **Redone gift draws:** when a draw is redone, Fourthwall sends the gift purchase again. The second one has amount 0
  and `%fw.isRepeatGift%` True, and shows no feed line or alert. When you start a gift giveaway yourself, Fourthwall
  sends the same message as for a viewer's purchase, so Cuebot counts it as one.
- **Cancelled orders** stay counted in top spenders: Cuebot does not take money back out. **Order Updated** with
  **Order status** `CANCELLED` lets you react to them.

## Supporter names

A supporter may leave their name blank. Cuebot then says "Anonymous", and `%isAnonymous%` is True. Tick **Hide
supporter names on stream** to show "A supporter" for everyone.

Emails (`%fw.email%`) are private: never put them in chat or on screen.

## Memberships

Fourthwall sends **Subscription Changed** when a member picks another tier, and also when they cancel. Use **Change**
on the trigger to run for cancellations only, everything else, upgrades or downgrades. The membership stays active to
the end of the paid period; **Subscription Expired** runs when it ends.

Fourthwall's messages name a tier only by its id. With the API connected, `%tier%` is the tier's name and the tier
filters take names. Cuebot remembers each member's last tier, so `%direction%` says upgrade or downgrade and
`%fw.previousTier%` names the old one.

`%fourthwallMemberCount%` (a global variable) counts active members. The **Goal** widget can count them too: pick
**Fourthwall members (now)**.

## Stream gifts

Fourthwall's stream gifting lets viewers buy merch for other viewers while you are live.

- **Gift Purchase** runs when someone buys gifts.
- **Gift Draw Started** and **Gift Draw Ended** run around a draw. For a chat message after a draw, use
  `%fw.winners%` (the winners' names) and `%fw.gifts[0].redeemUri%` (the shop page where a winner signs in with
  Twitch and claims the gift; it is the same for every winner).

!!! warning "Never post `%fw.giftUrls%`"
    `%fw.giftUrls%`, `%fw.giftUrl%`, `%fw.gifts[0].url%` and the gift ids are private. Each link opens one gift, and
    whoever opens it first can take it, winner or not. If an action of yours posts them, change it to
    `%fw.gifts[0].redeemUri%`.

With the API connected, Cuebot can run the draws for you instead of another bot:

1. A shop has only one place for a platform that runs its gift draws. In **Fourthwall extras**, click **Let Cuebot run
   gift draws**. Cuebot shows who has it now, for example Twitch or StreamElements, and what changes. Click **Yes, let
   Cuebot run them** to go on: the other platform can then no longer run draws for your shop. Do this while you are not
   streaming, because Fourthwall refuses the change while the shop is live. Cuebot never does this by itself.
2. Tick **Run gift draws from Twitch chat with** and type the command (`!enter` by default).
3. Tick **Tell Fourthwall when I am live on Twitch**, so viewers can buy gifts while you stream.

When a draw starts, post the command in chat from the **Gift Draw Started** trigger (`%fw.entryCommand%`). Viewers
type it in Twitch chat until the draw's time is up. Cuebot then picks the winners at random, at most one for each gift
and nobody twice, and tells Fourthwall. When nobody entered, the draw ends without winners. **Gift Draw Ended** follows
with the winners.

If Fourthwall does not answer, Cuebot looks at the draw and sends the same winners again for up to a minute, which is
as long as Fourthwall waits. If that fails, the card says that the draw was not finished: look at it in Fourthwall
before you redo it. Keep Cuebot open during a draw, and your computer's clock right.

## Catch-up

A message can get lost: Cuebot was closed while the shared relay was on, the relay was down, or the secret was wrong
for a while. With the API connected, Cuebot asks Fourthwall every **Catch up every** minutes which events it sent, and
runs the ones that never reached it. It only uses events of its own webhook, so click **Check webhook** or **Set up
webhook** once if the card says that it does not know which one that is. Caught-up events are marked `%isReplay%`. Tick **Skip caught-up events** on a trigger to keep,
for example, a late alert off the screen; the money still counts, and the alert box does not pop them up (see
[Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)). Catch-up only looks at events after you first
connected, and at most 24 hours back.

## Products widget

Set the **Products** widget's **Products** option to **My Fourthwall shop**. It then shows your public products with
their pictures and prices, and "Sold out" where they are. To show only some, put a collection's short name (the end
of its web address) in **Showcase collection**.

## Ideas

- **First 10 chatters get 20% off:** **Create Fourthwall promo code** with Max uses 10, then send `%fw.code%` in
  chat. **Promotion Status Changed** with **New status** `AllUsed` can announce that it is gone.
- **Flash drop:** **Show or hide Fourthwall product or collection** when a channel point reward is redeemed, and again
  (unticked) a few minutes later.
- **"I'm live" for members:** **Create Fourthwall members post** on Twitch **Stream online**.
- **Merch goal that survives a restart:** **Get Fourthwall sales totals** for today, then set your goal from
  `%fourthwallTotal%`.
- **Thank-you clips:** **Get Fourthwall thank-yous waiting**, save an OBS replay, then **Send Fourthwall thank-you
  video** with the file.

## Something wrong?

Look at the **Last delivery** line on the Fourthwall card, or **Recent deliveries** on the **Relay** tab.

| You see | What to do |
| --- | --- |
| Fourthwall refuses the address | Use the address from **Webhook URLs**: Fourthwall only takes public `https` addresses on port 443. |
| **NotConfigured**: "Enter the Fourthwall webhook secret in Cuebot to accept Fourthwall webhooks." | Paste the shop's webhook secret key into the Fourthwall card. **Set up webhook** does not copy it for you. |
| **Rejected**: "The Fourthwall webhook secret did not match; the delivery was dropped." | The key is wrong. Copy it again from **Settings › For developers › Webhooks**. |
| **Ignored**: "Fourthwall is switched off." | Switch the Fourthwall card **On**. |
| A donation did not run the Donation trigger | It was not completed (amount 0). Set **Donation status** to **Any** to see those. |
| A sample order or claimed gift did not run Order Placed | Set **Order kind** to **Samples**, **Gift redemptions** or **Any**. |
| The card says another platform runs the gift draws | Click **Let Cuebot run gift draws**, or untick **Run gift draws from Twitch chat with**. |
| The card says the last gift draw was not finished | The reason follows it. Look at the draw in your Fourthwall admin and redo it there if it has no winners. |
| "Cannot catch up: Cuebot does not know which Fourthwall webhook is its own." | Click **Check webhook**, or **Set up webhook** if there is none for Cuebot. |
| Events made while Cuebot was closed are missing | Connect the API: catch-up runs them (up to 24 hours back). |

## Not checked with a real shop yet

Everything here was tested against Fourthwall's published examples, not a real shop. These details can only be
confirmed live: whether Fourthwall really sends unpaid donations, the exact shape of **Product Updated**, whether a
blank name arrives empty, the order kinds of samples and claimed gifts, the gift draw flow (entries, winners and **Let
Cuebot run gift draws**), and ending the streaming status. See [What's experimental](../help/experimental.md).
