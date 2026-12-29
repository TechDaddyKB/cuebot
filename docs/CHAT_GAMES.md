# Chat games

The public definition is `Cuebot.Core.ChatGames.ChatGame`. Use `ChatGame.Template(ChatGameKind)` to make a fresh draft,
then call `Problem()` before saving. Store the definitions in `BotProfile.ChatGames` (null when absent).
`ProfileSnapshot.ChatGames` gives the running rules. Cuebot bundles use `TransferBundle.ChatGames`,
`ExportSelection.ChatGameIds` and `TransferKind.ChatGame`. Copies follow renamed games and remapped action IDs.
An import always clears `Enabled` and `AllowSteal`. The remote control steps only inspect or finish a round.
Only a public chat message with a platform message ID can place a bet.

## Mapping from another bot’s profile

The report and import both use `GameMapping`. The import writes validated games to the profile and turns embedded
commands into disabled actions that require approval. Review items identify settings that need attention. Keep the
original backup for these settings. Games with invalid bets, unresolved currencies, conflicting role keys or incomplete
rates stay in the backup. Cuebot never runs a stored expression. Wait for open bets to settle before importing or undoing.

| Source field | Destination or decision |
| --- | --- |
| Type 5, GameType | Require the game command type and a known game number. 3 → Duel, 5 → Heist, 11 → Slots, 12 → Spin, 13 → Steal. Use named ChatGameKind values, never cast the number. |
| ID, Name, IsEnabled | Resolve the source ID through the per-profile ID map to Id. Copy Name. Remember the switch in the report and start with Enabled false. |
| Triggers, IncludeExclamation, Wildcards | One literal trigger with the effective ! prefix → Command. Ask about multiple words, aliases, wildcards or no prefix. Report a collision, including !bet, before enabling. |
| GroupName, Unlocked, IsEmbedded, Actions | Report group membership and non-default editor flags for review. Convert embedded commands to ordinary reviewed actions. Top-level extra actions have no automatic binding. |
| Requirements, currency CurrencyID | Resolve one currency ID to PointsCurrency.VariableName → Currency. Missing, free, multiple or ambiguous currencies need review. |
| RequirementType, MinAmount, MaxAmount | 0 → Bet Fixed, Minimum and Maximum both MinAmount. 1 → Range, Minimum MinAmount and Maximum Int64.MaxValue. 2 → Range, Minimum MinAmount and Maximum MaxAmount. Require positive integer bets. Percentage and All are additional native options. |
| Cooldown Type, IndividualAmount, GroupName | Standard (0) seconds → GameWait. Per person (1) seconds → PersonWait. Preserve named groups, repeated waits and other unmapped requirements for review. A single equivalent minimum starter role can use StarterRole. |
| PlayerSelectionType (Duel and Steal) | 1 → Selection Named, 2 → Random, 3 → Either. Reject zero or unknown flags. Require fresh same-platform speech and leave AllowSteal false. |
| TimeLimit (Duel and Heist), MinimumParticipants (Heist) | Seconds and MinimumPlayers. Require a valid time and a PlayerLimit at least the minimum. Platform, PlayerLimit and safety limits are local choices. |
| Outcome Name, UserRoleProbabilityPayouts, UserRole | GameOutcome.Name and Rates keyed by ChatPermission. Check the dictionary key against the stored role. There a viewer got the highest entry they reached, and VIP (500) stood below subscriber (600 and 601). So Everyone takes entry 100, Vip the highest entry up to 500, Subscriber the highest up to 601 and Moderator the highest up to 800. With ExplicitUserRoleRequirements a viewer reached only the entries of roles they had. Flag roles without an exact equivalent, and VIP rates that differ from the subscriber ones, because a subscribed VIP counts as a VIP in Cuebot. Broadcasters cannot bet. |
| Probability, Payout, ProbabilityExpression | GameRate.Chance is an integer percent. Return is the gross multiplier (1 means the stake). Only a Heist success chance that names one imported viewer balance, such as `$usercoins`, can use ChanceVariable. Its Chance becomes 0, which is what a viewer without points had. Other expressions stay in the backup and get a review item. Clamp a valid override to 0–100. |
| Command on any outcome or embedded command below | Convert the embedded command into an action and use its ID in GameReply.ActionId, including for a single chat reply. Keep absent hooks empty. |
| Spin Outcomes | Ordered Outcomes with Reply and Rates. Every role must total 100. |
| Slots Symbols, Outcomes, outcome Symbols and AnyOrder, FailureCommand | Symbols in order, including repeats. Each Outcomes row has three Symbols, AnyOrder and role returns. Draw three times with replacement and use the first match. Append a final empty-symbol miss with zero return and FailureCommand as Reply. Chance comes from the reels. |
| Duel StartedCommand, NotAcceptedCommand | Started and Refunded. One challenger stake until the named player accepts. |
| Duel and Steal SuccessfulOutcome, FailedCommand | Outcomes[0] has the challenger’s success rates and reply. Outcomes[1] has the complementary chance and FailedCommand reply. The two gross returns are fixed at 2 and 0. The saved Payout was never used, so ignore it. Duel pays the other player on a loss. Steal leaves them whole on a loss. |
| Heist StartedCommand, UserJoinCommand, NotEnoughPlayersCommand | Started, Joined and Refunded. Joined runs its action without a chat line. |
| Heist UserSuccessOutcome, UserFailureCommand | Outcomes[0] for success and Outcomes[1] for failure with complementary chance and zero initial return. Each player uses their own role at entry and variable at closing. |
| Heist NoneSucceedCommand, LowThirdsSucceedCommand, MiddleThirdsSucceedCommand, TopThirdsSucceedCommand, AllSucceedCommand | CrewResults[0..4] respectively. Boundaries are zero, through one third, through two thirds, below all, and all. |

For text, map gamebet to %bet%, gamepayout to %payout% (Duel and Steal use %bet% for that legacy value),
gameallpayout to %totalPayout%, gamewinners to %winners%, gamewinnerscount to %winnerCount%,
gametotalamount to %pot% and gameslotsoutcome to %reels%. The native %payout% is always the actual gross credit.

## Settlement and recovery

These are fictional channel points only. The coordinator takes the command cooldown lock, then the points,
variable save, variable and account-link locks. One snapshot writes both available balances and the open
stake shares to user-variables.json. A failed replacement discards staged changes. Final credits and removal of
the shares use the same operation. A crash before either rename leaves the previous complete state.
Loading returns pending shares to their original accounts before chat starts. Backups do that transformation on
a copy. Transferring a YouTube balance moves its shares in the same snapshot. A deleted balance loses its
claim even if another balance is created under the same ID. The other participants get their own shares back.
Timers wait for bets, and currency identity and maximum edits are refused during bets. Manual deletion still wins.

Effects run after the commit. Chat and external actions may be missed if the process stops then. There is no
retry of those effects. This is a local atomic rename guarantee, not a power-loss or damaged-disk guarantee.
A game that ends at once (Spin, Slots, Steal and an accepted Duel) takes the bet and pays the result in one save.
A Heist or an open Duel saves once per player and once at the end. Each save writes the whole variable file: with
50,000 viewers (11 MB) a debug build needs about 0.1 seconds, and chat waits for it. Raising the player limit or
letting many people bet every second needs a smaller file for bets first.

Text for chat is cut to one message: 200 characters on YouTube and Rumble, 500 elsewhere. Events keep the full list.

## More games

Roulette can add a choice to each entry and share one draw. Bid can replace the current high bid and release the
previous shares in one commit. Hangman, trivia and word games need an answer phase, a deadline and a non-consuming
chat listener. The same coordinator can handle group draws, passing a turn or assigning roles. Persistent pots and
secret puzzles would need additional saved state and their own recovery tests before use.
