# Poll and prediction

The **Poll and prediction** widget shows a running poll on stream: the question, a bar for each choice that grows as
votes come in, and the time left. When the poll ends, the winning choice lights up. It shows predictions (bets on what
happens) the same way.

!!! tip "Where to find it"
    **Overlays** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Poll and
    prediction**. In the [designer](../overlay-designer.md): **+ Add** › **Poll and prediction**. Cuebot's own polls
    are started on the same page, in the panel **Chat poll and prediction (every platform)**.

![The poll widget in the widget editor](../../../assets/screens/widget-poll.png)

## Where the polls come from

| Source | Where you start it |
| --- | --- |
| **Cuebot chat polls and predictions** | **Overlays > Overlays & Widgets**, panel **Chat poll and prediction (every platform)** (buttons **Start poll**, **End poll**, and for predictions **Start**, **Lock bets**, **Pay out**, **Cancel**), or the poll sub-actions. Viewers vote with `!vote 1` on every platform at once, and bet [points](../../chat/points.md) with `!bet 1 500`. |
| **Twitch polls and predictions** | **Platforms > Twitch**, tab **Polls & predictions**, or Twitch itself. |
| **YouTube polls** | YouTube's own live chat polls, started on YouTube or with YouTube's **Create poll** sub-action. |

See [Polls and predictions](../../chat/polls-and-predictions.md) for how to run each one.

The widget shows nothing while no poll runs. It appears when one starts and hides again a while after it ends.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Poll and prediction**. It goes on the left, in the middle,
   560 × 380 pixels on a 1920 × 1080 canvas. Polls with many choices need a taller widget.
2. Click **Edit…** on its row. Pick **Polls from** and **Show**, change the look, and click **Save**.
3. Open the panel **Chat poll and prediction (every platform)** on **Overlays & Widgets**.
4. Type a **Question** and the **Choices, one per line**, then click **Start poll**. The widget appears.
5. Click **End poll** (or let the time run out). The winner lights up.

## Every setting

Click **Edit…** on the widget's row.

![Every settings group of the poll widget](../../../assets/screens/widget-poll-settings.png)

### What it shows

| Setting | What it does | Default |
| --- | --- | --- |
| **Polls from** | **Any platform**, or only **Cuebot chat polls (every platform)**, **Twitch** or **YouTube**. | Any platform |
| **Show** | **Polls and predictions**, **Polls only** or **Predictions only**. Add the widget twice to show polls and predictions in different spots. | Polls and predictions |
| **Keep the result up for (seconds, 0 = until the next one)** | After the poll ends, the result stays this long, then the widget hides. 0 to 3600. | 20 |
| **Numbers** | Next to each choice: **Votes and percent**, **Votes (points for predictions)**, **Percent**, or **None**. | Votes and percent |
| **Show the time left** | A clock (`1:30`) while voting is open, if the poll has a time limit. | on |
| **Show how to vote or bet (Cuebot chat polls)** | A line under the question: "Vote with !vote 1, !vote 2…" for a poll, "Bet with !bet 1 500 (outcome, then points or all)" for a prediction. Only for Cuebot chat polls while voting is open. | on |

Under the question the widget also says **Bets locked** when a prediction is locked, **Winner:** (poll) or **Result:**
(prediction) with the winning choice when it ends, **Ended** when there is no winner, and **Cancelled** when it was
cancelled. Cuebot chat polls number their choices (`1. Horror game`).

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Question size** | 12 to 80 pixels. | 28 |
| **Choice size** | 10 to 60 pixels. | 20 |
| **Text colour** | Colour of the text. | white (`#ffffff`) |
| **Background** | The box behind the poll. | dark, a little see-through (`rgba(16, 18, 24, 0.82)`) |
| **Poll bar colour** | The bars of a poll, and of prediction outcomes 3 and up. | purple (`#9146ff`) |
| **Second prediction outcome colour** | The second bar of a prediction. | pink (`#f5009b`) |
| **First prediction outcome colour** | The first bar of a prediction. | blue (`#387aff`) |
| **Winner colour** | The bar of the winning choice. The other bars fade. | green (`#2bd576`) |
| **Bar track colour** | The empty part of each bar. | see-through white (`rgba(255, 255, 255, 0.12)`) |
| **Corner rounding** | How round the box is, 0 to 40 pixels. | 14 |

## What it reacts to

The widget follows polls and predictions, not alerts. It changes when a poll or prediction starts, gets votes or bets,
is locked, ends or is cancelled, on any source that fits **Polls from** and **Show**. When two fit, it shows the one
that is still open, else the newest. The **Emulate** buttons in the editor do not make polls.

### The vote and bet commands

Viewers vote with `!vote` and bet with `!bet` at first. The panel **Chat poll and prediction (every platform)** shows
the commands in use, and the widget's hint line always uses them. There is also a "numbers vote" option: when it is on,
a chat message that is only a number (`2`) counts as a vote. The commands and the numbers vote have no box in the app
yet; change them with the `update_feature_settings` tool (feature `polls`) of the [MCP server](../../../reference/mcp-tools.md).

## Control it from actions

| Sub-action | What it does |
| --- | --- |
| **Start chat poll** | Starts a Cuebot chat poll, for example from a `!poll` command or a Stream Deck button. |
| **End chat poll** | Ends it and shows the winner. |
| **Start chat prediction** | Starts a prediction with Cuebot points. |
| **Lock, resolve or cancel chat prediction** | Locks the bets, picks the winning outcome, or cancels and refunds. |

Details are in the [polls sub-actions](../../../reference/sub-actions/polls.md), and the poll triggers (**Chat poll
started**, **Chat poll ended**, **Chat prediction started**…) in the [polls triggers](../../../reference/triggers/polls.md).
Twitch's own polls and predictions (**Create poll**, **Create prediction**, **Lock active prediction**...) are on the
[Twitch sub-actions page](../../../reference/sub-actions/twitch.md), and YouTube polls on the
[YouTube sub-actions page](../../../reference/sub-actions/youtube.md).

## Limits

- **Keep the result up for** only works on a page that was open when the poll ended. If OBS loads the overlay after
  the end, the result is not shown.
- Twitch polls and predictions need Twitch connected with the poll and prediction permissions Cuebot asks for. If you
  connected Twitch long ago, reconnect it on **Platforms > Twitch**.
- One widget shows one poll at a time.

## Try it

With no poll running, the preview shows a sample poll ("What should we play next?"), so you can set the look. To see
a real one, start a Cuebot chat poll, then click **Reset** in the editor: the preview loads the poll that runs now.

## Ideas

- **A poll that stays until the next one:** **Keep the result up for** `0`.
- **A quick "which game next?":** an action with a **Command triggered** trigger for `!nextgame` (mods only) and the
  **Start chat poll** sub-action with your games as choices. The widget pops up on its own.
- **Only Cuebot polls:** **Polls from** Cuebot chat polls, so a Twitch poll you run for channel points does not show.

## Something wrong?

- **The widget is empty.** No poll runs, or the poll that runs does not fit **Polls from** and **Show**. It also hides
  once **Keep the result up for** has passed, and after a reload once the poll has ended.
- **A YouTube or Twitch poll does not show.** That platform must be connected in Cuebot (**Platforms**).
- **No "how to vote" line.** It only shows for Cuebot chat polls while voting is open.
- **The third outcome of a prediction is purple.** Outcomes 3 and up use the **Poll bar colour**.
