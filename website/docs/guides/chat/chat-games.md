# Chat games

Add Spin, Slots, Duel, Steal or Heist to your chat. Players use your fictional [Cuebot points](points.md).
They have no cash value. Never use money or prizes worth money.

## Add your first game

1. Open **Community › Chat games**. Pick **Spin** and click **Add from template**. No games start on their own.
2. Choose a command and a points variable. Use the name under **Points variable** for your chosen currency.
   If a command is taken, choose another one. **!bet** usually belongs to [predictions](polls-and-predictions.md).
3. Pick a bet and set the limits. Waits are in seconds. The game wait applies to starting another round.
   The player wait follows linked accounts and protects a Steal target too.
4. Under **Results for**, pick each role to check its chances and returns. Click **Try it 1,000 times**.
   This uses pretend bets and the listed chances. It sends nothing and runs no actions.
5. Turn the game on and click **Save game**. Ask a viewer to type `!spin 50`.

Each player can enter once per round, including across linked accounts. **Range** accepts an amount,
a percentage like `25%` or `all`. **Fixed** takes the minimum. **Percentage** takes the chosen share of the
balance, rounded down. **All** takes the balance. For these last three, leave the amount out of chat.
The minimum and maximum still apply. A bet outside them is refused.

## Bringing games over from another bot

Spin, Slots, Duel, Steal and Heist start **off**. Check each game’s command, currency, waits, chances and returns.
Read and approve its reply actions before switching them on. Steal also needs your separate permission to take points.

Subscribers and VIPs could have different chances and returns before. Cuebot keeps both and asks you to check them,
because someone can be both here. A game’s word can also belong to a command. Cuebot tells you before you switch either on.

Keep the original backup. If a bet or payout is unclear, the game stays there and the report tells you what to check.
Cuebot never runs a formula from the backup. Heist can read one viewer balance for a chance. Otherwise the game
uses the saved percentage. Finish or cancel open rounds before importing or undoing a move.

## What happens in chat

| Game | Example | What happens |
| --- | --- | --- |
| Spin | `!spin 50` | One result is drawn from the player's chances. |
| Slots | `!reels 50` | Three separate draws. The first matching row pays. **Any order** still needs the right number of each symbol. |
| Duel | `!challenge @Rae 50` | Rae must type `!challenge` before time runs out. The winner gets both bets. |
| Steal | `!steal @Rae 50` | Tick the extra permission first. A win takes 50 from Rae. A loss costs the player 50 and leaves Rae's balance alone. |
| Heist | `!heist 50` | The first player starts the clock. Each player can bet a different amount. If too few join, everyone gets their points back. |

Duel and Steal can pick a random player if you choose **Random** or **Either** and leave out the name.
Only someone who spoke in that chat in the last five minutes and can cover the bet qualifies.
Cuebot skips the streamer, bots, excluded viewers and messages without a reliable viewer and message ID.
A Duel invitation can expire without costing anyone points. Steal needs no acceptance, so explain it before turning it on.

## Check the odds

The highest role applies, from everyone through subscriber and VIP to moderator. Each role's chances must add
up to 100%. Slots uses the symbols to work out the odds. In Heist you can enter a viewer variable name such as
`luck` for the chance of success. Cuebot reads each player's own whole number at the end, limits it to 0 through
100 and uses the listed chance if the value is missing or unreadable.

A return of 2 gives 100 back on a bet of 50, including the bet. Half back on 51 gives 25.
The average shows the share returned over many bets before rounding, viewer overrides and balance limits.
A prize can only fill the balance to its limit. If both bets won't fit in a Duel or Steal, Cuebot returns them instead.

## Messages, actions and refunds

Use `%user%`, `%targetName%`, `%bet%`, `%payout%`, `%balance%`, `%reels%`, `%winner%` or `%totalPayout%`.
Pick an action beside a result to run it too. A Heist sends an opening message and one crew result.
A long message is cut to one chat message (200 characters on YouTube and Rumble, 500 elsewhere).
Player actions still run separately. Avoid sending a chat reply from every player's action in a large crew.

**Close now** finishes a round. **Refund bets** cancels it. You can also use the
[chat game steps](../../reference/sub-actions/chat-games.md) and [triggers](../../reference/triggers/chat-games.md).
Include `%roundId%` in a delayed step so it cannot close a later round.

Cuebot returns unfinished bets when you close or switch profiles, or the next time you start after a crash.
A scheduled points reset waits. Erasing a balance by hand erases that account's open bet too.
Finish the round before changing the currency or its highest balance.

**Import / Export** shares the rules and selected actions without players or bets. Imported games start off.
Check the command, points and actions before turning one on. The built-in [Games and commands](games-and-commands.md)
keep their own settings.
