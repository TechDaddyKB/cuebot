# History

**History** shows what Cuebot did and why: every action that ran, and every event that came in. It is the first place
to look when an action did not do what you expected.

![The History page](../../assets/screens/page-history.png)

## Action history

**Chat > History** lists every run: what ran, what started it and the values it had. Select a run to see its steps and
variables. **Cancel run** stops one that is still going. **Open action** jumps to the action. **Open Queues** opens the
[Queues](queues.md) page, and **Clear history** empties the list.

### The steps of a run

**Steps** shows what the run did, in order:

- **Passed**, **Failed**, **Cancelled**, **Running** or **Skipped**, and how long the step took. A skipped step says
  why: **Turned off**, or **Not reached** because the run ended before it.
- A failed step shows its error in red. **Open failed step** opens it on the Actions page. You can also click any step to
  open it.
- An **If** or **Switch** shows which way it went, like `took True`. A **While** shows how often it ran. Steps inside
  another step are moved to the right.
- Steps that ran at the same time show their lane, like `lane 2`.
- A step that ran another action has **Show the run it started**. That run has its own steps, and **Show the run that
  started it** takes you back.

A run keeps up to 100 steps. A long loop keeps its start, its end and every failure. Steps are kept in memory only:
they are gone when Cuebot closes. An action with **Exclude from history** keeps none.

**Copy details** copies the steps and variables as text, for a question on Discord or in an issue. Passwords, keys,
account names and ids and e-mail addresses are left out. Chat messages stay in, so read it before you share it.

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

The preview is gone when you close it or select another run.

## Trigger viewer

The **Trigger viewer** tab shows every event that comes in, like a follow, a chat message or a scene change, even when
no action uses it. Select one to see its variables and **Why did (or didn't) this run**: every action with a trigger for
this event, and what happened.

- **Ran**: **Show run** takes you to its steps.
- **Did not run**: the reason, with the values. For example: "Minimum viewers is 10, but this event has viewers = 3."
  Other reasons are: the action or its trigger is off, you were not live, a cooldown is running, another trigger with a
  narrower range took the event, or checking the trigger failed.
- **Already started**: another trigger of the same action was first. An action runs once per event.

Your action is not in the list? Then it has no trigger for this event. **Check another action** lets you pick any action
and says what it would do with this event now. Nothing runs.

A chat command is checked before it becomes an event of its own. When it is on cooldown you see a **Command cooldown**
event, and when the viewer may not use it a **Command denied** event. A command that is off, or that is not for that
platform, shows nothing more than the chat message.

Cuebot keeps this for the last 500 events that a trigger listens for, with up to 40 triggers each.

Two handy buttons:

- **Create action from this trigger** makes a new action that starts on this kind of event, and opens it.
- **Pause** stops the list from moving, so you can read it. Your actions still run as normal.
