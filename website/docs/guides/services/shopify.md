# Shopify

Shopify tells Cuebot about orders in your store: paid, created, cancelled and refunded orders, and stock running low.
Each one becomes a trigger. Paid orders show up in the activity feed, spoken events, merch alerts and top spenders,
and Cuebot keeps a merch counter and goal for the stream. Example: a viewer buys a tee during your stream, and Cuebot
plays a merch alert and moves your "20 shirts" goal bar.

Shopify reaches Cuebot through a relay. Set one up first: see [Webhooks](webhooks.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **Webhooks** › tab **Services** › card **Shopify**, and below it the card **Shopify
    extras**. The address to give Shopify is on tab **Relay** › card **Webhook URLs**. Or press ++ctrl+k++ and type
    "shopify".

![The Shopify card with the signing key box](../../assets/screens/card-shopify.png)

## Set it up

1. In Cuebot, open **Connect › Webhooks** and click the **Relay** tab.
2. In the **Webhook URLs** card, click **Copy** next to **Shopify**.
3. In the Shopify admin, create the webhooks with that address and copy the signing key (see
   [On the Shopify side](#on-the-shopify-side)).
4. Back in Cuebot, click the **Services** tab and open the **Shopify** card.
5. Paste the key into **Webhook signing key**, and make sure the switch in the card's header is **On**.
6. In Shopify, send a test (⋯ next to the webhook › **Send test**). The card shows the last delivery with its API
   version.

To try your actions without Shopify, pick a kind in the list (**orderPaid**, **orderCreated**, **orderCancelled**,
**refundCreated**, **lowStock**, **soldOut** or **restocked**) and click **Send test event**. This makes a pretend event
inside Cuebot only.

## On the Shopify side

You need a Shopify store and access to its admin settings.
Shopify's help: [Webhooks](https://help.shopify.com/en/manual/fulfillment/setup/notifications/webhooks).

1. In the Shopify admin, open **Settings › Notifications**, then **Webhooks**.
2. Click **Create webhook**.
3. Pick the **Event** **Order payment**, the **Format** **JSON** (not XML), paste the Cuebot address as the **URL**, and
   pick the newest **Webhook API version** (the Shopify card in Cuebot names it, for example 2026-10). Save.
4. Do the same for the other events you want (same address, format and version):
    - **Order cancellation** and **Refund create**: take cancelled and refunded orders back off the merch counter and
      goal.
    - **Inventory level update**: Low Stock, Sold Out and Restocked.
    - **Product update**: refreshes the Products widget straight away (needs the API, below).
    - **Order creation** is optional. It also runs for orders that are never paid (bank deposit, cash on delivery,
      cancelled), so someone could set off an alert without paying. Celebrate on **Order Paid**.
5. Below the webhook list, Shopify shows "Your webhooks are signed with ..." and the key. It is one key for the whole
   store: copy it.
6. To test, click **⋯** next to a webhook and choose **Send test**.

Shopify signs each message with that key (`X-Shopify-Hmac-Sha256`), and Cuebot checks it. Shopify wants an answer within
5 seconds and retries a failing delivery 8 times over 4 hours
([Shopify: HTTPS delivery](https://shopify.dev/docs/apps/build/webhooks/subscribe/https)).

!!! note "Signing key or client secret?"
    Webhooks you create in the admin are signed with the store's key from step 5. Only a webhook that an app created
    itself (an existing custom app, or a Dev Dashboard app) is signed with that app's client secret instead. New custom
    apps can no longer be made in the Shopify admin (since 1 January 2026).

!!! warning "Shopify deletes a webhook that keeps failing"
    If the address stops working, Shopify retries for a few hours and then **deletes the webhook**, without an email
    (only app-made webhooks get one). This happens when you change your own relay's route secret, or delete the relay:
    your own relay then answers "not found". Update the address in Shopify straight away after such a change. If no
    Shopify delivery arrives for a week, **Shopify extras** says so: check the webhook is still there.

## Connect the Shopify API (optional)

![The Shopify extras card](../../assets/screens/card-shopify-extras.png)

Webhooks alone work. Connecting the Admin API adds names in stock alerts, your products in the Products widget, sales
totals from Shopify, catch-up of paid orders that never arrived, and the steps **Get Shopify sales totals**, **Get
Shopify products**, **Refresh Shopify products** and **Catch up on Shopify orders**.

1. In the Shopify [Dev Dashboard](https://dev.shopify.com/dashboard/), create an app with the scopes `read_orders`,
   `read_products` and `read_inventory`. The app and the store must be in the same Shopify organization, or Cuebot
   cannot get a token with them.
2. Ask for the buyers' names, or Shopify keeps orders or their names from Cuebot. In the Dev Dashboard click **Apps**,
   open your app, then **Settings** and **Access requests**. Find **Protected customer data access** and click
   **Manage**. Select the customer data you need, with **Name**, and click **Request access**. For an app for your own
   store Shopify gives it right away; if it says **Included by default**, there is nothing to do.
3. Install the app on your store.
4. Open **Shopify extras**, type the store's address (`your-store.myshopify.com`) and paste the app's **Client id** and
   **Client secret**. Already have an older custom app with an Admin API access token (`shpat_...`)? Paste that into
   **Or: Admin API access token (shpat_…)** instead.
5. Click **Connect**. Cuebot shows your store and products.

An older custom app made in the Shopify admin gets buyers' names only on Shopify plans that include them. Without the
names, the orders Cuebot reads itself (catch-up) say "Someone"; the webhooks are not changed by this.

Cuebot gets a token with the client id and secret (it lasts 24 hours and Cuebot renews it) and only reads. The secret
and tokens are hidden as dots, stored with your other secrets and never written to the log. If Shopify refuses them,
Cuebot stops asking and the card says so. When Shopify is busy, Cuebot waits and tries again.
Shopify's changelog: [custom apps in the admin](https://shopify.dev/changelog/legacy-custom-apps-can-t-be-created-after-january-1-2026).

## Every setting

**Shopify card**

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** switch (header) | When off, Shopify messages are checked but ignored. | On |
| **Webhook signing key** | The store's key from "Your webhooks are signed with ...". Without it, deliveries are refused. Hidden as dots. | Empty |
| Test kind list + **Send test event** | Makes a pretend Shopify event inside Cuebot. | orderPaid |

**Shopify extras card**

| Setting | What it does | Default |
| --- | --- | --- |
| **Buyer's name on stream** | What `%user%` (feed, speech, alerts) shows: **First name**, **Full name** or **Someone**. | First name |
| **Stream message from** | Where `%message%` comes from: **None**, **Cart attribute** or **Order note**. | None |
| Cart attribute name (next to it) | The cart attribute's name, for **Cart attribute**. | Stream message |
| **Keep buyers' contact details out of actions and WebSocket clients** | Removes email, phone, addresses, IP address, browser details, the order note and order-status links from the `%shopify.*%` variables, `%_json%` and Cuebot's Streamer.bot-compatible WebSocket server. | On |
| **Goal title** | The merch goal's name, for the Goal widget and `%shopifyGoalTitle%`. | Merch goal |
| **Target** | The goal's target (items or money). 0 means no goal. | 0 |
| **Measure** | Count **Items sold** or **Revenue**. | Items sold |
| **Reset counter** | Starts the merch counter and goal again from zero. | — |
| **Start the counter again when a stream goes live** | When any connected platform goes live, the counter starts from zero. | On |
| **Low stock at** | **Low Stock** runs when an item's stock (all locations) falls to this many or fewer. 0 to 10000; 0 = only Sold Out. | 5 |
| Store address | Your `your-store.myshopify.com` address. | Empty |
| **Client id**, **Client secret** | Your Dev Dashboard app's id and secret. | Empty |
| **Or: Admin API access token (shpat_…)** | Only if you already have a custom app with a token. | Empty |
| **Connect** | Gets a token and reads your store and its products. | — |
| **Refresh products** | Reads the products again (also after a Product update webhook and every 30 minutes). | — |
| **Catch up now** | Asks Shopify for recent paid orders and runs **Order Paid** for those that never arrived. | — |
| **Disconnect** | Removes the app details. Webhooks keep working. | — |
| **Catch up every (minutes)** | How often Cuebot looks for missed paid orders. 0 to 240; 0 turns it off. | 10 |

## Triggers and variables

| Trigger | When it runs | Settings |
| --- | --- | --- |
| **Order Paid** | An order is paid. Use this one to celebrate. | Product name contains, SKU, Discount code, **Skip caught-up orders**, amount filters |
| **Order Created** | An order is made, paid or not. | Product name contains, SKU, Discount code, **Payment status** (like `paid, pending`), amount filters |
| **Order Cancelled** | An order is cancelled. | Product name contains, SKU, Discount code, amount filters |
| **Refund Created** | You refund an order. | Product name contains, SKU, Discount code, amount filters |
| **Low Stock** | An item falls to **Low stock at** or below (once). | Product name contains, **SKU or inventory item id**, Include test events |
| **Sold Out** | An item has none left (once). | Product name contains, SKU or inventory item id, Include test events |
| **Restocked** | A sold-out item comes back. | Product name contains, SKU or inventory item id, Include test events |
| **Merch Goal Reached** | The merch goal reaches its target (once). | — |

"Amount filters" are Minimum amount, Maximum amount (0 = no limit), Currencies and Include test events. **Include test
events** is on by default; untick it so tests do not run that action. **Product name contains** also matches sizes and
colours; on the stock triggers it needs the API (otherwise use the SKU or inventory item id). Every filter takes
several values with commas.

Every order trigger has `%user%`, `%firstName%`, `%amount%`, `%currency%`, `%formattedAmount%`, `%message%`,
`%cartMessage%`, `%orderNote%`, `%orderId%`, `%orderName%` (like #1001), `%orderUrl%`, `%items%`, `%itemCount%`, plus:

- `%item0.name%`, `%item0.variant%` (size or colour, like M / Black), `%item0.quantity%`, `%item0.sku%`: the first
  item; `item1` is the second, and so on.
- `%discountCodes%`: the codes used, for "thanks for using my code" shout-outs.
- `%financialStatus%` (paid, pending ...), `%sourceName%` (web, pos ...), `%presentmentAmount%` (in the buyer's
  currency).
- `%shopDomain%`, `%apiVersion%`, `%triggeredAt%`, `%isTest%`, the merch counter (`%shopifySalesItems%`,
  `%shopifySalesRevenue%`, `%shopifySalesOrders%`, `%shopifyGoalPercent%`), and every field of the order as
  `%shopify.<field>%`, like Streamer.bot.

The stock triggers give `%item%`, `%productName%`, `%variantName%`, `%sku%`, `%available%`, `%previousAvailable%`,
`%threshold%` and `%inventoryItemId%`. The full list: [Shopify triggers](../../reference/triggers/shopify.md) and
[Shopify sub-actions](../../reference/sub-actions/shopify.md).

Shopify sends each event at least once and in no set order: **Order Created** can arrive after **Order Paid**. Cuebot
shows an order once in the feed (`%isRepeatOrder%` on the second one, also after a restart), and runs each paid order,
cancellation and refund only once, even if you made two webhooks for the same event.

## Keep the Webhook API version current

Shopify releases a new API version every three months and supports each one for a year. When a version is retired,
Shopify quietly sends a newer one instead, and a field your actions read (`%shopify.<field>%`) could change
([Shopify: versioning](https://shopify.dev/docs/api/usage/versioning)).

The Shopify card's last delivery line shows the version your webhook uses. When it has under three months left, or is
already retired, the card and the log say so: edit the webhook in Shopify, pick the newest version and check your
actions. Cuebot's own variables (`%user%`, `%amount%`, `%items%` and the others above) cope with old and new shapes.

## Privacy

Orders hold your buyers' personal details. Cuebot's defaults keep them off stream:

- **The order note is never read out.** The checkout's note is where buyers write delivery instructions: gate codes,
  "leave it at the back door", phone numbers. `%message%` is empty by default. **Stream message from** can take it from
  a cart attribute instead: add a "Stream message" field to your cart (a cart attribute) and buyers can leave a message
  meant for the stream. Pick **Order note** only if your checkout asks for a stream message there. `%orderNote%` always
  has the note, for actions that need it (never show it on stream).
- **First names only.** `%user%` is the buyer's first name. **Buyer's name on stream** can show the full name, or
  "Someone" for everyone. `%firstName%` always has the first name.
- **Contact details stay out** while **Keep buyers' contact details out of actions and WebSocket clients** is on.
  Untick it only if an action really needs them.

## Merch counter and goal

Cuebot counts this stream's merch from **Order Paid**: items, orders and money, per product. A cancelled order or a
refund (with those webhooks set up) comes back off. Test events never count.

- Set a **Goal title**, a **Target** and a **Measure** on **Shopify extras**. The **Goal** widget's **Shopify merch
  goal** shows it, and **Merch Goal Reached** runs once when it is reached.
- With **Start the counter again when a stream goes live**, like the [credits](../chat/credits.md), only a new stream
  counts, not a platform dropping and coming back mid-stream. **Reset counter** does it by hand.
- Steps: **Get Shopify merch counter** (for a `!merch` command: `%shopifySalesItems%`, `%shopifyTopProduct%`,
  `%shopifySalesProductsText%`), **Reset Shopify merch counter** and **Set Shopify merch goal**.

Top spenders and the credits are not changed by a cancellation or refund: Cuebot's spending list only adds.

## Stock alerts

With the **Inventory level update** webhook, Cuebot follows each item's stock across your locations: **Low Stock** runs
once when it falls to **Low stock at** or below ("Only 3 left!"), **Sold Out** once when none are left, and
**Restocked** when it comes back. Shopify's stock message only names the location that changed. With the API connected,
Cuebot asks once for the item's stock at every location. Without it, Cuebot waits until it has seen the item's stock
everywhere it knows of, so the first message about an item runs nothing, and a location that never sent a message
cannot be counted: connect the API if you have more than one location. The message also only has the item's id. With the API connected, `%item%`,
`%productName%`, `%variantName%` and `%sku%` name it; without it, filter on the inventory item id.

## Catch-up

The shared relay drops what arrives while Cuebot is closed, and a webhook can fail for a while. With the API connected,
Cuebot asks Shopify every **Catch up every** minutes for paid orders and runs **Order Paid** for those that never
arrived, marked `%isReplay%`. Tick **Skip caught-up orders** on the trigger to keep a late alert off screen; the order
still counts, and the alert box does not pop them up (see [Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)).
Catch-up only looks at orders paid after you first connected, and at most 24 hours back. An order made earlier and paid
late is found too.

## Products widget

Set the **Products** widget's **Products** option to **My Shopify store**. It shows your active products with pictures
and prices, and "Sold out" where they are.

## Not available

Shopify's newer "Events" (a replacement for webhooks) need a Shopify app built with Shopify's own tools, so Cuebot
uses classic webhooks, which keep working. Cuebot does not create webhooks through the API: the admin webhooks above
are signed with your store's key, which keeps the setup simple.

## Something wrong?

Look at the **Last delivery** line on the Shopify card, or **Recent deliveries** on the **Relay** tab.

| You see | What to do |
| --- | --- |
| **Failed**: "Shopify webhook is set to XML; choose JSON in Shopify's webhook settings" | Edit the webhook in Shopify and pick the format **JSON**. |
| **NotConfigured**: "Enter the Shopify webhook signing key in Cuebot to accept Shopify webhooks." | Paste the key from "Your webhooks are signed with ..." into the Shopify card. |
| **Rejected**: "The Shopify webhook signing key did not match; the delivery was dropped." | The key is wrong, or the webhook was made by an app (then it is signed with that app's client secret). A delivery from another store is refused too; the card names that store. |
| **Ignored**: "Shopify is switched off." | Switch the Shopify card **On**. |
| The card warns about the API version | Edit the webhook in Shopify, pick the newest **Webhook API version**, and check your actions. |
| Deliveries stopped after you changed your own relay | Shopify deleted the failing webhook. Create it again with the new address. |
| Stock alerts say a number instead of a name | Connect the Shopify API, or filter on the SKU or inventory item id. |
| "This app is not approved to access the Customer object" or the Order object, or buyers are called "Someone" | Request **Protected customer data access** for the app (step 2 of [Connect the Shopify API](#connect-the-shopify-api-optional)). |
| Sold Out did not run | Cuebot does not know the item's stock at every location (the log says so). Connect the Shopify API. |
| An alert played for an order nobody paid | You used **Order Created**. Use **Order Paid**. |

## Not checked with a real store yet

Everything here was tested against Shopify's published examples and a pretend Shopify, not a real store. These can
only be confirmed live: a real paid order through the relay, the admin's exact wording and version list, whether
**Send test** marks itself as a test, whether names reach admin webhooks on every Shopify plan, how quickly Shopify
deletes a failing webhook, and the API connection with a real Dev Dashboard app. See
[What's experimental](../help/experimental.md).
