# Top spenders

**Top spenders** is a list of the viewers who supported you the most with money, on every platform, in your own
currency. Show it on stream to say thank you, or use it in chat. **Example:** Kitsune cheered 500 bits and gifted
2 subs this stream; Cuebot counts that as $14.98 and puts Kitsune at the top.

!!! tip "Where to find it"
    **On stream** (left rail) › **Top Spenders**. The settings are the **Currency**, **What things are worth (US dollars)**
    and **Counting** parts next to the list. Or press ++ctrl+k++ and type "top spenders".

![On stream > Top Spenders](../../assets/screens/page-top-spenders.png)

The page shows who spent the most money on your stream. It adds up everything a viewer paid for, on
every platform you connected:

- Twitch: bits (cheers and power-ups), subs, resubs and gift subs
- YouTube: Super Chats, Super Stickers, Jewels, memberships and gifted memberships
- Kick: Kicks, subs and gift subs
- Rumble: rants, subscriptions and gift subs
- Tip services: Streamlabs, StreamElements and TipeeeStream tips, and merch
- Webhooks: Ko-fi, Patreon, Fourthwall, Shopify, Throne and Buy Me a Coffee

## Pick a time and a platform

Pick the time at the top: **This stream**, **Today**, **This week**, **This month**, **This year** or **All time**.
Or [choose the dates yourself](#choose-the-dates-yourself).
**Weeks start on** (under **Counting**) sets the first day of **This week**: Monday at first, or Sunday or Saturday.
Pick one platform, or **All platforms** to see everyone together. The same name on two platforms counts as two people,
unless the viewer [linked their accounts](games-and-commands.md#linking-accounts) and you tick **Count linked accounts
as one**: then they are one row with everything they gave on every platform. (Untick it to remove someone's purchases.)
Under each name you see what they spent it on, like `Cheer $10.00, Subscription $4.99`.

### Choose the dates yourself

The last two choices in the same list open a calendar:

- **Since date**: everything from that day until now. For example, since your channel's birthday.
- **Date range**: from one day to another. For example, from 1 Dec to 24 Dec, for a holiday thank-you.

1. Pick **Since date** or **Date range**. A calendar opens. It starts at the last 7 days.
2. Click a day. The list changes right away. For **Date range**, pick the day in **To** as well.
3. Want a day long ago? Click the name of the month at the top of the calendar to see the whole year. You can also type
   the date in the box.

![Top Spenders with Date range: a From and a To box, and the calendar open under From](../../assets/shots/overlays/top-spenders-date-range.png)

Both days count in full, from midnight to midnight, on the clock of the computer Cuebot runs on. For one single day, pick
the same day twice. This works for everything Cuebot counted before, too: it never throws old purchases away.

The [phone app](../mods/phone-app-screens.md#top-spenders-totals-and-activity) can do this too. The overlay widget, the
**Get top spenders** sub-action and the chat commands use the fixed times.

## Your currency

Type your currency in the **Currency** box, like `USD`, `EUR`, `GBP` or `CAD`. Everything is changed into it.

1. When your stream starts, Cuebot fetches exchange rates from free services. It tries
   [Frankfurter](https://frankfurter.dev) first, which uses the European Central Bank's rates. For currencies Frankfurter
   does not have, it uses [currency-api](https://github.com/fawazahmed0/exchange-api). Neither needs an account.
2. Those rates stay the same for the whole stream. Every purchase is saved in your currency with the rate of that day,
   and the lists are sorted by that saved value. A €10 Super Chat from last month keeps last month's value.
3. If no service answers, Cuebot uses the rates of your last stream. If there are none, purchases in other currencies
   wait, and are counted as soon as the rates arrive.

If you change your currency later, older streams are shown in the new currency using their own locked rates.

## What bits, Kicks and subs are worth

Bits, Kicks, Jewels and subs are not money, so Cuebot gives them a price in US dollars. Change the prices under **What
things are worth (US dollars)** if your prices are different. A gift of 5 subs counts as 5 subs. A new price only
counts for new purchases.

| Thing | Starts at |
| --- | --- |
| One bit (Twitch) | $0.01 |
| One Kick (Kick) | $0.01 |
| One Jewel (YouTube) | $0.01 |
| Twitch sub, tier 1 / 2 / 3 | $4.99 / $9.99 / $24.99 |
| Kick sub | $4.99 |
| YouTube membership | $4.99 |
| A sub on any other platform | $4.99 |

![The Currency part with what a bit, a Kick and each sub are worth](../../assets/screens/card-currency.png)

## What is left out

- **Charity donations** go to the charity, not to you. Tick **Count charity donations** to count them anyway.
- **Test events**, like the test buttons on the **Donations** and **Webhooks** pages and sample events sent from
  Cuebot (emulate event), are never counted. Cuebot's sample events still run the **Money spent** trigger and still
  move [subathon timers](../services/subathon-timers.md) and [goals](../services/goals.md), so you can try those out
  before a stream. A service's own test button does neither.
- Names in **Never list**. It starts with `Anonymous, AnAnonymousGifter, Someone`. Add your own test account here. Their purchases still count for
  [subathon timers](../services/subathon-timers.md) and [goals](../services/goals.md) and still run the **Money
  spent** trigger. They are only left off the list.
- Bits, subs and Super Chats that tip services like Streamlabs pass on from Twitch or YouTube. Connect Twitch or YouTube
  in Cuebot to count those, so nothing is counted twice.

To take someone off the list after a refund, click their name and **Remove this person's purchases**. It removes what
they bought in the time you picked, also when you chose the dates yourself. **Clear all history** (click twice) forgets every purchase and stream; your
settings stay.

## When a stream starts and ends

A new stream starts when a platform goes live. If you go offline and come back within 15 minutes, it is still the same
stream. A purchase also starts a new stream when:

- your last stream ended at least 15 minutes ago, or
- no platform is live and the last purchase was 6 hours ago or more (for example when only tip services are connected).

You can also click **Start a new stream now**, or use the **Start a new stream for top spenders** sub-action.

Cuebot's sample events (emulate event) are never counted, but one can still start a new, empty stream in the list.
Ignore those, or click **Start a new stream now** before you go live.

## Show it on stream

Add the **Top spenders** widget to an overlay (see [Top spenders widget](../overlays/widgets/top-spenders.md)). In its settings, pick the
**Period**, a **Platform** (or leave it empty for all) and **How many people** (3 at first, up to 10). **Layout**
shows one person per line, or everyone on one line.

## A `!topspender` command

1. Make a `!topspender` command and an action with a **Command triggered** trigger.
2. Add the **Get top spenders** sub-action. Pick **This stream** and leave **Platform** empty.
3. Add **Send chat message (any platform)** with `Top spender: %topSpender% (%topSpenderFormatted%)`.

Money that does not come through a platform or service, like cash at a meet-up or a sale you made yourself, can be
added with the **Add a purchase** sub-action. See [Top spenders sub-actions](../../reference/sub-actions/spending.md).

The trigger **New top spender this stream** runs when someone takes first place. Use it for a "new top spender!"
alert. The trigger **Money spent** runs for every purchase, with the amount already in your currency.

## In chat

Two of Cuebot's [built-in commands](games-and-commands.md) use this list. Both are off until you turn them on in
**Community** › **Games & Commands**, because they show how much money people gave:

- `!support` (or `!support bob`): what one viewer gave, all their linked accounts together, like
  `alice has supported the stream with $52.30: 1,200 bits, 3 gifted subs, $25.33 in Super Chat. Thank you!`
- `!topsupporters`: the top supporters, like `Top supporters: 1. alice $52.30 · 2. bob $20.00`.

They count the period you pick under **Support counts** (all time at first).

## Something wrong?

- **A person shows twice.** They spent on two platforms. If they [linked their accounts for points](games-and-commands.md#linking-accounts),
  tick **Count linked accounts as one**.
- **Amounts in another currency are missing.** No exchange rate service answered yet. They are counted as soon as the
  rates arrive.
- **Someone was refunded.** Click their name and **Remove this person's purchases**.
- **An empty stream is in the list.** A sample event started it. It does no harm.
