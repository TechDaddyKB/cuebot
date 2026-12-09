# Queues: one at a time

What if ten people follow at once? Without a plan, ten alerts would play on top of each other. **Queues** fix this:
they make actions wait their turn, so alerts play one after another.

!!! tip "Where to find it"
    **Automation** (left rail) › **Queues**. Or press ++ctrl+k++ and type "queues". Which queue an action uses is set
    on **Automation** › **Actions** › click the action › **More** › **Queue**.

![The Queues page, History tab: the Default queue at the top with Pause and Clear, and the finished runs below with their state, action, queue, source and times](../../assets/shots/actions/automation-queues-history.png)

A queue is a waiting line. Every run of an action waits in one before it starts. What it waits for depends on the queue:

| Queue | What waits |
| --- | --- |
| **Default** (built in) | Each action waits for its **own** earlier run. **Different** actions run side by side. |
| A queue of yours with **Blocking** ticked | Only **one** action of this queue runs at a time, in the order they arrived. Perfect for alerts. |
| A queue of yours without **Blocking** | Nothing waits: everything runs at once, even two runs of the same action. It is only useful to pause or clear a set of actions together. |

Runs started by the **Run action** step (and by scripts) do not wait in any queue: they start at once.

## Make a queue for your alerts

1. Go to **Automation** › **Queues** and click **+ Queue** (top right). A queue called `New queue` appears.
2. Click its name box (it says **Queue name** when empty) and type a name, for example `Alerts`.
3. Tick **Blocking**.
4. Go to **Automation** › **Actions** and click your first alert action.
5. Click **More**, open the **Queue** list and pick `Alerts`. (See
   [Action settings: the More menu](action-editor.md#action-settings-the-more-menu).)
6. Do the same for every other alert action.

Now, when a follow and a raid come in together, the raid alert waits until the follow alert is done.

## Watching and controlling the line

Each queue has its own row: its name, **Blocking**, its state (**Idle**, **Running** or **Paused**), how many runs are
`pending`, `running` and `completed`, and the buttons **Pause** (or **Resume**), **Clear** and **Delete**.

| Button | What it does |
| --- | --- |
| **+ Queue** | Adds a new queue. |
| **Pause all** / **Resume all** | Holds back every queue at once, or lets them all go again. Handy before a break. |
| **Pause** / **Resume** | Holds back this queue: its runs wait until you press **Resume**. Actions with **Always run** ticked (under **More**) still start. |
| **Clear** | Cancels every run that is **waiting** in this queue. Runs that already started keep going. |
| **Delete** | Deletes a queue you made. Its actions move to the **Default** queue. |

Below the queues are two tabs:

- **Pending**: the runs that are waiting or running now.
- **History**: the runs that are done, newest first. The last 500 are kept, and **Clear history** empties the list.

Both lists have the columns **STATE**, **ACTION**, **QUEUE**, **SOURCE** (what started it), **QUEUED** (when it was put
in line), **STARTED** and **TIME** (how long it took). Click a run to see, on the right, **Variables when queued** (the
values it started with) and **Variables after the run**. Two buttons sit there:

- **Run current action with these variables** runs the action again: as it is now, with the variable values that run
  had. Cuebot asks first when you changed or deleted that action (see [Run it again](history.md#run-it-again)).
- **Cancel run** stops a run that is still waiting or running.

The [History](history.md) page (**Chat** › **History**) shows the same runs with their steps.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Queue name** | The name actions pick under **More** › **Queue**. | `New queue` |
| **Blocking** | Ticked: only one action from this queue runs at a time, in the order they arrived. | Off |
| **Queue** (in an action's **More** menu) | The queue the action's runs wait in. | **Default** |
| **Allow concurrent runs (Default queue only)** (in **More**) | Lets runs of the same action overlap in the Default queue. | Off |
| **Always run** (in **More**) | The action starts even while its queue is paused. It still waits its turn in a busy **Blocking** queue. | Off |

Good to know:

- The **Default** queue can't be renamed, deleted or made blocking. For alerts that take turns, make your own queue.
- **Pause** is not saved: after a restart every queue starts resumed.
- Steps can control queues while the stream runs: **Clear action queue**, **Set action queue pause state** and **Set
  queue to one at a time** (group **Core**). See [Steps that control other actions](logic-and-branches.md#steps-that-control-other-actions).

## Something wrong?

| Problem | Fix |
| --- | --- |
| Two different alerts still play at the same time | They are in the **Default** queue, where different actions run side by side. Put both in a queue of your own with **Blocking** ticked. |
| Nothing runs any more | A queue is paused. Its state says **Paused**: click **Resume** (or **Resume all**). |
| An action with **Always run** still waits | Its queue is **Blocking** and busy. Always run only skips a pause, not the line. |
| The Blocking box is grey | That is the **Default** queue. Make your own queue. |
| `A queue needs a name.`, `Another queue has this name.` or `'Default' is the built-in queue.` | Give the queue a different, non-empty name. |
