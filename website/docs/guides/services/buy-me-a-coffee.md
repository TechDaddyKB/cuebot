# Buy Me a Coffee

On Buy Me a Coffee, supporters buy you a "coffee" (a small donation), order from your shop, or become a member. Buy Me a
Coffee tells Cuebot about each one, and each one becomes a trigger. Example: someone buys you three coffees, and Cuebot
thanks them in chat and shows an alert.

Buy Me a Coffee reaches Cuebot through a **webhook**: a small message it sends to a web address. Your computer has no
public web address, so the message goes through a **relay** first. If you have not set one up yet, read
[Webhooks](webhooks.md) first; the shared relay takes one tick.

!!! tip "Where to find it"
    **Connect** (left rail) › **Webhooks** › tab **Services** › card **Buy Me a Coffee**. The address to give Buy Me a
    Coffee is on tab **Relay** › card **Webhook URLs**. Or press ++ctrl+k++ and type "coffee".

![The Buy Me a Coffee card on Connect > Webhooks > Services](../../assets/screens/card-buy-me-a-coffee.png)

!!! warning "Not checked yet"
    This was checked by Cuebot's own tests only, with messages made from Buy Me a Coffee's own description. A message
    from the real Buy Me a Coffee has not been tried yet. See [What's experimental](../help/experimental.md).

## What you need

- A Buy Me a Coffee page.
- A relay in Cuebot: the shared relay, or your own (see [Webhooks](webhooks.md)).

## Set it up

1. In Cuebot, open **Connect › Webhooks** and click the **Relay** tab.
2. Make sure a relay is on (for example, open **The easy way: Cuebot's shared relay** and tick **Use the shared
   relay**).
3. Open the card **Webhook URLs** and click **Copy** next to **Buy Me a Coffee**.
4. On Buy Me a Coffee, sign in and open **Integrations**, then **Webhooks**. Click **Create webhook**.
5. Type a name, like "Cuebot". Paste the address into **Endpoint URL**.
6. Under **Add events**, choose the events you want Cuebot to know about. Click **Save**.
7. Open the new webhook on Buy Me a Coffee and copy its **Signing Secret**.
8. In Cuebot, click the **Services** tab, open the card **Buy Me a Coffee** and paste it into **Signing secret**. Leave
   the switch **On**.
9. To check it, open the webhook on Buy Me a Coffee, click **Send test event**, pick an event and click **Send test**.
   The **Last delivery** line on the card in Cuebot changes.

The signing secret works like a password: Cuebot uses it to check that a message really comes from Buy Me a Coffee. Never
show it on stream.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** switch (header) | When off, messages are checked but ignored. | On |
| **Signing secret** | The webhook's Signing Secret from Buy Me a Coffee. Hidden as dots. Without it, every message is refused. | Empty |
| Test kind list + **Send test event** | Makes a pretend event inside Cuebot. Nothing is sent to Buy Me a Coffee. | donation |

## Triggers and variables

| Trigger | When it runs | Settings |
| --- | --- | --- |
| **Donation** | Someone buys you a coffee, or more. | Amounts, late |
| **Shop Order** | Someone buys from your shop. | Amounts, late |
| **Shop Order Updated** | A shop order changes. | — |
| **Commission** | Someone orders a commission. | Amounts, late |
| **Wishlist Payment** | Someone pays towards something on your wishlist. | Amounts, late |
| **Refunded** | One of these payments is refunded. `%refundOf%` says which kind. | — |
| **Membership Started** | Someone becomes a member. | Level, amounts, late |
| **Membership Updated** | A membership changes, for example to another level. | Level |
| **Membership Paused** | A membership is paused. | Level |
| **Membership Cancelled** | A membership is cancelled. | Level |
| **Monthly Support Started** | Someone starts to support you every month or year, without a membership. | Amounts, late |
| **Monthly Support Updated** | That support changes. | — |
| **Monthly Support Cancelled** | That support stops. | — |

What the settings mean:

- **Amounts**: **Minimum amount**, **Maximum amount** (0 = no limit) and **Currencies**.
- **Level**: **Membership level**. Empty means every level.
- **Late**: **Skip late deliveries**. Do not run for payments that reach Cuebot more than 10 minutes late.
- Every trigger has **Include test events**, on by default. Untick it so tests do not run that action.

Every trigger has `%user%`, `%amount%`, `%currency%`, `%formattedAmount%`, `%message%` and `%isTest%`. A donation also has
`%coffees%`, a shop order `%items%`, a commission or wishlist payment `%item%`, and a membership `%tier%`. The full list:
[Buy Me a Coffee triggers](../../reference/triggers/buy-me-a-coffee.md).

Donations and wishlist payments show as tips in the activity feed, new memberships and monthly support as subscriptions.
They also reach the alert box, the credits, [Top spenders](../chat/top-spenders.md) and
[subathon timers](subathon-timers.md).

!!! note "Later monthly payments are not sent"
    Buy Me a Coffee tells Cuebot when a membership or monthly support **starts**, not when the next month is paid. So
    only the first payment counts in Cuebot's totals.

!!! note "Refunds stay in the totals"
    A refund runs the **Refunded** trigger and shows in the feed. Cuebot does not take the money off goals, top spenders or
    subathon timers.

## Private notes

A supporter can hide their note. Then `%message%` is empty, `%isPublic%` is False, and the note is only in
`%privateMessage%`. It never goes to alerts, speech or the credits by itself. Do not use `%privateMessage%` in anything
viewers can see.

A supporter who gives no name is called "Someone". Cuebot does not pass on e-mail addresses, postal addresses, the
answers on a commission or the fees: look those up on Buy Me a Coffee.

## Late messages

If a message cannot be delivered, Buy Me a Coffee tries 4 more times, over about 2 and a half hours. The shared relay
always answers "OK", so a message that comes while Cuebot is closed is lost. With
[your own relay](webhooks.md), missed messages can arrive later. A message more than 10 minutes late counts in lists,
goals and totals, but the alert box does not show it (see
[Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)).

## Examples

**Thank a supporter**

1. Make an action called "Coffee thanks".
2. Add the trigger **Buy Me a Coffee › Donation**.
3. Add the sub-action **Send chat message (any platform)** with `Thank you %user% for %coffees% coffees!`
4. Click **Send test event** on the Buy Me a Coffee card to try it.

**Celebrate big orders only**

1. Make an action called "Big order".
2. Add the trigger **Buy Me a Coffee › Shop Order** and set **Minimum amount** to `50`.
3. Add a sound and a chat message like `%user% bought %items%!`

## Something wrong?

Look at the **Last delivery** line on the Buy Me a Coffee card, or **Recent deliveries** on the **Relay** tab. On Buy Me a
Coffee, the webhook's page has a list **Event deliveries**.

| You see | What to do |
| --- | --- |
| "No deliveries received yet" | Check that a relay is on, and that the address on Buy Me a Coffee is exactly the one from **Copy**. Cuebot must be running. |
| **Rejected** | The signing secret is wrong. Copy the **Signing Secret** of this webhook again: every webhook has its own. |
| **Not configured** | Paste the signing secret into the card. |
| **Ignored**: "Buy Me a Coffee is switched off." | Switch the card **On**. |
| **Ignored**: "Duplicate delivery (already handled)." | Buy Me a Coffee sent the same payment twice; Cuebot ran it once. Nothing to do. |
| One kind of event never comes | Open the webhook on Buy Me a Coffee and check that this event is chosen. |
| Nothing comes any more | Buy Me a Coffee switches a webhook off after 10 failures in a row. Check it there, and switch it on again. |
