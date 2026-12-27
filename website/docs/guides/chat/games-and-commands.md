# Games and commands

Cuebot answers a set of **chat commands by itself**, in every chat (Twitch, YouTube, Kick and Rumble), right after you
install it. Viewers can check their [points](points.md), see the leaderboards, give points away, link their accounts
across platforms and play games. You do not need to make actions for any of them. **Example:** Kitsune types
`!points` and Cuebot answers `Kitsune has 1,250 points (rank #3)`.

!!! tip "Where to find it"
    **Community** (left rail) › **Games & Commands**, with three sub-pages listed under it: **Commands**, **Games** and
    **Linked accounts**. Or press ++ctrl+k++ and type "gamble".

![Community > Games & Commands](../../assets/screens/page-games-commands.png)

!!! note "Two kinds of linked accounts"
    The **Linked accounts** here (`!linktwitch`, `!linkkick`…) put a viewer's accounts in **one points wallet**. They do
    nothing for bans. **Identity links** for moderation (`!link CODE`, linked bans, off at first) are a different
    feature with the same name in the app: see [Linked accounts and linked bans](identity-links.md).

## The commands

| Command | What viewers type | What Cuebot says | On at first |
| --- | --- | --- | --- |
| Points balance | `!points`, `!points bob` | `alice has 1,250 points (rank #3) · Twitch 1,000 · Kick 250` | yes |
| Leaderboard (all platforms) | `!top`, `!leaderboard` | `Top points: 1. alice 1,250 · 2. bob 900 · …` | yes |
| Leaderboard (one platform) | `!toptwitch`, `!topkick`, `!topyt` (or `!topyoutube`), `!toprumble` | `Top Twitch points: 1. bob 900 · …` | yes |
| Give points | `!give bob 50` | `alice gave 50 points to bob. alice now has 1,200 points.` | yes |
| Link an account | `!linktwitch`, `!linkkick`, `!linkyt` (or `!linkyoutube`), `!linkrumble` + your name there | See [Linking accounts](#linking-accounts) | yes |
| Unlink an account | `!unlink kick`, or `!unlink` | `alice, your Kick account is unlinked.` | yes |
| Support total | `!support`, `!support bob` | `alice has supported the stream with $52.30: 1,200 bits, 3 gifted subs, $25.33 in Super Chat. Thank you!` | **no** |
| Top supporters | `!topsupporters` | `Top supporters: 1. alice $52.30 · 2. bob $20.00` | **no** |
| Gamble | `!gamble 100`, `!gamble all`, `!gamble 50%` | `alice rolled 87 and won 100 points! Now 1,350 points.` | yes |
| Slots | `!slots 50` | `[ 🍒 🍒 🔔 ] alice got a pair and won 25 points. Now 1,275 points.` | yes |
| Duel | `!duel bob 100` | `bob beat alice in a duel and won 100 points!` | yes |
| Accept a duel | `!accept` | (the duel starts) | yes |

Wherever a command takes an amount, viewers can type a number (`250`, `1,500`, `2k`), `all`, or a part of their
balance like `50%`.

Rules for every built-in command:

- The command word must be the **first word** of the message. `hey !points` does nothing.
- `!give`, `!duel` and `!points name` only find viewers **on the same platform** who chatted before. Otherwise Cuebot
  says it does not know them yet.
- A command used during its wait gets **no answer**. The wait starts even when the viewer typed it wrong.
- They answer your bot account too. Only messages sent from Cuebot itself are skipped.

The **support** commands are off at first because they show how much money people gave. Turn them on if you want a
money leaderboard in chat. They use the [Top spenders](top-spenders.md) list and its prices for bits, Kicks and subs.
**Support counts** sets the period they add up (all time at first, or this stream, this week…).

![The Commands sub-page](../../assets/screens/tab-games-commands-commands.png)

### Changing a command

Each command has a card: the commands on the **Commands** sub-page, the games (**Gamble**, **Slots**, **Duel** and
**Accept a duel**) on the **Games** sub-page. Click a card to open it:

![The Gamble card: the switch On, the word !gamble, Everyone, Wait 0, Per viewer 30, and the replies win, jackpot, lose, usage, notEnough and limits](../../assets/shots/chat/card-games-commands-gamble.png)


- **The switch** turns it on or off.
- **The words** that run it. Put several with commas, like `!top, !leaderboard`. Rename `!points` to `!cookies` if
  your money is called cookies.
- **Who may use it**: **Everyone**, **Subscriber**, **Vip**, **Moderator** or **Broadcaster** (you). Each one lets in
  the roles above it too. Groups do not work here; for that, make your own command.
- **Wait**: seconds before anyone can use it again. **Per viewer**: seconds before the same person can use it again.
  `!top` waits 10 seconds at first, so chat does not fill up with leaderboards.
- **Replies**: what Cuebot says, one line per situation (`self`, `unknown`, `win`, `lose`…). Words in braces are
  filled in: `{user}` is who typed it, `{balance}` their points, `{target}` the person they named, and so on. Leave a
  line empty and Cuebot says nothing in that case. **Reset replies** puts them back.

Above the cards on the **Commands** sub-page, **Currency** picks which of your
[currencies](points.md#the-name-of-your-money) the commands and games use, **Leaderboard size** how many people the
leaderboards list, and **Support counts** the period the support commands add up.

### Your own command wins

If you make a command on **Chat > Chat Commands** with the same word, like your own `!points`, your command runs and
Cuebot stays quiet for that word. Nothing you made before stops working.

## Linking accounts for points { #linking-accounts }

Many viewers watch on more than one platform. Linking puts their accounts in **one wallet**: their points add up,
they can spend them anywhere, and they are one person on `!top` and `!topsupporters`. What they earn still lands on
the platform where they earned it, so `!toptwitch` and the other platform boards stay fair.

Both accounts have to agree, so nobody can link someone else's account:

1. On Twitch, alice types `!linkkick alice_k` (her name on Kick).
2. Cuebot answers: *alice, to finish: as alice_k in Kick chat, type !linktwitch alice within 10 minutes.*
3. On Kick, alice_k types `!linktwitch alice`.
4. Both chats see: *Linked! alice (Twitch) + alice_k (Kick) now share 1,250 points.*

It works in either order, and a viewer can link all four platforms one at a time. A wallet holds one account per
platform: to switch to another Kick account, `!unlink kick` first.

When a viewer spends, Cuebot takes the points from the platform they are typing on first, then from their other
accounts. `!unlink kick` takes the Kick account out again; each account keeps the points that are in it then.

### Linking by hand

On the **Linked accounts** sub-page you see every linked viewer with their total. **Unlink** separates them again. To link
two accounts yourself (for a viewer who asks you), pick the two platforms, type both names and click **Link**. Both
accounts must have chatted before, so Cuebot knows them. **A request waits** sets how many minutes a viewer has to
finish a link from the other chat: 1 to 1440 minutes, 10 at first.

![The Linked accounts sub-page](../../assets/screens/tab-games-commands-linked-accounts.png)

## Games

Games let viewers bet the points they earned. Points are not money, and nobody can buy them, so these are just for fun.

### Gamble

`!gamble 100` rolls a number from 1 to 100:

- **Rolls 56 to 98**: the bet doubles. alice bets 100, gets 200 back, and is 100 up.
- **Rolls 99 or 100** (2 in 100): **jackpot**, the bet triples.
- **1 to 55**: the bet is lost.

So 45 rolls in 100 win, and 2 of those 45 are jackpots.

### Slots

`!slots 50` spins three reels of symbols (`🍒 🍋 🔔 ⭐ 💎 7️⃣`):

- **Three of a kind** pays back 10 times the bet.
- **A pair** pays back 1.5 times the bet. Keep this at 1 or more: below 1, a pair says "won" but pays less than the
  bet.
- **Nothing matching**: the bet is lost.

### Duel

`!duel bob 100` challenges bob on the same platform. bob has 60 seconds to type `!accept`. Then both bets are taken, a
coin flip picks the winner, and the winner gets both. If bob does not answer in time, nothing happens and nobody pays.

- alice needs the points when she challenges, and again when bob accepts. If she spent them in between, the duel is off.
- bob can have only one duel waiting at a time.

### The rules

In the **Rules** card on the **Games** sub-page:

| Setting | Starts at | Means |
| --- | --- | --- |
| **Smallest bet** | 10 | The fewest points a viewer can bet. |
| **Largest bet (0 = any)** | 0 | The most a viewer can bet at once. 0 means no limit, so `!gamble all` works. |
| **Duel wait (s)** | 60 | How long a duel waits for `!accept`. |
| **Gamble win %** | 45 | The chance that `!gamble` pays out. |
| **Jackpot % (part of the win %)** | 2 | Out of 100 rolls, how many are jackpots (triple instead of double). They are the highest winning rolls, so this is never more than the win %. |
| **Slots: 3 of a kind ×** | 10 | What three matching reels pay back, times the bet. |
| **Slots: a pair ×** | 1.5 | What two matching reels pay back, times the bet. |
| **Slot symbols (separated by spaces)** | 🍒 🍋 🔔 ⭐ 💎 7️⃣ | The reels' pictures. Fewer symbols make matches more likely. |

Under the rules, Cuebot works out how much each game pays back on average. At first `!gamble` pays back about 92% of
bets and `!slots` about 90%, so the house slowly wins and points stay worth something. Over 100% means viewers win
points on average. **Reset rules** puts everything back.

Each game also has a **Per viewer** wait (30 seconds at first), so one person cannot fill your chat with spins.

![The Games sub-page](../../assets/screens/tab-games-commands-games.png)

## Something wrong?

- **A command gets no answer.** It is off, the viewer is still in its wait (waits are silent), the word was not the
  first word, or you made your own command with the same word (yours wins).
- **"I don't know bob yet"**: bob has not chatted on that platform yet, or is on another platform.
- **`!support` does nothing.** The support commands are off at first. Turn them on in their cards.
- **The odds line says over 100%.** Viewers win points on average with your rules. Lower **Gamble win %** or the slots
  payouts, or click **Reset rules**.
