# Ko-fi

Ko-fi tells Cuebot about every donation, membership payment, commission and shop order. Each one becomes a trigger,
an item in the activity feed, a spoken event, an overlay alert (a tip, a **Subscriber** alert with the tier for a
membership, a **Merch** alert for a shop order or commission) and part of your totals, credits and goals. Example:
someone buys you a $5 coffee, and Cuebot thanks them in chat by name.

Ko-fi reaches Cuebot through a relay. Set one up first: see [Webhooks](webhooks.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **Webhooks** › tab **Services** › card **Ko-fi**, and below it the card **Ko-fi extras**.
    The address to give Ko-fi is on tab **Relay** › card **Webhook URLs**. Or press ++ctrl+k++ and type "ko-fi".

![The Ko-fi card with the verification token box and Send test event](../../assets/screens/card-ko-fi.png)

## Set it up

1. In Cuebot, open **Connect › Webhooks** and click the **Relay** tab.
2. In the **Webhook URLs** card, click **Copy** next to **Ko-fi**.
3. On Ko-fi, paste the address as your webhook URL and copy the **Verification Token** (see
   [On the Ko-fi side](#on-the-ko-fi-side)).
4. Back in Cuebot, click the **Services** tab and open the **Ko-fi** card.
5. Paste the token into **Verification token**. The line below it changes to "Saved ...".
6. Make sure the switch in the card's header is **On** (it is on by default).
7. On Ko-fi, click one of the test buttons. The Ko-fi card shows "Last delivery ...: Handled (kofi.donation)".

To try your actions without Ko-fi, pick a kind in the list (**donation**, **privateDonation**, **subscription**,
**resubscription**, **commission** or **shopOrder**) and click **Send test event**. This makes a pretend event inside
Cuebot only. **privateDonation** pretends a supporter marked their support private.

Ko-fi has no test mark of its own. Cuebot treats a delivery as a test (`%isTest%` is True) because Ko-fi's test buttons
always send the same placeholder transaction id. That is Cuebot's own guess from the test messages Ko-fi sends.

## On the Ko-fi side

You need a Ko-fi account.

1. Sign in on Ko-fi and open [ko-fi.com/manage/webhooks](https://ko-fi.com/manage/webhooks) directly. (Cuebot's card
   calls it Settings › API › Webhooks. Ko-fi's own help pages could not be read to confirm that path: if the link does
   not open the page, look in your Ko-fi settings for **API** or **Webhooks**.)
2. Paste the Cuebot address into the **Webhook URL** box and save.
3. On the same page, open **Advanced** and copy the **Verification Token**.
4. The same page has buttons to send test messages (one per kind of payment). Use one after you set up Cuebot.

Ko-fi's help: [Ko-fi help centre](https://help.ko-fi.com/). Ko-fi sends the data as a form field called `data`, with a
`verification_token` inside. There is no signature: the token is the only check.

!!! warning "Ko-fi sends payments only"
    Ko-fi sends a message when someone pays, and nothing else. It never says when a membership ends, and it has no
    way for apps to read your goal or past payments. If a message is lost, it is lost for good.

    With the **shared relay**, a payment made while Cuebot is closed is dropped. It is missing from your totals,
    goals, subathon timers and credits, and Ko-fi does not send it again. If that matters to you, use
    [your own relay](webhooks.md#or-your-own-relay): it keeps messages for 24 hours and hands them over when Cuebot
    starts.

## Every setting

**Ko-fi card**

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** switch (header) | When off, Ko-fi messages are checked but ignored. | On |
| **Verification token** | The token from Ko-fi's Advanced section. Without it, deliveries are refused ("No verification token saved — deliveries are refused"). Hidden as dots. | Empty |
| Test kind list + **Send test event** | Makes a pretend Ko-fi event inside Cuebot. | donation |

**Ko-fi extras card**

![The Ko-fi extras card with the goal, product names and lapsed-membership setting](../../assets/screens/card-ko-fi-extras.png)

| Setting | What it does | Default |
| --- | --- | --- |
| **Show private supporters' names and messages** | Off: a private support shows as "Anonymous" with no message. On: the real name and message are used in triggers and overlays (the activity feed and credits still hide them). | Off |
| **Goal title** | The Ko-fi goal's name, for goal widgets and `%kofiGoalTitle%`. | Ko-fi goal |
| **Target** | The goal's target. 0 means no goal. | 0 |
| **Start amount** | What your Ko-fi goal already shows, before Cuebot started counting. | 0 |
| **Currency** | Only payments in this currency count (Cuebot does not convert). Empty counts every currency. | Empty |
| **Donations**, **Memberships**, **Commissions**, **Shop orders** | Which payments count toward the goal. | All ticked |
| **Reset goal** | Starts counting again from the start amount. | — |
| **Product names** | Real names (and pictures) for shop items, one product per line. See [Shop product names](#shop-product-names). | Empty |
| **Membership probably lapsed after (days)** | When a member's last payment is older than this, **Membership Lapsed** runs once. 1 to 400. | 35 |

## Triggers and variables

| Trigger | When it runs | Settings |
| --- | --- | --- |
| **Donation** | Someone tips you. | Minimum amount, Maximum amount (0 = no limit), Currencies, Include test events, Supporter's choice, Skip late deliveries |
| **Subscription** | The **first** payment of a membership. | Tier name, plus the Donation settings |
| **Resubscription** | Every later membership payment. | Tier name, plus the Donation settings |
| **Commission** | Someone pays for a commission. | As Donation |
| **Shop Order** | Someone buys from your Ko-fi shop. | As Donation |
| **Goal Reached** | Cuebot's Ko-fi goal reaches its target (once). | — |
| **Membership Lapsed** | A member has not paid for longer than the lapse days. An estimate. | Tier name |

- **Supporter's choice**: **Any**, **Public only** or **Private only**.
- **Skip late deliveries**: do not run for payments that reached Cuebot late (see [Late payments](#late-payments)).
  They still count in totals and the goal.
- **Tier name**: one level or several with commas, like `Gold, Silver`. Capitals and spaces do not matter.
- **Include test events** is on by default. Untick it so **Send test event** and Ko-fi's test buttons do not run that
  action.

Every payment trigger has `%user%`, `%amount%`, `%currency%`, `%formattedAmount%`, `%message%`, `%from%` (the name as
Ko-fi sent it), `%isPublic%`, `%url%`, `%messageId%`, `%transactionId%`, `%timestamp%`, `%kofiType%`,
`%isSubscriptionPayment%`, `%isReplay%`, `%delaySeconds%` (how late it arrived), `%isTest%`, the Discord variables and the
Ko-fi goal (`%kofiGoalCurrent%`, `%kofiGoalTarget%`, `%kofiGoalPercent%`, `%kofiGoalTitle%`, `%kofiGoalCurrency%`).
Memberships add `%tier%`, `%isFirstPayment%` and `%months%` (payments Cuebot has seen; Ko-fi sends no month count).
Commissions add `%commissionsOpen%`. Shop orders add `%itemCount%` and `%item0%`, `%item0.quantity%`, `%item0.code%`,
`%item0.image%`... Private supports add `%privateName%`, `%privateMessage%` and `%privateShown%`.

The full list is on the [Ko-fi triggers page](../../reference/triggers/ko-fi.md), and the steps on
[Ko-fi sub-actions](../../reference/sub-actions/ko-fi.md).

## Private supports

On Ko-fi, a supporter can tick **make this private**. Cuebot respects that:

- `%user%` is **Anonymous** and `%message%` is empty, in every trigger. So a "Thank %user%: %message%" action never
  says a private name or message on stream.
- Overlay alerts, the activity feed, spoken events and credits show no name or message either.
- `%isPublic%` is False. Use **Supporter's choice** on a trigger to run only for public or only for private supports.
- The real name and message are only in `%privateName%` and `%privateMessage%`, for your own use, like a private log.
  Never put those on stream.

Cuebot never makes variables from the supporter's email or a shop order's shipping address.

## Late payments

A payment that reaches Cuebot **more than 10 minutes** after the relay received it has `%isReplay%` True. That mostly
happens with your own relay, which keeps payments while Cuebot is closed and hands them over all at once when it
starts. A short restart of under 10 minutes is not late.

Tick **Skip late deliveries** on a trigger so you are not flooded with old thank-yous. Skipped or not, they still count
in the activity feed, totals, credits and the Ko-fi goal, and the alert box does not pop them up (see
[Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)). A payment counts once, even when Cuebot crashed before
it could tell the relay it was handled: Cuebot remembers the payments it handled for two days.

## Shop product names

Ko-fi names a product only by its code (the end of its link) when it has no variations. So `%item0%` would be
"item 1a2b3c4d5e". To show the real name, list your products under **Ko-fi extras › Product names**, one per line:

```text
1a2b3c4d5e = Sticker pack | https://example.com/stickers.png
```

The picture link is optional. It ends up in `%item0.image%`.

## The Ko-fi goal

Ko-fi's own goal bar lives only in Ko-fi's alert page, and apps cannot read it. Cuebot keeps its own Ko-fi goal,
counted from the payments it receives, so you can show it in your overlays and use it in actions.

1. Open the **Ko-fi extras** card.
2. Type a **Goal title**, a **Target** and the **Start amount** (what your Ko-fi goal shows already).
3. Tick what counts: **Donations**, **Memberships**, **Commissions** and **Shop orders**.
4. Type a **Currency** like `USD` if you get paid in more than one. Leave it empty to count everything.

Test events never count. **Reset goal** starts again from the start amount. When the target is reached, the **Goal
Reached** trigger runs once.

To show it, add a **Goal** widget to an overlay and set **Counts** to **Ko-fi goal**. The steps **Get the Ko-fi goal**,
**Set the Ko-fi goal**, **Add to the Ko-fi goal** and **Reset the Ko-fi goal** change it from an action, like a chat
command. Scripts can use `kofi.goal`, `kofi.setGoal`, `kofi.addToGoal` and `kofi.resetGoal`.

## Memberships that end

Ko-fi never says when someone stops their membership. Cuebot remembers when each member last paid. When that is longer
ago than **Membership probably lapsed after (days)**, the **Membership Lapsed** trigger runs once for them. It is an
estimate: a payment can simply be a day late. The script function `kofi.members` lists who Cuebot has seen.

Members are told apart by their Discord account when they linked one, otherwise by their Ko-fi name. Ko-fi gives no
other id, so a member who changes their name counts as new.

## Commissions

Every Ko-fi commission joins a list of open commissions. The steps **Get open commissions**, **Mark a commission
done**, **Add a commission** and **Clear done commissions** manage it, for example with a `!queue` chat command.
Overlays can read the open ones as `kofi-commissions` in the session data, and the script functions `kofi.commissions`
and `kofi.completeCommission` work too.

## Discord

When a supporter linked Discord on Ko-fi (for Discord roles), `%discordUserId%`, `%discordUsername%` and
`%discordMention%` are set. Put `%discordUserId%` in the **Member** box of **Send a direct message** to thank them, or
`%discordMention%` in a channel message to mention them. Let Ko-fi's own Discord bot hand out and take away roles: it
removes the role when a membership ends, and Cuebot cannot know that.

## Ko-fi's own Twitch chatbot

Ko-fi has its own Twitch chatbot that can post payment alerts in your chat. If Cuebot thanks people too, each tip gets
two messages. Ko-fi's help puts its settings under **Stream Alert settings › Twitch Chatbot › Settings**: turn off the
alerts you do not want there. Cuebot's speech already ignores the chat messages of the `kofistreambot` account.

## Ready-made actions

Download [kofi-examples.cuebot](kofi-examples.cuebot) and open it on **Settings › Import / Export**. It has seven
actions:

- thank donors in chat (late, replayed payments skipped),
- create a Twitch clip for tips of 10 or more,
- send new members a Discord DM when they linked Discord,
- the chat commands `!kofi`, `!kofigoal` and `!queue`,
- a chat message when the Ko-fi goal is reached.

Change the Ko-fi link, amounts and texts to your own.

## Any tip, any membership

To run one action for tips from Ko-fi, Streamlabs, StreamElements, Twitch and the rest, use the **Activity (any
platform)** trigger with **Kind** set to **Tip** (or **Subscription** for memberships). Ko-fi donations are tips and
Ko-fi memberships are subscriptions there. Private supports show as "Someone".

## Zapier

Ko-fi can also send to Zapier, and Zapier to a Cuebot [custom webhook](custom-webhooks.md). That works, but it is
slower, "Webhooks by Zapier" needs a paid Zapier plan
([Zapier help](https://help.zapier.com/hc/en-us/articles/8496326446989)), and the message carries no Ko-fi token that
Cuebot can check. Use the Ko-fi webhook above instead.

## Something wrong?

Look at the **Last delivery** line on the Ko-fi card, or **Recent deliveries** on the **Relay** tab.

| You see | What to do |
| --- | --- |
| "No deliveries received yet" after Ko-fi's test | Check that a relay is on and that the address in Ko-fi is exactly the one from **Copy**. Cuebot must be running: the shared relay drops messages while it is closed. |
| **NotConfigured**: "Enter the Ko-fi verification token in Cuebot to accept Ko-fi webhooks." | Paste the Verification Token into the Ko-fi card. |
| **Rejected**: "The Ko-fi verification token did not match; the delivery was dropped." | The token is wrong or old. Copy it again from Ko-fi's Advanced section. |
| **Ignored**: "Ko-fi is switched off." | Switch the Ko-fi card **On**. |
| **Ignored**: "Duplicate delivery (already handled)." | Ko-fi sent the same payment again; Cuebot ran it once. Nothing to do. |
| A supporter shows as "Anonymous" | They marked their support private. See [Private supports](#private-supports). |
| A shop item shows as "item 1a2b..." | Add the product under **Product names**. |
| Each tip is thanked twice in chat | Turn off Ko-fi's own Twitch chatbot alerts (see above). |

!!! warning "Partly checked"
    Ko-fi's own test buttons were tried for real: tip, first month, membership tier and shop order all reached Cuebot.
    No real Ko-fi payment has come in yet. See
    [What's experimental](../help/experimental.md).
