# Polls and predictions

A **poll** lets chat vote on a question, like "Which game next?". A **prediction** lets viewers bet points on what
happens, like "Will I beat the boss?". There are three kinds:

| Kind | Works on | Votes and bets with | Where |
| --- | --- | --- | --- |
| [Cuebot's own](#cuebots-own-polls-and-predictions-every-platform) | Every platform at once | `!vote` and `!bet` in chat, [Cuebot points](points.md) | **Overlays** › **Overlays & Widgets** |
| [Twitch's own](#twitchs-own-polls-and-predictions) | Twitch only | Twitch's poll and prediction boxes, Twitch channel points | **Platforms** › **Twitch** › tab **Polls & predictions** |
| [YouTube's own](#youtubes-own-polls) | YouTube only | YouTube's poll in the live chat | Actions only |

Kick and Rumble have no polls for apps, so use Cuebot's own there.

## Cuebot's own polls and predictions (every platform)

!!! tip "Where to find it"
    **Overlays** (left rail) › **Overlays & Widgets** › the box **Chat poll and prediction (every platform)**. Click
    its title to open it. ++ctrl+k++ does not find this box.

![Overlays & Widgets with Chat poll and prediction (every platform) open: Poll with Question, Choices and Start poll; Prediction (Cuebot points) with Question, Outcomes, Start, Lock bets, Winner, Pay out and Cancel](../../assets/shots/chat/overlays-overlays-widgets.png)

!!! warning "Cuebot's polls and predictions say nothing in chat"
    Cuebot writes **nothing** in chat for its own polls and predictions: not when they start, not for a vote or a bet,
    and not the result. Tell your viewers yourself, show the [Poll widget](../overlays/widgets/poll.md), or make an
    action (see [Announce it in chat](#announce-it-in-chat)).

### Run a poll

1. Type the **Question**, like `Which game next?`.
2. Type the **Choices**, one per line (2 to 10, all different).
3. Set the seconds (60 at first). 0 keeps voting open until you click **End poll**.
4. Click **Start poll**.
5. Viewers type `!vote 2`, or `!vote` and the choice's text, like `!vote Mario Kart`.
6. Voting ends when the time is up, or when you click **End poll**.

A viewer has one vote. Voting again replaces their old vote.

### Run a prediction

1. Type the **Question** and the **Outcomes**, one per line (2 to 10).
2. Set the seconds (120 at first). 0 keeps betting open until you click **Lock bets**.
3. Click **Start**.
4. Viewers bet with `!bet 1 500`: the outcome's number (or its text), then the points. `!bet 1 all` bets everything.
5. Click **Lock bets** before you know the result. Betting also locks when the time is up.
6. Pick the **Winner** and click **Pay out**. Or click **Cancel** to give everyone their points back.

Rules for bets:

- The amount is a whole number or `all`. `50%` and `2k` do not work here (they do in the [games](games-and-commands.md)).
- A viewer can add to their bet, but never switch to another outcome.
- The points are taken when they bet.

How the pot is paid out:

- Everyone who bet on the winner shares the **whole pot**, by how much each of them bet, rounded down.
- A winner never gets back less than they bet.
- If **nobody** bet on the winner, every bet is lost. Nobody gets points back.

**Example:** CozyCass bets 100 and Kitsune 300 on "Yes"; Night Owl bets 400 on "No". "Yes" wins. The pot is 800, so
CozyCass gets 200 and Kitsune 600.

### Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Vote word** | What viewers type to vote, like `!vote 2`. | `!vote` |
| **Bet word** | What viewers type to bet, like `!bet 1 500`. | `!bet` |
| **A number alone votes** | While a poll runs, a message that is only a number (`2`) is a vote. | Off |
| Poll: **Question**, **Choices** | The question, and the answers one per line. | Empty |
| Poll: seconds | How long voting stays open (0 to 3600). 0: until **End poll**. | 60 |
| Prediction: **Question**, **Outcomes** | The question, and the results one per line. | Empty |
| Prediction: seconds | How long betting stays open (0 to 3600). 0: until **Lock bets**. | 120 |
| **Winner** | The outcome that really happened, for **Pay out**. | |

The panel uses your default points currency. To bet another currency, start the prediction from an action with the
**Start chat prediction** sub-action and pick it there.

A running poll and prediction survive a restart of Cuebot, bets included.

### Announce it in chat

1. Go to **Automation** › **Actions** and click **+ New action**.
2. Click **+ Trigger**, pick **Polls › Chat poll started** and click **Add**.
3. Add **Send chat message (any platform)**, like `Poll: vote with !vote 1, !vote 2...`.

Do the same with **Chat poll ended**, **Chat prediction started**, **Chat prediction locked**, **Chat prediction
resolved** and **Chat prediction cancelled**. See [Polls triggers](../../reference/triggers/polls.md) for what each
one gives your action.

Actions can also run polls: **Start chat poll**, **End chat poll**, **Start chat prediction** and **Lock, resolve or
cancel chat prediction**. Note that their times start at 60 seconds (poll) and 120 seconds (prediction), like the
panel. See [Polls sub-actions](../../reference/sub-actions/polls.md).

## Show it on stream

Show it with the [**Poll and prediction** widget](../overlays/widgets/poll.md) on your [overlay](../overlays/overlays.md).
It shows Cuebot's own, Twitch's and YouTube's polls.

## Twitch's own polls and predictions

!!! tip "Where to find it"
    **Platforms** (left rail) › **Twitch** › tab **Polls & predictions** › cards **Poll** and **Prediction**. Or press
    ++ctrl+k++ and type "prediction".

![Platforms > Twitch > Polls & predictions](../../assets/screens/twitch-polls.png)

These use Twitch's built-in polls and predictions, with Twitch channel points.

**Poll:**

1. Type the **Question** (up to 60 characters).
2. Type the **Choices**, one per line (2 to 5, up to 25 characters each).
3. Set **Duration (seconds)** (15 to 1800).
4. Optional: **Channel points per extra vote**. Viewers get one free vote and can buy more with channel points. 0 means
   no extra votes.
5. Click **Start poll**.
6. **End** stops it and shows the result. **End and hide** stops it without showing the result. **Show latest** looks
   up your latest poll.

**Prediction:**

1. Type the **Question** (up to 45 characters) and the **Outcomes**, one per line (2 to 10, up to 25 characters each).
2. Set **Submission window (seconds)** (1 to 1800).
3. Click **Start prediction**.
4. Click **Lock** to close betting early.
5. Pick the **Winning outcome** and click **Resolve**. This cannot be undone. **Cancel (refund)** gives the channel
   points back instead.

### On the Twitch side

- Polls and predictions need a **Twitch Affiliate or Partner** channel, and predictions need **Channel Points** turned
  on. Without that, Twitch refuses them.
- Cuebot needs the Twitch permissions for polls (`channel:manage:polls`) and predictions
  (`channel:manage:predictions`).
- The limits above are Twitch's. See Twitch's [polls](https://dev.twitch.tv/docs/api/reference/#create-poll) and
  [predictions](https://dev.twitch.tv/docs/api/reference/#create-prediction) reference.

## YouTube's own polls

YouTube has polls in its live chat. Cuebot can start and end them from an action, and shows them in the Poll widget and
the YouTube **Poll started**, **Poll updated** and **Poll closed** triggers.

1. Make an action with the YouTube sub-action **Create poll**.
2. Type the **Question** and the **Options**, one per line (2 to 4).
3. End it with the sub-action **End poll** (leave the id empty for the poll that is running).

YouTube allows a question of up to 100 characters and options of up to 35 characters, while you are live. See
[YouTube sub-actions](../../reference/sub-actions/youtube.md) and YouTube's
[live chat messages reference](https://developers.google.com/youtube/v3/live/docs/liveChatMessages).

## Something wrong?

- **Viewers do not know a poll is running.** Cuebot's own polls stay quiet in chat: [announce it](#announce-it-in-chat)
  or show the widget.
- **A `!bet` does nothing.** Betting is locked, the viewer typed `50%` or `2k`, bet on another outcome before, or does
  not have the points.
- **Your own `!vote` command answers too.** While a Cuebot poll runs, both react. Change the **Vote word**, or turn your
  command off during polls.
- **Twitch: "Sign in to Twitch again and allow …"**: go to **Platforms** › **Twitch** › tab **Settings**, tick the poll
  and prediction permissions, then sign in again on the **Accounts** tab.
- **Twitch refuses the poll.** Your channel is not Affiliate or Partner, Channel Points are off (predictions), or
  another poll or prediction is still running.
- **Twitch: an outcome is too long.** Choices and outcomes can be at most 25 characters.
