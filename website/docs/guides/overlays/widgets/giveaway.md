# Giveaway

The **Giveaway** widget shows your giveaway on stream: the prize, how to enter ("Type !join to enter"), how many people
entered, the newest entrants and the time left. When you draw, the names spin like a slot machine, slow down and stop
on the winner.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Giveaway**. In
    the [designer](../overlay-designer.md): **+ Add** › **Giveaway**. The giveaway itself is on **Community** (left rail) ›
    **Giveaways & Store**, card **Giveaway**. Or press ++ctrl+k++ and type "giveaway".

![The giveaway widget in the widget editor](../../../assets/screens/widget-giveaway.png)

## Where the giveaway comes from

From Cuebot's giveaway on **Community > Giveaways & Store**, which viewers enter in chat on every platform. You set the
prize, the join command, the ticket cost and the timer there, and you close entries and draw the winners there. See
[Giveaways](../../chat/giveaways.md).

![The Giveaway card on Community › Giveaways & Store, with the prize, the join command and the buttons](../../../assets/shots/chat/card-giveaways-store-giveaway.png)

The widget shows nothing while no giveaway runs. It appears when you click **Open giveaway**.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Giveaway**. It goes at the bottom in the middle,
   600 × 280 pixels on a 1920 × 1080 canvas.
2. Click **Edit…** on its row, change the look if you like, and click **Save**.
3. Go to **Community > Giveaways & Store** and open the **Giveaway** card.
4. Type the prize, check the join command (`!join` at first), and click **Open giveaway**. The widget appears.
5. When you are ready, click **Close entries**. The widget says "Entries are closed".
6. Click **Draw winners**. The names spin and stop on the winner.

## Every setting

Click **Edit…** on the widget's row.

![Every settings group of the giveaway widget](../../../assets/screens/widget-giveaway-settings.png)

### What it shows

| Setting | What it does | Default |
| --- | --- | --- |
| **Heading above the prize** | A small line above the prize. | `GIVEAWAY` |
| **Show how to enter** | "Type **!join** to enter", with the ticket cost and how many tickets one viewer may buy ("(100 points a ticket), up to 5 tickets"). It says "Subscribers: type..." for a subscribers-only giveaway, and "Entries are closed" after you close entries. | on |
| **Show the latest entrants** | "Latest: Ann, Bob, Cy". | on |
| **Show the time left** | A clock (`1:59`) while entries are open, if the giveaway has a time limit. | on |
| **Name spin before the winner (seconds)** | How long the names spin before the winner shows, 0 to 20. 0 shows the winner at once. | 4 |
| **Keep the winner up for (seconds, 0 = until the next giveaway)** | After the draw, the winner stays this long, then the widget hides. 0 to 3600. | 30 |

The widget always shows how many entries there are ("42 entries"). With several winners, it says **Winners** and lists
them all. A giveaway drawn with no entries says "Nobody entered".

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Prize size** | 12 to 120 pixels. | 36 |
| **Text size** | 10 to 60 pixels. | 20 |
| **Text colour** | Colour of the text. | white (`#ffffff`) |
| **Accent colour** | Colour of the heading, the command and the winner. | yellow (`#ffcc33`) |
| **Background** | The box behind the giveaway. | dark, a little see-through (`rgba(16, 18, 24, 0.85)`) |
| **Corner rounding** | How round the box is, 0 to 40 pixels. | 16 |

## What it reacts to

The widget follows Cuebot's giveaway, not alerts. It changes when you (or an action):

- **Open giveaway**: the widget appears.
- A viewer enters: the number of entries and the latest names change.
- **Close entries**: "Entries are closed".
- **Draw winners**: the names spin, then the winner shows.
- **Draw one more**: the names spin again and one more winner is added to the list.
- **Cancel and refund**: the widget hides.

The **Emulate** buttons in the editor do not enter anyone. The **Subscribers only** and **Announce winners in chat**
boxes on the card change the "how to enter" line and the chat message; the widget itself is the same.

## Control it from actions

| Sub-action | What it does |
| --- | --- |
| **Open giveaway** | Opens a giveaway with a prize, cost and time, for example from a Stream Deck button. The widget appears. |
| **Close, draw or cancel giveaway** | Its **Do** option: **Close entries**, **Draw winners** (the widget spins), **Draw one more**, or **Cancel and refund**. |

Details are in the [giveaways sub-actions](../../../reference/sub-actions/giveaways.md). Giveaways also have triggers
(**Giveaway opened**, **Giveaway entered**, **Giveaway closed**, **Giveaway winner drawn**, **Giveaway cancelled**): see the
[giveaways triggers](../../../reference/triggers/giveaways.md).

## Limits

- **A reload after the draw.** With **Keep the winner up for** `0`, the winner stays on screen after OBS reloads the
  overlay, until the next giveaway. With a time above 0, a page that loads after the draw does not show the winner.
  Need it on screen again? Click **Draw one more** (that adds a winner).
- A giveaway widget added before Cuebot's update with this fix keeps its old code and hides the winner after any
  reload, even with `0`. Add the widget again (and copy your settings over) to get the fix.
- The spin needs at least two entrants; with one, the winner shows at once.
- The widget shows one giveaway: the current one.

## Try it

With no giveaway running, the preview shows a sample giveaway ("A Steam game of your choice"), so you can set the look.
To see your real one, open a giveaway on **Community > Giveaways & Store**, then click **Reset** in the editor.

To see the spin, run a test giveaway with the overlay open in a browser: on the overlay's row, click **Copy link** and
paste it in your browser. Enter from chat, then **Close entries** and **Draw winners**.

## Ideas

- **A dramatic draw:** **Name spin before the winner** `8`.
- **Winner stays on screen:** **Keep the winner up for** `0`, so the winner shows until the next giveaway, also after
  OBS reloads the overlay.
- **A one-button draw:** an action with **Close, draw or cancel giveaway** (**Do**: Close entries), a **Delay** of a
  few seconds, then **Close, draw or cancel giveaway** again (**Do**: Draw winners). One Stream Deck press closes
  entries and spins.

## Something wrong?

- **The widget is empty.** No giveaway is open, or the winner was shown longer ago than **Keep the winner up for**.
- **The winner vanished after OBS reloaded.** With **Keep the winner up for** above 0, a page loaded after the draw
  does not show the winner: set it to `0`. Still gone with `0`? The widget is older than the fix; add it again. See
  [Limits](#limits).
- **No spin, the winner shows at once.** **Name spin before the winner** is 0, or fewer than two people entered.
- **"Nobody entered".** The giveaway was drawn with no entries.
