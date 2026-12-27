# Giveaways

A **giveaway** lets viewers enter in chat for a chance to win a prize. Entering can be free, or cost
[Cuebot points](points.md). It works in chat on **every platform** at once. **Example:** you give away a Steam game;
viewers type `!join`, and after five minutes you draw one winner.

!!! tip "Where to find it"
    **Community** (left rail) › **Giveaways & Store** › card **Giveaway**. The [store](store.md) is the **Store** card below
    it. Or press ++ctrl+k++ and type "giveaway".

![The Giveaway card: Prize, the join command, Ticket cost, Tickets per viewer, Subscriber luck, Seconds, Winners, Subscribers only, Announce winners in chat, and the buttons Open giveaway to Cancel and refund](../../assets/shots/chat/card-giveaways-store-giveaway.png)

!!! warning "Cuebot does not answer when someone joins"
    When a viewer types `!join`, Cuebot writes **nothing** in chat. The viewer is entered, but nobody tells them. The
    only thing Cuebot ever writes is the winners' names, when **Announce winners in chat** is ticked. Want a
    "you're in!" reply? See [Say "you're in!" in chat](#say-youre-in-in-chat) below.

## Run a giveaway

1. Open the **Giveaway** card and type the **Prize**, like `A Steam game`.
2. Check the join command (the box that shows `!join`). It is what viewers type to enter.
3. Set **Ticket cost** (0 for free), **Tickets per viewer**, how many **Winners**, and **Seconds** (how long entries
   stay open; 0 keeps them open until you click **Close entries**).
4. Optional: tick **Subscribers only**, set **Subscriber luck**, untick **Announce winners in chat**.
5. Click **Open giveaway**.
6. When it is time, click **Close entries**, then **Draw winners**. Winner not here? Click **Draw one more**.

**Cancel and refund** stops it without a winner and gives everyone their points back. Click it twice: the first click
only asks you to click again within 5 seconds. It works only before you draw.

## How viewers enter

- They type the join command as the **first word**: `!join`. `!join 3` asks for 3 tickets.
- Anything else after it does nothing: `!join please` enters nobody. Only one number is allowed.
- Each ticket costs **Ticket cost** points, so `!join 3` with a cost of 50 takes 150 points.
- A viewer who asks for more tickets than **Tickets per viewer** allows gets as many as are left. A viewer who cannot
  pay gets nothing, and no message.
- With **Subscribers only**, only subscribers (and you) can enter.
- Accounts on two platforms are two entrants, even when the viewer [linked them for points](games-and-commands.md#linking-accounts).

## How winners are picked

- **Draw winners** picks at random from all tickets. More tickets mean better odds.
- **Subscriber luck** `2` makes a subscriber's tickets count double. `1` means no difference.
- **Draw winners** also works while entries are still open: it closes them first.
- The same viewer is never drawn twice in one giveaway.
- **Announce winners in chat** writes `🎉 @name won <prize>!` in **every** connected chat.

Only one giveaway runs at a time. A new one opens only after the last one was drawn or cancelled.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Prize** | What the winner gets. Shown in the winners message and on the Giveaway widget. | Empty |
| Join command | What viewers type to enter. | `!join` |
| **Ticket cost** | Points for one ticket. 0 means free. | 0 |
| **Tickets per viewer** | The most tickets one viewer can hold (1 to 1000). | 1 |
| **Subscriber luck** | How much more a subscriber's tickets count (1 to 10). | 1 |
| **Seconds** | How long entries stay open (up to 86400). 0 keeps them open until **Close entries**. | 0 |
| **Winners** | How many winners **Draw winners** picks (1 to 100). | 1 |
| **Subscribers only** | Only subscribers can enter. | Off |
| **Announce winners in chat** | Cuebot writes the winners' names in every chat when you draw. | On |

The card uses your default points currency. To use another one, open the giveaway from an action with the **Open
giveaway** sub-action and pick the **currency** there.

## Say "you're in!" in chat

1. Go to **Automation** › **Actions** and click **+ New action**.
2. Click **+ Add trigger**, pick **Giveaways › Giveaway entered** and click **Add**.
3. Add the sub-action **Send chat message (any platform)** with the text `%user%, you're in with %tickets% ticket(s)!`.

## Triggers and sub-actions

- Triggers: **Giveaway opened**, **Giveaway entered**, **Giveaway closed**, **Giveaway winner drawn** (with
  `%winner%` and `%winnerPlatform%`) and **Giveaway cancelled** (with `%refunded%`). See
  [Giveaways triggers](../../reference/triggers/giveaways.md).
- Sub-actions: **Open giveaway** and **Close, draw or cancel giveaway**. See
  [Giveaways sub-actions](../../reference/sub-actions/giveaways.md).

## Show it on stream

Show it on stream with the [**Giveaway** widget](../overlays/widgets/giveaway.md) on your [overlay](../overlays/overlays.md).

## Something wrong?

- **"A giveaway is still running; draw or cancel it first"**: draw winners, or click **Cancel and refund**, then open
  the new one.
- **Viewers say nothing happens when they type `!join`.** That is normal: Cuebot stays quiet. Check the card: the
  entrants are counted there. Add a ["you're in" reply](#say-youre-in-in-chat).
- **A viewer is not entered.** They typed something after `!join` that is not a number, do not have enough points, or
  are not a subscriber in a **Subscribers only** giveaway.
- **"Tickets that cost points need Cuebot points"**: points are not available. Set **Ticket cost** to 0.
- **Draw winners does nothing.** Nobody is left to pick: everyone who entered has already won.
