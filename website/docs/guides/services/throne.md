# Throne

Throne is a wishlist site: viewers buy you things from your list, or chip in towards an expensive item. Throne tells
Cuebot about each gift, and each one becomes a trigger. Example: a viewer buys you a new headset from your Throne
wishlist, and Cuebot thanks them in chat with the item's name.

Throne reaches Cuebot through a **webhook**: a small message Throne sends to a web address. Your computer has no public
web address, so the message goes through a **relay** first. If you have not set one up yet, read
[Webhooks](webhooks.md) first; the shared relay takes one tick.

!!! tip "Where to find it"
    **Connect** (left rail) › **Webhooks** › tab **Services** › card **Throne**. The address to give Throne is on tab
    **Relay** › card **Webhook URLs**. Or press ++ctrl+k++ and type "throne".

![The Throne card on Connect > Webhooks > Services](../../assets/screens/card-throne.png)

## What you need

- A Throne account with a wishlist.
- A relay in Cuebot: the shared relay, or your own (see [Webhooks](webhooks.md)).
- No secret: Throne signs every message, and Cuebot already knows how to check that signature.

## Set it up

1. In Cuebot, open **Connect › Webhooks** and click the **Relay** tab.
2. Make sure a relay is on (for example, open **The easy way: Cuebot's shared relay** and tick **Use the shared
   relay**).
3. In the **Webhook URLs** card, click **Copy** next to **Throne**.
4. On Throne, switch on the webhook integration and paste the address (see [On the Throne side](#on-the-throne-side)).
5. In Cuebot, click the **Services** tab and make sure the **Throne** card is **On** (it is on by default).
6. Optional, for extra safety: add a URL token (see [A URL token](#extra-safety-a-url-token-optional)).

To try your actions without Throne, pick **giftPurchased**, **contributionPurchased** or **giftCrowdfunded** in the list
and click **Send test event**. This makes a pretend gift inside Cuebot only, with `%isTest%` True. The gift appears in
the **Last events** card.

## On the Throne side

Throne's help: [How do I set up webhook integration?](https://help.throne.com/en/articles/15935990-how-do-i-set-up-webhook-integration)

1. Sign in on throne.com and find the **Webhook** integration in your creator settings. Throne's help only says to
   "enable the Webhook integration and configure a subscriber URL"; it gives no menu path. Cuebot's card says
   **Settings › Integrations › Webhooks**, which guides from other people describe too, but that path could not be
   confirmed on a real account.
2. Enable the integration and paste the Cuebot address as the subscriber URL (with your token, if you made one).
3. Throne documents no test button. If you see one, a test from Throne carries no test mark, so it runs your actions
   like a real gift. Otherwise use Cuebot's **Send test event**.

Throne wants an answer within 10 seconds and documents no retries. The relay answers at once, but a gift that the
shared relay drops (because Cuebot is closed) is gone.

## Extra safety: a URL token (optional)

Throne publishes one public key to check its signatures, and does not say whether every creator's messages are signed
the same way. So a message Throne signed for someone else might also pass the check. To make sure only *your* Throne
webhook gets in, add a URL token:

1. On the **Throne** card, click **Generate token**. Cuebot saves a random token (a secret code) and shows it in
   plain letters next to the button. Copy it now.
2. On Throne, change the webhook address: add `/` and the token at the end, like `.../throne/abc123`. (`?token=abc123`
   works too.)
3. From now on, messages without the token are refused.

Clicking **Generate token** again makes a new one, and the old one stops working: update the address on Throne
straight away. Without a token the card says "No URL token — Throne's signature alone is checked".

If Cuebot cannot read your token (a [locked keyring or Keychain](../help/your-data.md#your-sign-ins-are-locked)) or it is
gone, for example after you restored a backup on another computer, messages are refused and the card says so. Start
Cuebot again, or generate a new token.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** switch (header) | When off, Throne messages are checked but ignored. | On |
| **URL token (optional)** | A token that must be in the address. Empty: only Throne's signature is checked. Hidden as dots. | Empty |
| **Generate token** | Makes a random token, saves it and shows it next to the button. | — |
| Test kind list + **Send test event** | Makes a pretend Throne gift inside Cuebot. | giftPurchased |

## Triggers and variables

| Trigger | When it runs | Settings |
| --- | --- | --- |
| **Gift Purchased** | Someone buys an item from your wishlist. | Minimum amount, Maximum amount (0 = no limit), Currencies, Include test events |
| **Contribution Purchased** | Someone pays part of an item's price. | Minimum amount, Maximum amount, Currencies, Include test events |
| **Gift Crowdfunded** | Several people together paid an item in full. | Include test events (no amount filter) |

**Include test events** is on by default; untick it so **Send test event** does not run that action.

Every Throne trigger has `%user%`, `%item%`, `%amount%`, `%currency%`, `%formattedAmount%`, `%message%`,
`%throne.itemThumbnailUrl%` (a picture of the item), `%isAnonymous%` and `%isTest%`. An anonymous gifter's name is
"Anonymous". **Gift Purchased** also has `%throne.isSurpriseGift%`; **Contribution Purchased** does not. For **Gift
Crowdfunded**, `%user%` is filled only when Throne names someone, and `%amount%` is the item's price. Full
details: [Throne triggers](../../reference/triggers/throne.md).

Gifts and contributions go into the activity feed as tips, so they reach the credits and spoken events. Cuebot's
alert box does **not** show Throne gifts by itself (Ko-fi and Fourthwall tips do); add a
[Show alert](../../reference/sub-actions/overlays.md#show-alert) step to an action if you want one (see the example
below).

## Examples

**Thank the gifter**

1. Make an action called "Throne thanks".
2. Add the trigger **Throne › Gift Purchased**.
3. Add the sub-action **Send chat message (any platform)** with `Thank you %user% for the %item%! %message%`.
4. Click **Send test event** on the Throne card to try it.

**An alert for each gift**

1. Make an action called "Throne alert".
2. Add the trigger **Throne › Gift Purchased**.
3. Add the sub-action **Show alert** with **Design** `tip`, **Name** `%user%`, **Message**
   `bought %item% from my wishlist!`, **Amount** `%amount%` and **Currency** `%currency%`.

**Celebrate a finished crowdfund**

1. Make an action called "Crowdfund done".
2. Add the trigger **Throne › Gift Crowdfunded**.
3. Add a chat message `Together you got me the %item%! Thank you all!` and a sound.

## Something wrong?

Look at the **Last delivery** line on the Throne card, or **Recent deliveries** on the **Relay** tab.

| You see | What to do |
| --- | --- |
| "No deliveries received yet" after a gift | Check that a relay is on, and that the address on Throne is exactly the one from **Copy** (plus your token, if you made one). Cuebot must be running. |
| **Rejected**: "The Throne signature (or the Cuebot URL token) did not match; the delivery was dropped." | The URL token is missing or old: copy the address again and add the current token. A message signed more than 10 minutes before it arrived is refused too. |
| **Ignored**: "Throne is switched off." | Switch the Throne card **On**. |
| **Ignored**: "Duplicate delivery (already handled)." | Throne sent the same gift twice; Cuebot ran it once. Nothing to do. |
| No alert pops up for a gift | That is on purpose: add a **Show alert** step (see the example above). |
| Gifts made while Cuebot was closed are missing | The shared relay drops messages while Cuebot is closed, and Throne does not send them again. [Your own relay](webhooks.md#or-your-own-relay) keeps them for 24 hours. |

!!! warning "Partly checked"
    The relay was tried for real, and Cuebot checks Throne's documented message format and signature. But no real
    message from Throne has come in yet. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Throne signs each message with Ed25519 (a kind of digital signature) over the time it was sent and the message itself
(`X-Signature-Ed25519` and `X-Signature-Timestamp`). Cuebot has Throne's public key built in, checks every message with
it, and refuses one signed more than 10 minutes before it arrived. Each gift has an id, and Cuebot remembers ids for two
days, so a gift sent twice runs once. The optional URL token is stored locked in `webhooks.json` in your
[profile folder](../help/your-data.md).
