# Goal ladder

The **Goal ladder** shows a points goal with steps, like a ladder you climb: a new emote at 10 points, a second one at
20, a cosplay stream at 50. A bar fills towards the next step, and a list ticks off the steps already reached.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Goal ladder**.
    In the [designer](../overlay-designer.md): **+ Add** › **Goal ladder**. The goal itself is on **On stream** (left rail)
    › **Subathon & Goals**, tab **Goals**. Or press ++ctrl+k++ and type "goals".

![The goal ladder in the widget editor](../../../assets/screens/widget-goalladder.png)

## Where the points come from

The widget shows a goal you made on **On stream > Subathon & Goals**, tab **Goals**. That is where you write the steps and set
how many points each sub, bit, tip, follow or raid adds. See [Goals](../../services/goals.md).

![On stream › Subathon & Goals, tab Goals, with a goal, its steps and what events add](../../../assets/shots/services/on-stream-subathon-goals-goals.png)

The widget only shows the goal; it does not count anything itself. So reloading OBS never loses points, and you can show
the same goal on several overlays.

This is not the same as the [Goal bar](goal-bar.md), which counts followers, subs or tips towards one number.

## Set it up

1. Go to **On stream > Subathon & Goals**, tab **Goals**, and click **Add a goal**.
2. Type a name in the goal's **Name** box, like `Sub goal`.
3. Click **Add a step**, type its points (like `10`) and what viewers get (like `New emote`). Repeat for each step.
4. Open **What events add (points)** and set how many points each event is worth.
5. Go to **On stream > Overlays & Widgets**. On your overlay's row, click **Add Cuebot widget** › **Goal ladder**. It goes
   in the bottom left, 620 × 280 pixels on a 1920 × 1080 canvas. With more than 5 steps listed, make it taller;
   without the list (**List the steps** off), make it shorter.
6. Click **Edit…** on the widget's row, type the goal's name in **Goal name** (or leave it empty for the first goal),
   and click **Save**.

## Every setting

Click **Edit…** on the widget's row.

![Every settings group of the goal ladder](../../../assets/screens/widget-goalladder-settings.png)

### What it shows

| Setting | What it does | Default |
| --- | --- | --- |
| **Goal name (empty: the first goal)** | Which goal to show, by its name on **On stream > Subathon & Goals**. Capitals do not matter. | empty |
| **Title (empty: the goal's name)** | The heading. Empty shows the goal's own name. | empty |
| **List the steps** | A list of steps under the bar, with a tick next to each step reached. | on |
| **Steps listed (around the current one)** | How many steps the list shows, 1 to 50. The list starts at the last step reached, so it moves along as you climb. | 5 |
| **Next step line ({name} and {points} are filled in)** | The line under the bar. `Next: {name} at {points}` becomes `Next: New emote at 10`. | `Next: {name} at {points}` |
| **When every step is reached** | The line once the last step is reached. | `All goals reached!` |
| **The bar fills** | **From the last step to the next one** (the bar starts empty after each step) or **From 0 to the next step** (the bar shows how far you are overall). | From the last step to the next one |

The numbers on the bar show the points and the next step's points, like `14 / 20`. The list shows each step as
`10 – New emote`.

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 10 to 120 pixels. | 30 |
| **Text size** | 10 to 100 pixels. | 22 |
| **Bar height** | How thick the bar is, 4 to 120 pixels. | 26 |
| **Text colour** | Colour of the text. | white (`#ffffff`) |
| **Bar colour** | The filled part fades from this colour… | purple (`#7c5cff`) |
| **Bar colour (end)** | …to this one. | pink (`#ff5cc8`) |
| **Empty bar colour** | The part not filled yet. | see-through white (`rgba(255,255,255,0.15)`) |
| **Reached colour** | Colour of the ticked steps, and of the bar once every step is reached. | green (`#5cff8a`) |
| **Text shadow** | A soft shadow for busy backgrounds. | on |
| **Flash when a step is reached** | A short flash when a new step is reached. | on |

## What it reacts to

The widget follows the goal's data from **On stream > Subathon & Goals**. It does not react to alerts itself, so the
**Emulate** buttons in the editor do not add points.

- It changes when points are added or taken away: by an event, by the **Add**, **Take away** or **Set points** buttons,
  or by a sub-action.
- A step stays ticked once it was reached, even if points are taken away later, until the goal is reset (**Reset to 0**
  or the **Reset a goal** sub-action).

## Control it from actions

| Sub-action | What it does |
| --- | --- |
| **Add goal points** | Add points for anything, like a channel point reward or a `!hug` command. |
| **Set goal points** | Put the goal at an exact number. |
| **Reset a goal** | Back to 0, every step reachable again. |
| **Set a goal's multiplier** | Double points for a happy hour. |
| **Get a goal** | Read the points and the next step, for a `!goal` chat command. |

Details are in the [goals sub-actions](../../../reference/sub-actions/goals.md). Goals also have triggers (**Goal
points added**, **Goal step reached**, **Goal completed**): see the [goals triggers](../../../reference/triggers/goals.md).

## Limits

- One widget shows one goal. For two goals, add the widget twice.
- The list shows at most 50 steps at a time.
- The editor preview gets the goal once, when the preview loads.

## Try it

The preview shows your real goal as it was when the preview loaded. To see a step reached, use **Add** or **Set
points** on **On stream > Subathon & Goals**, then click **Reset** in the editor to reload the preview.

## Ideas

- **A ladder that starts over each stream:** on **On stream > Subathon & Goals**, open the goal's **Settings** and tick
  **Start from 0 each new stream**. The widget follows.
- **An overall bar:** set **The bar fills** to **From 0 to the next step**.
- **Only the bar:** untick **List the steps** and make the widget short.

## Something wrong?

- **The widget is empty.** No goal has that name, or you have no goal yet. Check **Goal name**, or leave it empty.
- **No next step line.** The goal has no steps yet. Click **Add a step** on **On stream > Subathon & Goals**.
- **Events do not add points.** That is set on the goal (**What events add (points)**), not on the widget. See
  [Goals](../../services/goals.md).
- **A step is still ticked after I took points away.** That is on purpose: reached steps stay reached until you reset
  the goal.
