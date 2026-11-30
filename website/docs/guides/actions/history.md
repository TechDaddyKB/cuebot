# History

**History** shows what Cuebot did and why: every action that ran, and every event that came in. It is the first place
to look when an action did not do what you expected.

![The History page](../../assets/screens/page-history.png)

## Action history

**Chat > History** lists every run: what ran, what started it and the values it had. Select a run to see its
variables. **Cancel run** stops one that is still going. **Open action** jumps to the action. **Open Queues** opens the
[Queues](queues.md) page, and **Clear history** empties the list.

### Run it again

**Run current action with these variables** runs the action as it is **now**, with the variable values that run had.
For example: an alert failed because OBS was closed. Open OBS, select the failed run and click it. It is a real run, so
the alert really shows.

- **You changed the action since that run.** Cuebot says "This action changed since that run" and waits. **Run it now**
  runs the changed action, **Cancel** runs nothing.
- **You deleted the action.** Cuebot says so and asks which action to run instead. It never picks one by itself, not
  even one that has the same name.

## Trigger viewer

The **Trigger viewer** tab shows every event that comes in, like a follow, a chat message or a scene change, even when
no action uses it. Select one to see its variables. Two handy buttons:

- **Create action from this trigger** makes a new action that starts on this kind of event, and opens it.
- **Pause** stops the list from moving, so you can read it. Your actions still run as normal.
