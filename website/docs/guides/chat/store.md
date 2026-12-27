# The store

The store lets viewers spend their [Cuebot points](points.md) on things you offer, like "Pick my next game" or "I do
10 push-ups". It works in chat on **every platform** at once. **Example:** Kitsune types `!redeem Hydrate!`, pays 200
points, and your "drink water" action runs.

!!! tip "Where to find it"
    **Community** (left rail) › **Giveaways & Store** › card **Store**. The [giveaway](giveaways.md) is the **Giveaway** card
    above it. Or press ++ctrl+k++ and type "store".

![The Store card: Redeem command, the new item row with + Item, and three items with cost, stock, cooldowns, Available, Needs approval and Subscribers only](../../assets/shots/chat/card-giveaways-store-store.png)

!!! warning "The store never answers in chat"
    Cuebot writes **nothing** in chat for the store: not when someone buys, and not when it says no (sold out,
    cooldown, not enough points, subscribers only, not available). Viewers may think it is broken. Add a thank-you
    reply yourself: see [Say thank you in chat](#say-thank-you-in-chat).

## Add an item

1. Open the **Store** card and type a **New item name**, like `Hydrate`.
2. Set its cost in the box next to it, then click **+ Item**.
3. In the item's row, set **STOCK** (how many are left; `-1` means no limit), and the cooldowns **PER VIEWER** and
   **EVERYONE**, in seconds.
4. Optional, on the line under it: a **Description (optional)**, **Needs approval** (you say yes or no first) and
   **Subscribers only**.

The **Available** switch (it reads **Available** or **Not available**) stops sales for now without deleting the item.
**Delete** removes it. Every item needs its own name.

## How viewers buy

Viewers type the redeem command, then the item name: `!redeem Hydrate`. Capital letters do not matter.

- Item names can have spaces: `!redeem Pick the next game`. When two names fit, the longest one wins.
- Whatever comes after the item name goes to your action as `%input%`: `!redeem Song request lofi beats` gives
  `%input%` = `lofi beats`.
- `!redeem` alone does nothing. There is no command that lists your items, so tell viewers what you sell (a panel, a
  timer message, or a command with a [text reply](commands.md#text-replies)).

The points are taken **when the viewer buys**, also for items that need approval.

An item whose action is [locked](../actions/action-editor.md#locked-approve-an-imported-action) is not sold, and a
purchase already waiting can only be rejected (which refunds it) until you approve the action.

## Approving purchases

Items with **Needs approval** wait under **Waiting for approval**:

- **Approve** delivers it: the **Store item redeemed** trigger runs.
- **Reject (refund)** gives the points back and puts the item back in stock.

**Latest purchases** shows what was bought.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Redeem command** | What viewers type before the item name. | `!redeem` |
| Cost (new item box) | Points for the new item. | 100 |
| **COST** | Price in points. | 100 |
| **STOCK** | How many are left. `-1` means unlimited; 0 is sold out. | -1 |
| **PER VIEWER** | Seconds the same viewer waits before buying this again. | 0 |
| **EVERYONE** | Seconds nobody can buy it after someone did. | 0 |
| **Description (optional)** | A short text that explains the item. | Empty |
| **Available** | Off: nobody can buy it right now. | On |
| **Needs approval** | A purchase waits until you click **Approve**. | Off |
| **Subscribers only** | Only subscribers (and you) can buy it. | Off |

Cooldowns are kept only while Cuebot runs: after a restart, everyone can buy again.

## Say thank you in chat

1. Go to **Automation** › **Actions** and click **+ New action**.
2. Click **+ Add trigger**, pick **Store › Store item redeemed** and click **Add**. Leave **Item** empty for every item.
3. Add the sub-action **Send chat message (any platform)** with `Thanks %user%, you bought %item%!`.

For items that need approval, add a second action with **Store redemption waiting for approval** ("Got it, the
streamer will check it") and one with **Store redemption rejected**.

## Triggers and sub-actions

- Triggers: **Store item redeemed**, **Store redemption waiting for approval** and **Store redemption rejected**. Each
  can be limited to one item. They give `%item%`, `%user%`, `%cost%`, `%input%` and `%redemptionId%`. See
  [Store triggers](../../reference/triggers/store.md).
- Sub-actions: **Set store item** (turn it on or off, change the stock) and **Approve or reject store redemption** (the
  oldest waiting one, or one by id). See [Store sub-actions](../../reference/sub-actions/store.md).

A purchase also shows on your overlays as a redemption alert, like a channel point redemption.

## Something wrong?

- **A viewer says nothing happened.** The store stays quiet. Check **Latest purchases**, and add a
  [thank-you reply](#say-thank-you-in-chat).
- **A purchase does not go through.** The item is **Not available**, sold out (**STOCK** 0), still in a cooldown, for
  subscribers only, or the viewer does not have enough points.
- **The wrong item was bought.** Two item names start the same way: rename one, so the names are clearly different.
- **Points are gone but nothing was delivered.** The item needs approval: look under **Waiting for approval**.
