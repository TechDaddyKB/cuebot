# Logic and branches

Most actions are a simple list: do this, then this, then this. But sometimes a step should only happen *sometimes*,
happen *again and again*, happen *at the same time* as another, or be *picked at random*. This page explains the
steps that do that. For example: "if the raid brought more than 10 viewers, play the big alert, otherwise say thanks".

!!! tip "Where to find it"
    **Automation** (left rail) › **Actions** › click an action › **+ Add step**, then type `logic` (or `core`). Most
    of these steps are in the **Logic** and **Core** groups of the **Add step** window.

A **branch** is a little list of steps that belongs to one step, like the **True** list of an **If**. In the list
editor a branch shows as a **↳** line with its steps indented under it; on the flowchart as a labelled **+** port with
its steps to the right. When a branch is done, the action carries on with the step *after* the one that owns it.
How to put steps into a branch: [The action editor](action-editor.md#branch-steps-in-the-list).

## Overview

| Sub-action | Group | What it does | Example |
| --- | --- | --- | --- |
| **If** | Logic | Checks something, then runs **True** or **False**. | If `%bits%` is greater than 499, switch to the "Celebration" scene. |
| **Switch** | Logic | Picks one list out of many, by value. | A different sound for `!color red`, `!color blue`, ... |
| **While** | Logic | Repeats its **Body** while something is true. | Say "Hype!" 3 times. |
| **Loop break** / **Loop continue** | Logic | Leaves a While early / skips to its next round. | Stop counting when a viewer is found. |
| **Stop action** | Logic | Ends the action right here. | Stop if the viewer has too few points. |
| **Group** | Core | Keeps steps together in a coloured folder, or runs one of them at random. | A "Celebrate" folder, or "one of five thank-yous". |
| **Run at the same time** | Logic | Runs 2 to 10 lanes at once, then carries on. | Play a sound *and* wave the avatar, then chat. |
| **Delay** | Core | Waits, in milliseconds. | Show an alert, wait 5000, hide it. |
| **Run action** | Logic | Starts another action. | One "play alert sound" action, used everywhere. |
| **Split text into inputs** | Logic | Cuts a text into words: `%input0%`, `%input1%`, ... | Read the colour out of "set the light to blue". |
| **Ask me for input (popup)** | Logic | Shows you a small window on your computer and waits for your answer. | Ask for the name of tonight's game. |
| **Comment** | Core | A note for you. Does nothing. | "This part greets new followers." |

On top of these, the action itself has two switches under **More**: **Random action** and **Concurrent sub-actions**.

## If: yes or no

**If** asks one question. When the answer is yes, it runs its **True** steps; otherwise its **False** steps. Either
list may stay empty.

1. Click **+ Add step**, type `logic if`, pick **Logic › If** and click **Add**.
2. Click the new **If** step. Its settings open under the list.
3. Fill in **Value**, **Operator** and **Compare to** (see the tables below).
4. Click **↳ True** and add the steps for "yes". Click **↳ False** and add the steps for "no".

![The If step selected: under the list its settings Value (%viewers%) and Operator (greater than)](../../assets/shots/actions/automation-actions-step-details.png)

| Setting | What to put in | Default |
| --- | --- | --- |
| **Value** | What to look at, usually a variable like `%viewers%`, `%message%` or `%user%`. | `%message%` |
| **Operator** | How to compare (see below). | `equals` |
| **Compare to** | What to compare with, like `10` or `hello`. You can use variables here too. | empty |
| **Combine with** | Check more than one thing (see [Check several things at once](#check-several-things-at-once)). | **Only this condition** |
| **Value 2** … **Compare to 4** | The extra conditions, only used with **Combine with**. | **Operator 2** to **4**: `not used` |
| **Capital letters matter** | When on, `Hello` and `hello` are different. | off |

| Operator | True when … |
| --- | --- |
| **equals** / **not equals** | the two are the same / not the same. |
| **contains** / **does not contain** | Compare to is inside Value / is not. |
| **starts with** / **ends with** | Value begins / ends with Compare to. |
| **greater than** / **less than** | Value is bigger / smaller. |
| **at least (≥)** / **at most (≤)** | Value is bigger or the same / smaller or the same. |
| **is empty** / **is not empty** | Value has nothing in it (spaces count as nothing) / has something. |
| **matches regex** | Value matches a *regular expression*, a search pattern for experts. |
| **between** / **not between** | Value is a number inside / outside a range like `1..10`. Both ends are inside. |
| **is one of** / **is not one of** | the whole Value is in a list like `red\|green\|blue` / is not. |
| **contains any** | at least one item of such a list is inside Value. |
| **exists** / **does not exist** | a variable with that name is there / is not. Type only the name, like `targetUser`, without `%`. |

Good to know:

- Capital letters do not matter (`Hello` equals `hello`) unless you turn on **Capital letters matter**.
- If Value is not a number, both **between** and **not between** are false.
- When **both** sides are numbers, Cuebot compares them as numbers, so `9` is less than `10`. Otherwise it compares
  them as text, letter by letter. Write decimals with a dot: `2.5` is a number, `2,5` is text.
- A variable that doesn't exist stays as its own text, like `%viewers%`. So when you test an If, give it the values
  it needs (see [Testing](action-editor.md#testing-run-and-test-trigger)).
- **matches regex** adds `%match.count%` and `%match[0]%` (the matched text; `%match[1]%` is the first captured
  piece) for the steps after it. A **named** piece, like `(?<word>\w+)`, also becomes its own variable: `%word%`.
  Only the If does this; a Switch or While with **matches regex** only checks. A pattern that takes longer than one
  second to check counts as an error.

### Check several things at once

Set **Combine with** to check up to four conditions in one If. It starts at **Only this condition**.

1. Fill in **Value**, **Operator** and **Compare to** for the first condition.
2. Set **Combine with** to:
    - **All must be true (AND)**: the True steps run only when every condition holds.
    - **Any can be true (OR)**: one condition that holds is enough.
    - **None may be true**: the True steps run only when no condition holds.
    - **Exactly one must be true**: one holds and all the others do not.
3. Fill in **Value 2**, **Operator 2** and **Compare to 2**, then **Value 3** … and **Value 4** … if you need them.
   Leave an operator on **not used** to skip that row.

Cuebot checks them from top to bottom and stops as soon as the answer is known. For example, "at least 100 points
AND is a subscriber" needs two rows with **All must be true (AND)**.

Need more than four, or a mix of AND and OR? Put an If inside the True branch of another If.

## Switch: one of many

**Switch** is like several Ifs in one. It looks at one **Value** and runs the steps of the **first case that
matches**. If none matches, it runs **Default**.

![The Switch of the example action Light colour (!color): cases red, blue|navy and green, each with its own steps](../../assets/screens/actions-switch.png)

1. Add **Logic › Switch**. Set **Value** to, for example, `%input0%`.
2. In **Cases**, type one case per line, like `red`, `blue`, `green`. A branch appears for each line, plus
   **Default**.
3. Put the steps for each case into its branch.

- Several words for the same steps go on one line with `|` between them: `red|crimson|scarlet`.
- Cases may contain `%variables%`. They are filled in when the Switch runs.
- A line that says `Default` is ignored: the **Default** branch is always there.
- **Match with** sets how a case is compared, like the If's operators (**equals**, **contains**, ...).
- `%switchCase%` tells the next steps which case line matched, like `blue|navy`, or `Default`.
- Remove a case and its steps are hidden, not deleted. Type the case again and they come back.

Where does `%input0%` come from? A chat command trigger gives `%input0%` (the first word after the command),
`%input1%` and so on. In any other action, add **Logic › Split text into inputs** before the Switch to cut a text into
words.

The example action **Light colour (!color)** (folder **Examples**) shows it in use. A viewer types `!color blue`;
the Switch looks at `%input0%` and sets an Elgato light to red, blue or green. Anything else lands in **Default**,
which replies with the colours you can pick. On the flowchart each case is its own port on the right of the Switch:

![The same action as a flowchart: the Switch with ports red, blue|navy, green and Default, a While with its Body, and a random group with weights](../../assets/shots/actions/automation-actions-flowchart-switch.png)

## While, Loop break and Loop continue: repeat

**While** repeats its **Body** steps as long as its check is true. It counts the rounds for you in
`%loopIteration%`, starting at 0.

![A While selected: Value %loopIteration%, Operator less than, and the rest of its settings below](../../assets/screens/actions-while.png)

| Setting | Default | What it means |
| --- | --- | --- |
| **Value** | `%loopIteration%` | What to check each round. |
| **Operator** | `less than` | How to compare. |
| **Compare to** | `10` | So by default it runs 10 rounds: 0 to 9. |
| **Safety limit (iterations, 0 = none)** | `10000` | The most rounds allowed, so a mistake can never loop forever. |

Example, "say Hype! three times": add a While, set **Compare to** to `3`, put **Send chat message** `Hype %loopIteration%!`
in its **Body**. Chat shows *Hype 0!*, *Hype 1!*, *Hype 2!*. The **Light colour (!color)** example does exactly this.

- The check is done *before* each round, with the variables as they are at that moment.
- When the safety limit is reached, the loop stops, a warning goes to the log, and the action carries on.
- **Loop break** (inside the Body) leaves the loop at once; the action carries on after the While.
- **Loop continue** skips the rest of this round and starts the next one.
- A **Loop break** or **Loop continue** inside a lane of **Run at the same time** reaches the loop around it once all
  lanes have finished.
- Outside a loop, both of them simply stop the whole action.
- Loops inside loops work: each While keeps its own `%loopIteration%`. After a loop ends, `%loopIteration%` keeps its
  last value; inside an outer loop, the outer loop's count comes back.

## Stop action

**Stop action** ends the action right where it is. The steps after it don't run. It isn't an error: the run still
counts as completed. Put it inside an If, like "if the viewer has too few points, stop".

Inside **Run at the same time**, a Stop in one lane stops the other lanes too.

## Group: a folder for steps

A **Group** (group **Core**) holds steps in its **Steps** branch and runs them in order. It keeps a long action tidy,
and lets you switch a whole part on or off with one switch.

To make one quickly: select a few steps (++ctrl++ + click) and press ++ctrl+g++, or right-click and choose **Put in a
new group**.

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | Shown instead of "Group", like `Celebrate`. Only for you. ++ctrl+r++ jumps to this box. | empty |
| **Run one random step** | Run only **one** step inside, picked at random. | Off |
| **Colour** | The tint of its box in the list and its frame on the flowchart, like `#3A7BD5`. Empty = grey. | empty |

### Pick one at random

Tick **Run one random step** on a group, and each time only one of the steps inside runs. The label becomes
**GROUP · ONE AT RANDOM** and the summary says `Runs one of 3 sub-action(s), picked by weight`.

![The group One random reply selected, with Run one random step ticked](../../assets/screens/actions-random-group.png)

Every step inside then shows a **Weight** setting and a badge like `Weight 2 · 50%`:

- A bigger weight means a bigger chance. Weights 3, 1 and 1 give 60%, 20% and 20% (that is the **One random reply**
  group of the **Light colour (!color)** example).
- Weight `0` means never picked (unless all of them are 0: then each is equally likely).
- Steps that are switched off are never picked.
- **Set sub-action weight** (group **Core**) changes a weight while the stream runs (and saves it).

**Random action** under the action's **More** menu does the same for the action's top-level steps. See
[Random action and weights](action-editor.md#random-action-and-weights).

## Do several things at once

![Run at the same time with three lanes in the list](../../assets/screens/actions-parallel-list.png)

**Run at the same time** (group **Logic**) runs its lanes all at once. Inside a lane, steps still go one after
another. The step after it waits until **every** lane is done.

1. Add **Logic › Run at the same time**. It starts with **Lanes** = `2`; change it to up to `10`.
2. Click **↳ Lane 1** and add its steps. Then **↳ Lane 2**, and so on.
3. Add the step that should wait for all of them *after* the Run at the same time step (select it, then
   **+ Add step**).

The rules, so nothing surprises you:

- Each lane gets its own copy of the action's variables. When all lanes are done, their changes come back together,
  lane by lane, in order. If two lanes set the same variable, the **higher lane number wins**.
- A lane that **removes** a variable removes it for the whole action.
- A **Stop action** in one lane stops the other lanes too, and the action ends there.
- If a step in one lane fails, the other lanes stop and the action fails.
- A lane with no switched-on steps is skipped.

**Concurrent sub-actions** under **More** does the same with the action's top-level steps: they all start at once,
each as its own lane of one step (and later steps win when two set the same variable). It does nothing while
**Random action** is ticked.

## Delay: wait

**Delay** (group **Core**) waits before the next step. **Milliseconds** are thousandths of a second: `1000` is 1
second, `5000` is 5 seconds.

Tick **Random delay** to wait a random time between **Milliseconds** and **To (milliseconds)**: with 1000 and 3000 it
waits 1 to 3 seconds. `%delayMs%` tells the next steps how long it really waited.

A delay holds up its own action. Runs that wait behind it wait longer too: later runs of the same action (in the
**Default** queue), or every other action of a **Blocking** queue. See [Queues](queues.md).

## Run action: reuse an action

**Run action** starts another action, like calling a helper. Make one "Play alert sound" action and run it from all
your alerts; change it once and every alert changes.

| Setting | What it does | Default |
| --- | --- | --- |
| **Action** | The other action's name, exactly as in your list. A wrong name makes the step fail with `No action named '...'`. | empty |
| **Wait for it to finish** | Ticked: this action waits until the other one is done. Unticked: both carry on at the same time. | Ticked |
| **Values to pass** | Extra variables for the other action, one `name=value` per line. | empty |
| **Skip if the action is off** | Ticked: a switched off action is not run, and the next step goes on. | Not ticked |
| **Use the action's queue** | Ticked: the other action waits for its turn in its own queue. Only works when **Wait for it to finish** is not ticked. | Not ticked |
| **Words to pass** | What the other action gets as if a viewer typed it after its command, like `cozycass 50`. | empty: this action's own words |
| **Check the rules of its command** | Ticked: the other action only runs if the viewer may use its chat command now. Groups, waiting times and points count, and the viewer pays. | Not ticked |

- The other action gets a **copy** of this action's variables, so `%user%` works there too.
- With **Values to pass** you give it more, or other, values. With `prize=%item%` and `times=3` the other action has
  `%prize%` and `%times%`. This action's own variables don't change. Text from a viewer stays plain text: a `%name%`
  in it is not filled in again.
- With **Words to pass** the other action has them in `%rawInput%`, `%input0%`, `%input1%` and so on.
- It starts at once: it doesn't wait in its queue, unless you tick **Use the action's queue** and don't wait for it. An
  action you wait for always runs at once, because both would wait for each other if they share a queue.
- It runs even if that action is switched **Off**, unless you tick **Skip if the action is off**. So a helper action can
  stay off and have no trigger.
- If you wait and the other action fails, both runs show as failed. If the other action handled the error with
  **Carry on after a failed step**, your next step still runs. If you don't wait, this action carries on,
  and the log says which action failed and which one started it, like `'Play alert sound' (started by 'Welcome
  raiders') failed`.
- An action that runs itself, again and again, is stopped after 16 levels with an error.

## When a step fails

If a step can't do its job (OBS is not connected, a file is missing, an action name is wrong), the action **stops at
that step** and the run is marked failed. The line under the **Run** button says `'Name' failed — see Dashboard log`
(after a test: `Test of 'Name' failed or was cancelled — see Dashboard log`), and the log on **Home** › **Dashboard**
says which step failed and why. The [History](history.md) page lists the run as failed, with the error.

Do you want the rest to run anyway? Tick **Carry on after a failed step** under **More**. Then a failed step ends only
**the list it is in**:

- Inside a branch or a group: the rest of that branch or group is skipped, and the steps below it still run.
- Inside a **While** loop: that round ends, and the next round starts.
- In the action's main list: the action ends there, as always. Put steps that may fail in a **Group** to protect the
  steps below them.

**Stop action** still ends the action. Cancelling a run still marks it as cancelled. If a step throws a timeout error,
the action stops. [History](history.md) marks failed runs as failed even when later steps ran.

Some imported steps can carry on when a program is disconnected or a viewer, layer, voice or file is missing.
Select the step to see what it skips. Turn off **Carry on** there to stop the list instead. **Undo** brings that setting back.
A refused permission or timeout still stops the list. [History](history.md#the-steps-of-a-run) shows **Carried on**.
The run counts as failed, so a command set to refund points on failure still pays the viewer back.

Some steps report a problem without failing: they set a variable like `%success%` to `false` instead (look under
**Variables this adds for the next steps**). Check it with an **If** to react to it.

## Other steps that branch

Some steps from other groups also have branches. They do a job and then take one way or the other:

| Step | Branches |
| --- | --- |
| **File exists** (Files) | **True**, **False** |
| **User in group** (Groups, Kick) | **True**, **False** |
| **Check points** (Points) | **Enough**, **Not enough** |
| **Spend points** (Points) | **Paid**, **Not enough** |
| **Transfer points** (Points) | **Transferred**, **Failed** |
| **Add song to Spotify queue** (Spotify) | **Added**, **Not added** |
| **Get Warudo toggle state** (Warudo) | **On**, **Off** |

## Steps that control other actions

These live in the **Core** group (the timer steps in **Timers**). They change actions, queues and timers while the
stream runs:

| Sub-action | What it does |
| --- | --- |
| **Turn action on/off** | Switches an action on or off, like the **On** / **Off** switch. The change is saved. |
| **Turn trigger on/off** / **Turn sub-action on/off** | Switches one trigger or step of an action. |
| **Set action group state** / **Get action group state** | Switches (or checks) every action in a group folder. |
| **Get action state** | Tells you whether an action is on. |
| **Set sub-action weight** | Changes the chance of a step that is picked at random (and saves it). |
| **Clear action queue** | Cancels the runs waiting in a [queue](queues.md), or in **All** queues. Running ones go on. |
| **Set action queue pause state** | **Pause**, **Resume** or **Toggle** a queue, or **All** queues. Tick **Also remove pending runs** to empty it too. Not saved: queues start resumed after a restart. |
| **Set queue to one at a time** | Switches a queue's **Blocking** on or off. The change is saved. It fails on the **Default** queue, which can never block. |
| **Cancel running actions** | Stops the runs of this action, a chosen one or all actions, including those waiting in a queue. See below. |
| **Send local signal** / **Wait for local signal** | One action waits until another one says "go". |
| **Trigger custom event** | Fires an event with a name of your own. Actions with a **Custom code event** trigger for that name start (see [Custom triggers](../../reference/triggers/custom.md)). |
| **Set timer state** / **Get timer state** (group **Timers**) | Switches a [timer](timers.md) on or off or changes how often it goes off, or reads how long until it goes off. Changes are not saved. |

**Cancel running actions** is useful for "stop the effect" commands, or to let only the newest run of an action
continue. Choose **This action**, **Chosen action** or **All actions** under **Cancel runs of**. **All actions** is an
emergency stop for everything that runs or waits. **Also cancel queued runs** (ticked at
first) includes runs still waiting, and **Leave this run alone** (ticked at first) keeps the run doing the cancelling
(and whatever started it) going. `%runsCancelled%` says how many were stopped. A run stops at its next step or wait, so
the step it is on finishes first, and an action that is waiting for a cancelled run stops too.

Every setting of every logic step is in the reference: [Logic sub-actions](../../reference/sub-actions/logic.md),
[Core sub-actions](../../reference/sub-actions/core.md) and [Timers sub-actions](../../reference/sub-actions/timers.md).

## Something wrong?

| Problem | Fix |
| --- | --- |
| The If always takes False | Test with the values it needs (**Test…**). A missing variable stays as text, like `%viewers%`, and text is never greater than a number. |
| `9` counts as bigger than `10` | One side is not a number (maybe `10 viewers` or `2,5`). Use plain numbers with a dot for decimals. |
| The Switch always runs Default | Check that **Value** really holds the word (`%input0%` only exists for commands or after **Split text into inputs**), and **Match with**. |
| A loop stops after 10000 rounds | That is the **Safety limit**. Raise it, or set `0` for no limit if you are sure the loop ends. |
| `No action named '...'` | **Run action** needs the exact name of the other action. |
| `... exceeded the maximum nesting depth of 16` | An action keeps starting itself (or two actions start each other). Remove the loop. |
| `The Default queue never blocks; create a named queue instead.` | **Set queue to one at a time** only works on a queue you made on the Queues page. |
