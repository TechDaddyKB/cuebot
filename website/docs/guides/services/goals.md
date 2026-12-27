# Goals

A **goal ladder** collects points towards steps. For example: a new emote at 10 points, another at 20, a cosplay
stream at 50. Subs, bits, tips and other events add the points.

It works on every platform you connected, and it remembers where it is between streams. You can have as many goals as
you like, each with its own name.

!!! tip "Where to find it"
    **On stream** (left rail) › **Subathon & Goals** › tab **Goals**. Or press ++ctrl+k++ and type "goals".

![Subathon & Goals, tab Goals, with a two-step goal where both steps are reached](../../assets/shots/services/on-stream-subathon-goals-goals.png)

## Make a goal

1. Click **On stream** in the left rail, then **Subathon & Goals**, then the tab **Goals**.
2. Click **Add a goal**. A goal called **Sub goal** appears. Click its name to rename it, like `Emote ladder`.
3. Under **Steps**, click **Add a step**. Type the step's points and what viewers get, like `10` and `New emote`. Add
   more steps the same way. Cuebot keeps the steps in order by points, so you can add them in any order.
4. Open **What events add (points)** and check what each event is worth. A new goal counts 1 point per tier 1 sub,
   Kick sub, YouTube membership and other sub, 2 per tier 2 sub and 5 per tier 3 sub. Nothing else counts until you
   give it a number.

When the points reach a step, a tick (✔) appears next to it and the **Goal step reached** trigger runs once for that
step. If points go down and up again, it does not run twice. After the last step, **Goal completed** runs.

## Change the points by hand

Under the points and the bar to the next step:

- a points box (1 at first) with **Add**, **Take away** and **Set points**;
- **Reset to 0**: back to 0, and every step can be reached again. It turns into "Click again to reset": click it a
  second time to be sure.
- **Delete** (top right) removes the goal, also with a second click.

Changes by hand are not multiplied, and they are listed on the **History** tab like everything else.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| Name | The goal's name, used by widgets, steps and `%goalName%`. | Sub goal |
| **Steps** | Points and what viewers get, one row per step. **Remove** deletes a step. | None |
| **Multiplier** (under **Settings**) | Everything events add is multiplied by it: `2` for double points, `0.5` for half. See [the multiplier](subathon-timers.md#too-much-or-too-little-the-multiplier). | 1 |
| **Start from 0 each new stream** (under **Settings**) | Resets the goal by itself when a new stream starts: you go live 15 minutes or more after you went offline, so a short disconnect does not count. | Off |
| **What events add (points)** | What each event is worth in points. | See [What events are worth](subathon-timers.md#what-events-are-worth) |

## What events are worth

**What events add (points)** works like a subathon timer's list, but in points instead of seconds: each sub, each 100
bits, Kicks or Jewels, each 1 of money, each follow, each raid and each channel point reward can add points. 0 means the
event does not count. A service's own test button (like **Send test event**) never adds points. The sample events the
AI assistant sends with **emulate event** ("everything") do, so you can try a goal before the stream. The full list,
the defaults and how money is counted are under [What events are worth](subathon-timers.md#what-events-are-worth).

Every point a goal gets is listed on the **History** tab, where you can take a change back or fix it. See
[History](subathon-timers.md#history-see-and-fix-what-added-time).

## Show it on stream

Add the **Goal ladder** widget to an overlay (see [Goal ladder widget](../overlays/widgets/goal-ladder.md)). In its
settings, type the goal's name, or leave it empty for the first one.

The **Goal ladder** shows a bar to the next step, and a list of steps with a tick next to the ones reached.

## Triggers and variables

Triggers (under **Goals**), each with a **Goal** box (empty = every goal):

| Trigger | When it runs | Extra variables |
| --- | --- | --- |
| **Goal points added** | Points are added or taken away. | `%added%`, `%user%`, `%platform%`, `%reason%` |
| **Goal step reached** | The points reach a step (once per step). | `%step%` (its name), `%stepPoints%`, `%stepNumber%`, `%stepCount%`, `%user%`, `%platform%` |
| **Goal completed** | The last step is reached. | |

Every goal trigger also gives `%goal%`, `%goalId%`, `%points%`, `%nextStep%`, `%nextStepPoints%`, `%pointsToNext%`,
`%stepsReached%`, `%stepCount%` and `%multiplier%`.

Sub-actions (under **Goals**), each with a **Goal** box (the goal's name; empty = the first one):

| Sub-action | What it does |
| --- | --- |
| **Get a goal** | Gives `%goalName%`, `%goalPoints%`, `%goalNextStep%`, `%goalNextStepPoints%`, `%goalPointsToNext%`, `%goalStepsReached%`, `%goalStepCount%`, `%goalMultiplier%` and `%goalSteps%` (a list like `10: New emote, 20: Second emote`). |
| **Add goal points** | **Points** (default 1; a negative number takes points away) and **Use the goal's multiplier** (off). Gives `%pointsAdded%`. |
| **Set goal points** | **Points** (default 0). |
| **Reset a goal** | Back to 0; every step can be reached again. |
| **Set a goal's multiplier** | **Multiplier** (default 2: double points). |

| You want | Use |
| --- | --- |
| `!goal` in chat | **Get a goal**, then a chat message with `%goalPoints% points. Next: %goalNextStep% at %goalNextStepPoints%` |
| An alert for each step | The **Goal step reached** trigger. `%step%` is the step's name |
| Points from something else, like a StreamLoots chest | **Add goal points** in an action for that trigger |

Full details: [Goals triggers](../../reference/triggers/goals.md) and [sub-actions](../../reference/sub-actions/goals.md).
Scripts can do the same with `goals.*` (see [Script functions](../../reference/script-functions/goals.md)).

## Phone app

The [phone app](../mods/phone-app.md) shows your goals on its **Dashboard**, where you can add points or **Set points…**
by hand.

![A goal's menu in the phone app: Add points, Set points, Multiplier and Reset](../../assets/shots/mobile/phone-dashboard-goal-menu.png){ width="320" }

## Something wrong?

| What happens | Why, and what to do |
| --- | --- |
| Bits or tips add no points | A new goal only counts subs. Give **Each 100 bits** or **Each 1 of money** a number. |
| A step's alert did not run again | Each step runs once. Click **Reset to 0** (twice) to make every step reachable again. |
| The goal went back to 0 | **Start from 0 each new stream** is ticked under **Settings**. |
| Too many points | Lower the **Multiplier**, or take changes back on the **History** tab. |
