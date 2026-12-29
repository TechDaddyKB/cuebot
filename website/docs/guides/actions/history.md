# History

**History** shows what Cuebot did and why: every action that ran, and every event that came in. It is the first place
to look when an action did not do what you expected. For example: "why didn't my raid alert play?"

!!! tip "Where to find it"
    **Home** (left rail) › **History**. It is not under Automation. Or press
    ++ctrl+k++ and type "history". The page has two tabs: **Action history** and **Trigger viewer**.

![Action history with the search box, the All runs filter and three completed runs](../../assets/shots/actions/home-history.png)

## Action history

The **Action history** tab lists every run: what ran, what started it and the values it had.

- History keeps the last **500** finished runs while Cuebot is open. It starts empty after a restart.
- At the top, **Pending:** says how many runs are waiting or running. **Open Queues** opens the [Queues](queues.md)
  page.
- **Search action, trigger, queue, error or variable**: type to show only the runs that match.
- The list next to it shows **All runs**, or only **Pending / running**, **Completed**, **Failed** or **Cancelled**.
- **Clear history** empties the list. Runs that are still waiting or running are kept.
- The columns are **STATE**, **ACTION**, **TRIGGER** (what started it), **QUEUE**, **QUEUED** (when it was put in
  line) and **TIME** (how long it took).

### Look at one run

1. Click **Home** in the left rail, then **History**.
2. Click a run in the list. Its details open on the right: the steps, **Variables when queued** and **Variables after
   the run (added or changed ones are coloured)**.
3. Use the buttons above them:

| Button | What it does |
| --- | --- |
| **Run current action with these variables** | Runs the action again. See [Run it again](#run-it-again). |
| **Preview with these variables** | Shows what it would do, without running. See [Preview it first](#preview-it-first). |
| **Cancel run** | Stops a run that is still waiting or running. |
| **Open failed step** | Opens the step that failed on the Actions page (only after a failure). |
| **Show the run that started it** | Jumps to the run of the action that started this one (only for runs started by another action). |
| **Copy details** | Copies the steps and variables as text, for a question on Discord or in an issue. |
| **Open action** | Opens the action on the Actions page so you can change it. |

**Copy details** leaves out passwords, keys, account names and ids and e-mail addresses. Chat messages stay in, so read
it before you share it.

### The steps of a run

**Steps** shows what the run did, in order:

- **Passed**, **Failed**, **Cancelled**, **Running** or **Skipped**, and how long the step took. A skipped step says
  why: **Turned off**, or **Not reached** because the run ended before it.
- A failed step shows its error in red (long errors are cut after 500 characters). **Open failed step** opens it on
  the Actions page. You can also click any step to open it.
- **Carried on** next to a failed step: the step came from another bot, and that bot went on here too. For example, OBS
  was closed or a scene was gone. The next steps still ran, except the ones that needed this step. The run counts as
  failed, so you can see that something was missing.
- An **If** or **Switch** shows which way it went, like `took True`. A **While** shows how often it ran. Steps inside
  another step are moved to the right.
- Steps that ran at the same time show their lane, like `lane 2`.
- A step that ran another action has **Show the run it started**. That run has its own steps, and **Show the run that
  started it** takes you back. A step remembers at most 10 runs it started, so a loop that runs an action 50 times
  links only the first 10.

A run keeps up to 100 steps. A long loop keeps its start, its end and every failure. An action with **Exclude from
history** (under **More**) keeps no history at all.

### Run it again

**Run current action with these variables** runs the action as it is **now**, with the variable values that run had.
For example: an alert failed because OBS was closed. Open OBS, select the failed run and click it. It is a real run, so
the alert really shows.

- **You changed the action since that run.** Cuebot says "This action changed since that run" and waits. **Run it now**
  runs the changed action, **Cancel** runs nothing.
- **You deleted the action.** Cuebot says so and asks which action to run instead. It never picks one by itself, not
  even one that has the same name.

### Preview it first

**Preview with these variables** shows what the action, as it is now, would do with the variable values that run had.
It is marked **Preview, nothing ran**: no step runs, nothing is sent and nothing is saved. Steps that cannot be previewed
say so, and what they set is unavailable in the steps after them. See [Preview effects](action-editor.md#preview-effects).

- **You changed the action since that run.** The preview says so and shows the action as it is now.
- **You deleted the action.** There is nothing to preview.

The preview is gone when you click **Close preview** or select another run.

## Trigger viewer

The **Trigger viewer** tab shows every event that comes in, like a follow, a chat message or a scene change, even when
no action uses it.

![The Trigger viewer tab: a search box, Pause and Clear, and a list of events like Twitch › Follow and Twitch › Subscription with their values](../../assets/shots/actions/home-history-trigger-viewer.png)

1. Click **Home** in the left rail, then **History**, then the **Trigger viewer** tab.
2. Wait for the event (or make it happen, for example with **Test…**).
3. Click the event in the list. On the right you see its **Variables** and **Why did (or didn't) this run**.

**Why did (or didn't) this run** lists every action with a trigger for this event, and what happened:

- **Ran**: **Show run** takes you to its steps on the Action history tab. "Ran" can also mean the run is still waiting
  in its queue.
- **Did not run**: the reason, with the values. For example: "Minimum viewers is 10, but this event has viewers = 3."
  Other reasons are: the action or its trigger is off, you were not live, a cooldown is running, another trigger with a
  narrower range took the event, or checking the trigger failed.
- **Already started**: another trigger of the same action was first. An action runs once per event.
- **Open action** opens the action on the Actions page.

Your action is not in the list? Then it has no trigger for this event. **Check another action** lets you pick any action
and says what it would do with this event now. Nothing runs.

A chat command is checked before it becomes an event of its own. When it is on cooldown you see a **Command cooldown**
event, and when the viewer may not use it a **Command denied** event. A command that is off, or that is not for that
platform, shows nothing more than the chat message.

The other controls:

| Control | What it does |
| --- | --- |
| **Search event type, trigger or variable** | Shows only the events that match. |
| **Pause** | Stops the list from moving, so you can read it. Your actions still run as normal. |
| **Clear** | Empties the list of events. |
| **Create action from this trigger** | Makes a new action that starts on this kind of event, and opens it. If the event fits more than one trigger type, pick the one you want first. |

Cuebot keeps this for the last 500 events that a trigger listens for, with up to 40 triggers each, while it is open.

## Something wrong?

| Problem | Fix |
| --- | --- |
| The list is empty after a restart | History is kept only while Cuebot is open. |
| An action never shows up | It has **Exclude from history** ticked under **More**, or it never started: check the **Trigger viewer**. |
| My action is not under **Why did (or didn't) this run** | It has no trigger for this event. Use **Check another action**, or **Create action from this trigger**. |
| A run says **Ran**, but nothing happened yet | It is waiting in its queue. Click **Open Queues**. |
| A helper action failed and I can't see why | Select the run that started it and click **Show the run it started** on the step. |
