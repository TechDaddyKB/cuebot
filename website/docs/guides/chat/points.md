# Points

**Points** are your own channel money. Viewers earn them by watching and chatting, and spend them in your store, on
giveaways, on bets and on [chat games](games-and-commands.md#games). They are Cuebot's own points, not Twitch channel
points, and they work on **every platform** at once: Twitch, YouTube, Kick and Rumble. **Example:** Kitsune watches
for an hour and chats now and then, earns about 120 points, and spends them on `!redeem Hydrate!`.

!!! tip "Where to find it"
    **Community** (left rail) › **Points**, cards **Names and symbol**, **Earning**, **Multipliers**, **Ranks**,
    **Extra points for groups** and **Automatic reset**. Or press ++ctrl+k++ and type "earning".

![Community > Points](../../assets/screens/page-points.png)

The page, from top to bottom: the **Currency** row (pick a currency, **Remove**, a name box and **Add currency**), the
settings cards, a row to give or take points by hand, and the leaderboard.

## How points work

- **Every viewer has a balance on each platform.** Someone who watches you on Twitch and on Kick has two accounts, and
  each one collects its own points.
- **Viewers can link their accounts** so they have one wallet. See
  [Linking accounts for points](games-and-commands.md#linking-accounts).
- **Points are saved** in a user variable (`points` at first), one per account. The points sub-actions (**Get points**,
  **Spend points**…) work with a viewer's whole linked wallet; the variable sub-actions see one account's share.
- **Cuebot answers `!points` and the leaderboard commands by itself**, with no setup. See
  [Games and commands](games-and-commands.md).

## How viewers earn points

Open the **Earning** card (these are the starting values; change any of them):

| Setting | Starts at | Means |
| --- | --- | --- |
| **Earning on** | on | Points are handed out at all. |
| **Only while live** | on | Watching and chatting pay only while you stream. Bonuses for follows, subs, gifts and raids are always paid, also offline. Cuebot checks each platform when it connects, so this works even if you start Cuebot after you go live. The line under it shows which platforms Cuebot thinks are live. |
| **Watching** | 1 every 1 min | Viewers who are here get 1 point a minute. |
| **Watching counts for (0 = usual)** | 0 | How many minutes after their last message someone still earns for watching. 0 uses the time set on the **Users & Groups** page. |
| **Chat message** | 1, at most every 60 s | Chatting gives a point, but not more than once a minute. |
| **Follow bonus** | 10 | Extra points for following (a YouTube subscribe counts as a follow). |
| **Subscription bonus** | 100 | Extra points for subscribing, resubscribing or becoming a member. |
| **Per gifted sub** | 50 | For each sub or membership someone gifts. |
| **Raid bonus** | 0 | For raiding you (a Kick host counts as a raid). A raid you send to someone else pays nothing. |
| **Maximum balance (0 = none)** | 0 | The most points one viewer can have. 0 means no limit. |
| **Thresholds** | empty | Point totals that count as a milestone, separated by commas, like `100, 1000, 10000`. Reaching one runs the **Points threshold reached** trigger. |

Bonuses come from Twitch, Kick, YouTube and Rumble themselves. StreamElements, Streamlabs and other donation services
pass the same follows and subs along again; Cuebot does not pay for those a second time.

![The Earning card with the points settings](../../assets/screens/card-earning.png)

!!! note "Who counts as watching"
    Cuebot pays for watching only to people who **chatted in the last 10 minutes** (change it under
    [Users & Groups](users-and-groups.md#people-in-chat)). So lurkers who never chat do not earn for watching. Chatting
    once in a while keeps a viewer earning. (Twitch can tell apps who is connected to the chat, and Cuebot uses that
    for a [Twitch trigger](users-and-groups.md#people-in-chat), but not for points.)

**Only while live** works per platform: if you are live on Twitch but not on Kick, only Twitch viewers earn. The
**Earning** card shows which platforms Cuebot thinks are live right now.

**Multipliers** give some viewers more: for example set **VIPs** to `2` and VIPs earn double. You can also set a
multiplier per group in **User groups (group=multiplier)**, like `@Regulars=1.5, Supporters=2`. Use `@Regulars` for watch time and `Regulars` for your own group of that name. Twitch subscriber tiers
2 and 3 can have their own multiplier.

- They make **automatic** earnings bigger: watching, chatting and bonuses. Points given by hand or by actions are not
  multiplied.
- When several apply to one person, the **highest** one counts (1 is ignored). Then the person's own multiplier is
  applied on top.
- A person's own multiplier is set with the **Set user points multiplier** sub-action. The card shows how many people
  have one.
- Cuebot learns a subscriber's tier from subscription events it saw **since it started**. A subscriber of unknown tier
  counts as tier 1.

| Setting | Default |
| --- | --- |
| **Subscribers (tier 1)**, **Tier 2 subscribers**, **Tier 3 subscribers**, **VIPs**, **Moderators** | 1 |
| **User groups (group=multiplier)** | empty |

![The Multipliers card](../../assets/screens/card-multipliers.png)

### Extra points for groups

The card **Extra points for groups** adds a fixed number of points each time watching pays. **Example:** watching pays
1 and **Subscribers** is `5`, so a subscriber gets 6 each time.

- If someone is in several groups, only the **highest** extra counts.
- Multipliers do not change the extra. It is added after them.
- It counts for watching only, not for chat messages or bonuses.
- For your own groups, use **User groups (group=points)**, like `Helpers=2, Supporters=5`.
- **Regulars (watch time)** are viewers who watched long enough. You set the hours on
  [Users & Groups](users-and-groups.md#watch-time-and-regulars).
- **Followers** works on Twitch only. Cuebot may wait for Twitch to answer before paying. If Twitch cannot say, the viewer still gets the other points they earned.

Everything is 0 at first, which means no extra.

### Who is on the leaderboard

Some accounts sit in chat all stream and would end up at the top. These settings are at the bottom of the **Earning**
card. The accounts keep whatever they have, but they are left off every leaderboard (the Points page, `!top`, the
leaderboard sub-action and widgets). They can still have a named rank based on their balance.

- **Ignored users** never earn points by themselves and have no place on the leaderboard. Use it for a test account or anyone else.
- **Hide the broadcaster from leaderboards** (on by default): your own accounts on every platform. Cuebot knows them
  once you have chatted from them.
- **Hide bots from leaderboards** (on by default): Cuebot's own bot account, plus the bots in the list below the box.
  The list starts with common ones (StreamElements, Nightbot, Moobot, Streamlabs, Fossabot, Sery_Bot, Wizebot,
  SoundAlerts, BotRix, Kicklet, PokemonCommunityGame, StreamStickers and more), and you can add or remove names.

A viewer whose linked accounts include a hidden one is hidden as a whole.

## Ranks

Ranks give names to amounts of points, like **Bronze** for 100 and **Gold** for 1000. Open the **Ranks** card, click
**Add rank**, type a name and how many points it needs. The order does not matter. Every kind of points has its own
ranks, and there are none at first.

- A viewer has the highest rank they have enough points for. **If they spend points, they can lose the rank again.**
- Linked accounts have one balance together, so they have one rank.
- Two ranks cannot have the same name or the same amount.

What you can do with ranks:

- **Start an action.** The triggers **Rank up** and **Rank down** run when someone's rank changes, once for each
  change. They stay quiet when many viewers change at once (giving points to everyone or to a group, a reset, an
  import) and when you edit the ranks. See [Points triggers](../../reference/triggers/points.md).
- **Ask for a rank in a command.** Add the check **Named rank** under
  [Extra rules](commands.md#extra-rules).
- **Show a rank.** The **Get rank** sub-action gives you the rank, the next rank, how many points are missing and the
  place on the leaderboard. **Example** for a `!rank` command: "%user% is %rankName%, %pointsToNextRank% points to go
  for %nextRankName%."

For actions from another bot, the move report recognises rank names and amounts. For example, with ranks for
**Coins**, `$usercoinsrank` gives the current name and `$usercoinsnextrank` gives the next one. `$usercoinsnext`
gives the full amount needed for that next rank. At the top, the next name is "No rank" and the amount is 0.
Counts of viewers in a rank still need checking.

## Automatic reset

Let everyone start again from zero, for example each month. Open the **Automatic reset** card:

1. Pick how often under **Back to zero**: every day, week, month or year.
2. Pick the day of the first reset under **First time on**. Later ones fall on the same weekday or date. If a month is
   too short, its last day is used.
3. Read the line below, which says when it will happen, and click **Yes, reset like this**. Nothing is reset before
   you click that.

Pick **Never** to turn it off. It is off at first, also after an update.

- The reset happens at midnight on your computer. If Cuebot is closed or the computer sleeps, it happens when Cuebot
  runs again, and only **once**, even if you missed several. The reset waits for chat predictions and paid giveaways to end,
  paid media requests to leave the queue and pending store purchases to be settled.
- After copying or restoring a profile, changing the balance variable or time zone, or a gap of more than 90 days
  between calendar checks, confirm the schedule again. Until then everyone keeps their points.
- When you edit a schedule, the old one stays on until you confirm the new one or pick **Never**.
- Cuebot backs up the balances before deleting them. If the backup fails or someone earns or spends these points
  during the backup, Cuebot keeps the balances and tries again in ten minutes.
- Only this kind of points goes back to zero. Ranks start again too, but the **Rank down** trigger does not run.

## Linked accounts

A viewer who watches on more than one platform can link their accounts with `!linktwitch`, `!linkkick`, `!linkyt` or
`!linkrumble`, so they share **one wallet**. How it works, and how to link by hand, is on
[Games and commands: Linking accounts for points](games-and-commands.md#linking-accounts).

!!! note "Not the same as identity links"
    Linking for points only shares a wallet. It does nothing for bans. Linking accounts for moderation is a different
    feature: see [Linked accounts and linked bans](identity-links.md).

## The name of your money

Open the **Names and symbol** card:

![The Names and symbol card: Name points, One point, Symbol empty, Variable points, and the example "1,250 points · 1 point"](../../assets/shots/chat/card-points-names-and-symbol.png)

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | What you call many of them, like `cookies`. | `points` |
| **One** | What you call exactly one, like `cookie`. | `point` |
| **Symbol** | Optional. A small sign shown instead of the name, like ⭐. | empty |
| **Variable** | The user variable that holds each viewer's balance. Change it only if you know why. | `points` |

The line under them shows an example, like `1,250 points · 1 point`.

**Add currency** makes a second kind of money: type its name, like `gems`, in the box and click **Add currency**. Pick
which one you are changing in the **Currency** list. **Remove** takes a currency away, but viewers' balances stay saved
as user variables. The chat commands and games use the currency you pick on **Games & Commands**; actions use the
default one unless they name another.

## Giving and taking by hand

Pick the platform, type the **User name** and an amount, then click **Give** or **Take**.

The leaderboard below lists everyone, with **Refresh** and **Reset balances**. **Reset balances** sets everyone's points
on the platform picked in the list back to zero. Click it twice to be sure: it cannot be undone. With **All**,
linked accounts are one row and the **Platform** column lists their platforms (`Twitch + Kick`). Pick one platform to
see what each account earned there.

## Commands in chat

Cuebot answers these by itself in every chat. Rename them, change who may use them or what they say, or turn them off
on **Community** › **Games & Commands**:

| Viewers type | Cuebot answers |
| --- | --- |
| `!points` or `!points bob` | The balance and rank, with each linked platform's share |
| `!top` (or `!leaderboard`) | The top 5, linked accounts counted together |
| `!toptwitch`, `!topkick`, `!topyt`, `!toprumble` | The top 5 on one platform |
| `!give bob 50` | Moves 50 points to bob |
| `!gamble 100`, `!slots 50`, `!duel bob 100` | The [games](games-and-commands.md#games) |

The full list, with linking and the support commands, is on [Games and commands](games-and-commands.md).

If you would rather build `!points` yourself, make a command with the same word on **Chat > Chat Commands**: yours runs
and Cuebot's stays quiet. The **Get points**, **Add points**, **Remove points**, **Transfer points** and **Get points
leaderboard** sub-actions work with linked wallets too. See [Points sub-actions](../../reference/sub-actions/points.md).
The trigger **Points threshold reached** runs when someone reaches an amount you set under **Thresholds** (in the
**Earning** card). See [Points triggers](../../reference/triggers/points.md).

## Spending points

- [Giveaways](giveaways.md): tickets can cost points.
- [The store](store.md): viewers buy things you offer.
- [Polls and predictions](polls-and-predictions.md): viewers bet points on what happens next.
- [Games](games-and-commands.md#games): `!gamble`, `!slots` and `!duel`.

!!! note "Not the same as goal ladder points"
    A [goal ladder](../services/goals.md) counts its own points, from subs, bits, tips and other events. Your viewers'
    Cuebot points do not go into it.

## Something wrong?

- **Nobody earns anything.** **Earning on** is off, or **Only while live** is on and Cuebot does not see you live: look
  at the line under **Only while live**.
- **A viewer earns nothing for watching.** They have not chatted in the last 10 minutes. See
  [Who counts as watching](#how-viewers-earn-points).
- **Points were given offline.** Follow, sub, gift and raid bonuses are always paid, even with **Only while live**.
- **A tier 2 or 3 sub earns like tier 1.** Cuebot has not seen their subscription event since it started.
- **"Thresholds" shows an error.** Use whole numbers separated by commas, like `100, 1000`.
