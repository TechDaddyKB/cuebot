# StreamElements

Cuebot connects to StreamElements for tips, merch and loyalty store redemptions, and for much more: tip moderation,
going live, session data (goals, latest follower...), the StreamElements chatbot, contests, giveaways, song requests
and your StreamElements overlays. Example: CozyCass tips $5, a moderator approves it, and Cuebot thanks her in chat.
It does all of this on top of whatever else you use; your StreamElements overlays and settings keep working.

!!! tip "Where to find it"
    **Connect** (left rail) › **Donations** › **StreamElements** in the **Services** list. Or press ++ctrl+k++ and type
    "donations".

![Connect > Donations with StreamElements picked: the JWT token and Overlay Token boxes, the tick boxes, Connect, Send test event and Replay last tip](../../assets/shots/donations/connect-donations-streamelements.png)

## Set it up

1. Copy your **JWT token** from StreamElements (see [On the StreamElements side](#on-the-streamelements-side)).
2. In Cuebot, click **Connect** in the left rail, then **Donations**.
3. Click **StreamElements** in the **Services** list.
4. Paste the token into the **JWT token** box. The line below it shows the saved token as dots.
5. Click **Connect**. The status line says "Connected to StreamElements as *YourName* (Twitch) (Astro)".
6. The **Channel:** line shows the channel and its platform, like *Channel: CozyCass (Twitch)*.
7. Pick **tip** in the list and click **Send test event** to try your actions. Nothing is sent to StreamElements.

!!! tip "One token per platform account"
    A StreamElements token belongs to one platform account. If Twitch, YouTube and Kick are linked to your
    StreamElements account, copy the token while switched to the account whose events you want. If the **Channel:**
    line shows the wrong platform, copy the token again from the right account.

**No JWT?** You can paste the **Overlay Token** instead. It only receives events: points, store, bot and the other
steps need the JWT. With only the Overlay Token, the status ends in "(Astro, Overlay Token)". StreamElements does not
document which events the Overlay Token may read.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **JWT token** | The secret code that lets Cuebot hear your tips and use the steps. Hidden as dots. | empty |
| **Overlay Token (optional, only if you do not want to use the JWT)** | Used only when no JWT is saved. Events only. Hidden as dots. | empty |
| **Channel:** | Shows the channel the token belongs to (not a setting). | |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | ticked |
| **Wait for tip approval (tips a moderator rejects never run your tip actions)** | A tip runs your **Tip** actions only once StreamElements' tip moderation allows it. See [Tip moderation](#tip-moderation). | ticked |
| **Also publish relayed platform activities (follows, subs, cheers, raids, Super Chats)** | Also runs the "Relayed …" triggers. Leave it off if Twitch or YouTube is connected to Cuebot directly, or they run twice. | off |
| **Also receive chat through StreamElements (for X chat)** | Gets the four StreamElements chat triggers. Reconnect after changing it. | off |
| **Use the legacy realtime socket (deprecated, may stop working)** | An older way to connect that StreamElements no longer documents. Leave it off. If it fails 3 times in a row, Cuebot switches back to the normal one. | off |
| **Connect** / **Disconnect** | Starts or stops listening. Your settings stay. | |
| **Send test event** | A pretend **tip**, **merch** or **redemption** inside Cuebot. | |
| **Replay last tip** | Asks StreamElements to send your newest real tip again, so the whole way from StreamElements to your actions is tested. | |

### Nothing arrives?

- YouTube events only arrive when **your** YouTube account and the **viewer's** are public, and YouTube can take a few
  hours to report some of them.
- StreamElements has ended SE.Pay. Card tips now go through Stripe, which you set up on StreamElements; PayPal tips stay
  as they are. Money still in SE.Pay can be withdrawn until 31 December 2026.
- Click **Replay last tip**: StreamElements sends your newest real tip again (not only Cuebot's local **Send test
  event**).
- Leave **Use the legacy realtime socket** off.

## Tip moderation

With **Wait for tip approval** ticked (the default), a tip runs your **Tip** actions only once StreamElements' tip
moderation allows it:

| What happens | Trigger |
| --- | --- |
| The tip is allowed (or you do not moderate tips) | **Tip** (`%tipApproved%` = allowed) |
| The tip waits for a moderator | **Tip waiting for approval**, then **Tip** once allowed |
| A moderator rejects the tip | **Tip rejected**; **Tip** never runs |

If StreamElements says nothing about a tip's moderation within 5 seconds, the tip runs anyway with `%tipApproved%` =
unknown. Cuebot holds at most 200 tips that wait for a moderator. Untick the box to run tips at once (a tip already
known to be rejected still does not run). Cuebot never copies the donor's e-mail or location into variables.

## Triggers

All are under **StreamElements** when you add a trigger. Every variable is in the
[StreamElements trigger reference](../../reference/triggers/streamelements.md).

**Tips, merch and the store**

| Trigger | Runs when | Main variables |
| --- | --- | --- |
| **Tip** | A tip arrives (and is allowed, with tip moderation). | `%user%`, `%amount%`, `%currency%`, `%formattedAmount%`, `%message%`, `%tipId%`, `%tipApproved%`, `%approvedBy%`, `%isBackfill%` |
| **Tip waiting for approval** | A tip waits for a moderator. | `%user%`, `%amount%`, `%formattedAmount%`, `%message%`, `%tipId%`, `%tipApproved%` |
| **Tip rejected** | A moderator rejects a tip. | `%user%`, `%amount%`, `%formattedAmount%`, `%message%`, `%tipId%`, `%approvedBy%` |
| **Merch** | Someone buys from your StreamElements merch store. | `%user%`, `%product%`, `%amount%`, `%formattedAmount%`, `%merchQuantity%`, `%message%`, `%isBackfill%` |
| **Store redemption** | A viewer spends loyalty points in your store. Setting **Item name** (empty: any item). | `%user%`, `%item%`, `%cost%`, `%message%`, `%redemptionId%`, `%userInput%`, `%isBackfill%` |

**Tip**, **Tip waiting for approval**, **Tip rejected** and **Merch** have **Minimum amount**, **Maximum amount (0 = no
limit)**, **Currencies** and **Include test events**. **Store redemption** has **Include test events**. **Tip**,
**Merch** and **Store redemption** also have an **Include … fetched after a reconnect** box (see
[Missed tips](#missed-tips-after-a-reconnect)).

**Your stream and StreamElements**

| Trigger | Runs when | Setting (empty: any) |
| --- | --- | --- |
| **Stream went live** / **Stream went offline** | StreamElements sees your stream start or end. `%isLive%` is True or False. | |
| **Session value changed** | A session value changes, like the tip goal. | **Session key**, like `tip-goal, follower-session` |
| **Session reset** | The session is reset. | |
| **Overlay control used** | Someone paused, skipped or muted alerts. | **Action**: `pause`, `unpause`, `mute`, `unmute`, `skip`, `playNext`, `emptyHypeCup`, `reload` |
| **Overlay changed** | One of your StreamElements overlays was saved. Cuebot also offers to import it again on the **Overlays** page. | |
| **Overlay broadcast** | An overlay event like `!kappagen` fires. | **Event name**, like `emotesplosion-kappagen` |
| **Chatbot counter changed** | A chatbot counter changes. | **Counter**, like `deaths` |
| **Chatbot modded or banned** | The StreamElements bot was modded or banned. | |
| **Contest bet placed** / **Contest winner picked** | Contest events. Both set `%contestId%`. | |
| **Contest state changed** | A contest changes state. | **State**: `created`, `running`, `closed`, `completed`, `refunded` |
| **Giveaway entry** / **Giveaway winner** | Giveaway events. | |
| **Giveaway state changed** | A giveaway changes state. | **Event**: `start`, `complete`, `close`, `refund`, `refund-entry` |
| **Song request event** | Something happens in song requests. | **Event**, like `queue.add, play, pause, song.next, volume` |
| **Viewer queue event** | Something happens in the viewer queue. | **Event**: `queue.created`, `queue.updated`, `queue.deleted`, `member.enqueued`, `member.selected`, `member.removed` |
| **Emote combo broken** | An emote combo ends. | **Minimum combo** (a number) |
| **Pyramid completed** | Someone finishes an emote pyramid. | **Minimum width** (a number) |
| **Connected** / **Disconnected** | Cuebot connects to or loses StreamElements. | |

Settings with a list take several values with commas. Capital letters do not matter.

**Chat through StreamElements** (only with **Also receive chat through StreamElements** ticked): **Chat message
(through StreamElements)** (setting **Platforms**, like `X, Twitch`), **Chat message deleted**, **Chat timeout or ban**
and **Chat cleared**. Your platforms' own chat already comes in through Cuebot's Twitch, YouTube and Kick connections,
so this is mostly useful for **X** chat.

**Relayed activities** (only with **Also publish relayed platform activities** ticked):

| Trigger | Setting |
| --- | --- |
| **Relayed follow**, **Relayed subscriber**, **Relayed YouTube membership**, **Relayed community gift** | |
| **Relayed cheer** | **Minimum bits** |
| **Relayed raid** | **Minimum viewers** |
| **Relayed Super Chat**, **Relayed charity donation** | amount settings |
| **Relayed host (legacy, never sent)** | Never runs: Twitch removed hosting in 2022. Kept so older actions load. |
| **Other relayed activity** | **Activity type**, like `hypetrainStart` |

Every other activity type runs **Other relayed activity** with `%activityType%`, and every detail StreamElements sends
is a variable `%data.<name>%`:

| Activity type | Typical details |
| --- | --- |
| `cheerPurchase`, `channelPointsRedemption` | `%data.amount%`, `%data.message%` |
| `hypetrainStart`, `hypetrainProgress`, `hypetrainEnd` | `%data.amount%`, `%data.level%` (when sent) |
| `giveaway`, `purchase`, `event` | `%data.amount%`, `%data.message%` |
| `elixir` (Kick), `stars` (Facebook), `fan`, `supporter`, `share`, `videolike` | `%data.amount%` |
| `sponsorship`, `sponsorshipPassive` | `%data.amount%`, `%data.tier%` |

## Missed tips after a reconnect

When the connection drops and comes back without resuming (with the JWT token), Cuebot asks StreamElements for the
tips, merch and store redemptions made in between and runs them. They carry `%isBackfill%` = True, and the **Tip**,
**Merch** and **Store redemption** triggers have an **Include … fetched after a reconnect** box (ticked) if you would
rather skip them. One already heard live never runs twice. Event lists, goals and totals count them; the alert box
does not pop them up (see [Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)).

## Variables StreamElements keeps for you

- `~seIsLive~` is true while StreamElements sees your stream live (any platform). **Stream went live** and
  **Stream went offline** run when it changes.
- Session data becomes globals named `se.<key>.<field>`. The key is written as one word: each dash is removed and the
  next letter becomes a capital, so `tip-session` becomes `tipSession`. Examples: `~se.tipSession.amount~`,
  `~se.followerLatest.name~`, `~se.tipGoal.amount~`. They are filled when Cuebot connects and kept up to date;
  **Session value changed** and **Session reset** run when they change. The keys are those of StreamElements'
  session data reference (`tip-session`, `follower-latest`, `cheer-month`, `subscriber-goal`...).

## Steps you can use in actions

All of them are under **StreamElements** in the step list and need the JWT. See the
[StreamElements step reference](../../reference/sub-actions/streamelements.md).

- **Chatbot:** send a chat message as the StreamElements bot, mute or unmute it, check its status, read a counter
  (like `deaths`), turn a timer or command on or off.
- **Overlays:** pause or play the alert queue, mute or unmute, reload every StreamElements overlay.
- **Replay the latest activity:** asks StreamElements to send your newest tip, merch, redemption, cheer, subscriber,
  follow or raid again (like the **Replay last tip** button). Sets `%seReplayedId%`.
- **Session:** set a session value (for example the tip goal's amount), reset the session.
- **Points:** get, add, rank, reset one viewer, give points to many viewers at once, reset everyone's points, the
  current, all-time and watch-time leaderboards. Loyalty is not available on YouTube channels.
- **Tips:** latest tips (rejected and unapproved ones are left out), tips waiting for approval, tip and cheer
  leaderboards for all time, this month, this week or this stream, and **Add a tip to StreamElements** for a
  donation that came in elsewhere (so goals and leaderboards count it; no money moves).
- **Loyalty store:** get an item, turn it on or off, change its cost or stock, complete or refund a redemption
  (`%redemptionId%` from the **Store redemption** trigger), list pending redemptions. StreamElements may leave the id
  out of the trigger; then list the pending redemptions first and use `%seRedemption0Id%`.
- **Contests and giveaways:** create a contest, start, close, pick the winner or refund it; start, close, draw,
  complete, reopen or refund a giveaway. Without an id these steps only touch the **active** contest or giveaway. When
  none is active, picking a winner or refunding also works for one you already closed, if it is the only closed one.
  Otherwise they do nothing and say so: fill in the id (`%contestId%` from the contest triggers, `%giveawayId%`
  from **Giveaway state changed**).
- **Song requests:** play or pause, what is playing or next, the queue, add or remove a song.

Script functions: [streamelements.*](../../reference/script-functions/streamelements.md).

## On the StreamElements side

You need a free StreamElements account with your Twitch, YouTube or Kick account linked. As StreamElements'
[WebSocket docs](https://docs.streamelements.com/websockets) describe:

1. Log in to [streamelements.com](https://streamelements.com) and open your dashboard.
2. If several platforms are linked, switch to the account whose events you want.
3. Click your **avatar** (top right) and choose your **channel name**.
4. Pick the channel, and copy the **JWT token**. You may have to click **Show secrets** to see it.

The page is usually at [streamelements.com/dashboard/account/channels](https://streamelements.com/dashboard/account/channels)
(this address comes from StreamElements users; StreamElements' docs only give the clicks above). The **Overlay Token**
is usually on the same page, but StreamElements does not document that. Keep both private: anyone with the JWT can act
as your channel.

Loyalty (points and the store) is not available on YouTube channels.

## Something wrong?

| Problem | What to do |
| --- | --- |
| "Enter your StreamElements JWT token (or Overlay Token) first." | Paste the JWT into **JWT token**, then click **Connect**. |
| "StreamElements rejected the JWT token…" | Copy it again from StreamElements (it changes when you reset it), and click **Connect**. |
| The **Channel:** line shows the wrong platform | Copy the token again while switched to the right account on StreamElements. |
| No YouTube events | Your YouTube account and the viewer's must be public. YouTube can also be hours late. |
| Card tips do not arrive | StreamElements has ended SE.Pay. Set up Stripe for your tips on StreamElements. |
| Points, store or bot steps fail | They need the JWT; the Overlay Token is not enough. |
| A tip runs late or with `%tipApproved%` = unknown | StreamElements did not say within 5 seconds whether the tip was allowed. |
| Follows or subs run twice | Untick **Also publish relayed platform activities**. |
| A step that sets a session value, completes a redemption or creates a contest fails | StreamElements does not document these requests fully. Please report it. |

!!! warning "Partly checked"
    The connection was checked against a real account earlier. The new topics, the tip
    moderation flow and the write steps (store, contests, giveaways, song requests, session values, timers and
    commands) follow StreamElements' public documentation and are tested against recorded examples, but have not
    been run against a real account yet. Some request bodies are not documented by StreamElements (setting a session
    value, completing a redemption, creating a contest); please tell us if one fails.
