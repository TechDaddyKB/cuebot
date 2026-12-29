# The action editor

The action editor is where you make and change actions: give them a name, pick what starts them (triggers) and list
what they do (steps; Streamer.bot calls them sub-actions). For example: a **Welcome raiders** action with a **Raid** trigger and a chat message step.
This page walks through every part of it, step by step: the list of actions, the action's header and its **More**
menu, the **When this happens** column, and the **Steps** tab (the list editor). The **Flowchart** tab has
[its own page](flowchart.md). New here? Do [Your first action](your-first-action.md) first.

!!! tip "Where to find it"
    **Automation** (left rail) › **Actions**. Or press ++ctrl+k++ and type "actions".

![The Actions page: the action list on the left, When this happens in the middle, the editor with the Steps tab on the right](../../assets/shots/actions/automation-actions-editor-list.png)

## Start from nothing

Click **+ New**. A new action has nothing in it yet, so the editor asks you two things:

1. **When should it run?** Click one of the common ones, like **Twitch follow** or **Chat command**. **Something
   else…** opens the search window with every trigger. You can skip this one: an action without a trigger still runs with
   the **Run** button, from a [chat command](../chat/commands.md), a [hotkey](hotkeys.md) or another action.
2. **What should it do?** Click **Play a sound**, **Send a chat message**, **Speak out loud**, **Switch OBS scene** or
   **Show an alert**. **Something else…** opens the search window with every step.

After that, the settings of what you picked open: choose the sound file with **Browse…**, or type the message. Give the
action a name at the top, and click **Test…** to try it. The same two questions are on the **Flowchart** tab.

## The three columns

The page has three columns:

| Column | What it holds |
| --- | --- |
| **Actions** (left) | All your actions, sorted into folders by group. |
| **When this happens** (middle) | The triggers of the selected action, and the settings of the trigger you click. |
| **Editor** (right) | The selected action: its name, buttons, and the **Steps** and **Flowchart** tabs. |

!!! note "Narrow window"
    When the Cuebot window is narrower than about 1280 pixels, the **When this happens** column folds away and becomes a
    **Triggers** tab next to **Steps** and **Flowchart**. Everything in it works the same.

    ![A narrow window: the Triggers column has become a tab between Steps and Flowchart](../../assets/screens/actions-narrow.png)

## The actions list

At the top you see **Actions** and how many there are, like `12 actions`. While you search it shows how many match,
like `4 of 12`.

| Button | What it does |
| --- | --- |
| **+ New** (blue) | Adds an empty action called `New action` (or `New action 2`, ...) and selects it. |
| Copy icon | **Duplicate** (++ctrl+d++): makes a full copy of the selected action, called `Name (copy)`. |
| Bin icon | **Delete**: deletes the selected action at once. |

### Find an action

1. Click the **Search actions** box above the list.
2. Type a few letters, like `alert`. The list shrinks as you type. It looks at the action's name *and* its group, so
   `alerts` shows every action in the **Alerts** folder.
3. Clear the box to see every action again.

![Typing alert in the search box: the count says 4 of 12 and only the Alerts folder is left](../../assets/shots/actions/automation-actions-search.png)

### Folders

Actions are sorted into folders by their **Group**, A to Z, with the **No group** folder (actions without a group)
always at the top. Inside a folder they are sorted by name. The number on the right of a folder is how many actions it
holds.

- To move an action to another folder, select it and type the folder's name in the **Group** box at the top of the
  editor. A new name makes a new folder.
- To rename a whole folder, change the group of each action in it (or select them all and use **Move to group**, see
  [Work on several actions at once](#work-on-several-actions-at-once)).

**Each row** shows the action's name and, under it, its trigger: `Raid`, `No triggers`, or `Follow +1` when it has more
than one. A **faded row** with an **Off** badge is an action that is switched off, like **Cheer reaction** in the
picture. Point at the badge: you can switch it on with ++ctrl+o++ in the list.

### Delete an action, and bring it back

1. Click the action in the list.
2. Click the bin icon above the list. The action is gone at once.
3. Changed your mind? A line above the search box says **Deleted 'Name'.** Click **Undo delete** (or press ++ctrl+z++
   while no action is selected). The action comes back in its old place, with its triggers, its sub-actions and its
   undo history.

Cuebot remembers the last 20 deleted actions until you close it. The **×** on that line hides it, and then the deleted
actions are gone for good.

With the keyboard: click the action, press ++delete++. The line under the buttons says *Press Delete again to delete
the action 'Name'.* Press ++delete++ again within 5 seconds to delete it.

### Right-click an action

| Menu item | What it does |
| --- | --- |
| **Copy action** (++ctrl+c++) | Copies the whole action, with its triggers and sub-actions. |
| **Paste** (++ctrl+v++) | Pastes what you copied. A copied action is added as a new action. |
| **Duplicate action** (++ctrl+d++) | Same as the copy icon. |
| **Export to code** › **C#** / **Python** | Makes a copy of the action that runs as one script, and switches this one off. See [Turn an action into code](../developers/export-to-code.md). |
| **Delete action** | Deletes it. **Undo delete** brings it back. |

Keys while the list has the focus (click an action first):

| Key | What it does |
| --- | --- |
| ++delete++ | Asks first, then deletes on the second press (see above). |
| ++ctrl+o++ | Switch the action on or off. |
| ++ctrl+c++ / ++ctrl+v++ / ++ctrl+d++ | Copy, paste, duplicate the action. |
| ++ctrl+a++ | Select every action in the list. |

### Work on several actions at once

1. Click the first action.
2. Hold ++ctrl++ (++cmd++ on a Mac) and click more actions to add them, or hold ++shift++ and click to select a whole
   run of actions.
3. With two or more selected, a panel saying **N actions selected** takes the place of the editor:

| In the panel | What it does |
| --- | --- |
| **Turn on** / **Turn off** | Switches all of them. ++ctrl+o++ does the same: if any are off, the first press turns them all on. |
| **Duplicate** | Makes a copy of each one and selects the copies. |
| **Copy** | Copies them all. Paste them here or into another Cuebot. |
| **Delete** | Deletes them all. **Undo delete** brings them all back, in their old places. In the list, ++delete++ asks first. |
| **Move to group** | Type or pick a group and click **Move**. Leave it empty to take them out of their group. |
| **↶** / **↷** | Undo or redo the last change made here, on all of them at once. |

The right-click menu works on the whole selection too. If you edited one of the actions after a bulk change, undo
leaves that one as it is and tells you. Click a single action to go back to editing it.

## The action header

At the top of the editor:

| Part | What it does |
| --- | --- |
| Name box | The action's name. Other steps find it by this name (like **Run action**), so keep it unique. When you rename it, those steps, deck buttons, hotkeys and chat quick actions follow. Chat commands follow too. A name stored in a variable or a script does not. |
| **Group** box | The folder it sits in. Type a new name to make a new folder. |
| **On** / **Off** switch | The whole action on or off. An action that is off never starts from its triggers. **Run**, the **Run action** step, hotkeys and deck buttons can still start it. |
| **Run** | Starts the action now, with no trigger values. |
| **Test…** (++f5++) | Starts it as if a trigger fired, with values you type. See [Testing](#testing-run-and-test-trigger). |
| **↶** / **↷** | Undo and redo (++ctrl+z++ / ++ctrl+y++). Greyed out when there is nothing to undo or redo. |
| **More** | Copy, paste, export and the action's settings. See below. |

Under the buttons, two short lines can appear:

- The result of the last **Run** or test: `'Welcome raiders' completed`, `'Welcome raiders' failed — see Dashboard log`,
  or for a test `Test of 'Welcome raiders' failed or was cancelled — see Dashboard log`.
- What your last edit did: `Copied 1 sub-action.`, `Pasted 2 triggers into 'X'.`, `Undone.`, and so on.

## Action settings: the More menu

The **More** menu holds the action's own settings: which queue it waits in, and how its steps run.

1. Select the action in the list.
2. Click **More** (next to the undo buttons). A panel drops down.
3. Use the buttons at the top, or tick the settings at the bottom. They save at once.
4. Click anywhere outside the panel to close it.

![The More menu open: Copy, Paste, Export to code C# and Python, the Queue list, and five tick boxes from Allow concurrent runs to Exclude from history](../../assets/shots/actions/automation-actions-more-menu.png)

| Item | What it does | Default |
| --- | --- | --- |
| **Copy** | Copies the selected trigger or sub-action, or the whole action when nothing is selected (++ctrl+c++). | — |
| **Paste** | Pastes an action, sub-actions or triggers, also from another Cuebot (++ctrl+v++). | — |
| **Export to code** **C#** / **Python** | Makes a copy of this action that runs as one C# or Python script, and switches this one off. See [Turn an action into code](../developers/export-to-code.md). | — |
| **Queue** | Which waiting line the runs use. **Default**, or a queue you made on the **Queues** page. Pause, resume and **Blocking** are set there. See [Queues](queues.md). | **Default** |
| **Allow concurrent runs (Default queue only)** | Only for actions in the **Default** queue. Off: when the action starts again while it is still running, the new run waits. On: runs may overlap. Has no effect for actions in a named queue, which follow that queue's **Blocking** setting. | Off |
| **Random action** | Runs only **one** of the top-level sub-actions, picked at random. See [Random action](#random-action-and-weights). | Off |
| **Concurrent sub-actions** | Runs all top-level sub-actions at the same time instead of one after another. Greyed out (and ignored) while **Random action** is ticked. | Off |
| **Always run** | Starts even while the action's queue is paused. It does not jump the line of a busy **Blocking** queue. | Off |
| **Exclude from history** | Keeps runs out of the **Pending** and **History** lists. Handy for actions that run very often, like a chat logger. | Off |
| **Carry on after a failed step** | A step that fails ends only the list it is in, like one branch or one group. The steps after that list still run. See [When a step fails](logic-and-branches.md#when-a-step-fails). | Off |

The **ACTION** box on the [flowchart](flowchart.md) sums these up in small text, like `Runs queued`,
`Runs concurrently`, `Queue: Alerts`, `· one random step`, `· steps in parallel`, `· always runs` or
`· carries on after a failed step`.

### Random action and weights

With **Random action** ticked, Cuebot picks **one** enabled top-level step each time and runs only that one. Great
for "play one of three sounds".

1. Click **More** and tick **Random action**.
2. Each top-level step now shows a badge, like `Weight 1 · 33%`.
3. Click a step. Under the list, set its **Weight**: a bigger number means a bigger chance.

![Random action ticked: each Play sound step shows its weight and chance, like Weight 2 · 50%, and the selected step has a Weight box](../../assets/shots/actions/automation-actions-random-action.png)

- In the picture, airhorn (weight 2) has 50%, drumroll and tada (weight 1) have 25% each.
- Weight `0` means "never picked" (unless every step is 0; then all are equally likely).
- Steps that are switched off are never picked; their badge says `disabled`.

A **Group** step with **Run one random step** ticked does the same for the steps inside it. See
[Logic and branches](logic-and-branches.md#pick-one-at-random).

## Locked: approve an imported action

An action that came from someone else can carry a lock. It has a **Locked** badge in the list, and nothing starts it until
you have read it and approved it: no trigger, chat command, timer, **Run** button, hotkey, deck button, script or other
app. Not every import adds a lock: Streamer.bot imports and Cuebot files work as they always did. A Cuebot file keeps the
lock of an action that had one.

1. Click the action. The box above its steps says why it is locked.
2. Read the whole action. The box lists steps that need an extra check. Click **Show** to see a step’s settings.
   Click **Review** to return to the list.
3. Tick each step you trust. Delete any step you don’t want to run.
4. Click **Approve**. It stays greyed out until every step in the box is ticked.

**Approve** lets the whole action run, including steps that post in chat, change points, moderate viewers, switch scenes,
or use a paid voice. Check those too. They don’t have a separate tick.

These steps need their own tick even when they are switched off.

| Reason in the box | Steps like |
| --- | --- |
| Runs script code on your computer. | **Run C# code**, **Run Python code** |
| Runs a program on your computer. | **Run program** |
| Presses keys or moves the mouse. | Keyboard and mouse steps |
| Reads or changes files or the clipboard on your computer. | **Write file**, reading and deleting a file, **Play sound** |
| Sends requests to the internet or to devices on your network. | Web requests, WebSocket, Discord webhooks, browser source addresses, deck button pictures, custom Streamlabs alerts |
| Controls a device or another app. | Lights, audio mixers, the microphone and OBS hotkeys |
| Sends raw requests to another app, which can do anything that app can. | Raw OBS requests, OBS filter and transition settings, Meld item properties |
| Reads OBS settings, which can hold your stream key or other logins. | **Get stream destination**, **Get input settings** |
| Can change or clear a lot of what Cuebot has saved, all at once. | **Clear users from group**, resetting counters or stream totals, switching a whole action group |
| Changes things on your computer that Cuebot cannot check. | Everything else that can change your computer |

**After you approve it**, the action locks again only when a step like these is added or its settings change. Then the box
asks about that step alone. A new name, another trigger, a different chat message, or moving steps does not lock it.
You approve the saved settings. Cuebot won’t ask again if a file or program changes on disk, or if a variable gets
a new value. For example, if a web address includes `%message%`, a viewer can change where the request goes.
The box says so under each such step: which values are filled in only when it runs, and when a file or program outside
Cuebot can change. Check who controls each value before approving.

Code inside a locked action does not run either: not at startup, and not through **Run C# method** from another action.
A store item whose action is locked is not sold, so nobody pays for nothing. If an import replaces an action that had a
lock, you approve the new version.

An action that names a locked action in **Run action** is locked too. Click **Open** to go to the action it needs.
If the name comes from a variable, Cuebot can check it only when that step runs. Earlier steps may already have run.
A chat command linked to a locked action by a trigger for that specific command uses no cooldown. A trigger for
any command doesn’t hold other commands back.

If you bring an action over from another bot’s profile, a copy of it starts off and needs your approval too.
The same applies when you replace the action or its command rules, or undo that replacement.

A copy of a locked action is locked as well. Only you can approve an action, here in Cuebot: a mod or another app cannot.

## The Triggers column

The header says **Triggers** and how many the action has. With none, it says *No triggers yet: the action runs only
when started by hand, a command or another action.*

### Add a trigger

1. Click **+ Add trigger** at the top of the column.
2. The **Add trigger** window opens. Type a few words, like `twitch follow` or `obs scene`. See
   [The search window](#the-search-window).

    ![The Add trigger window, searching for "twitch": the matching triggers, the selected one's description at the bottom, and the Add button](../../assets/shots/actions/automation-actions-trigger-picker.png)

3. Click a line to read what it does in the box at the bottom.
4. Click **Add** (or press ++enter++). The trigger is added at the end of the column and selected.

### Each trigger

Each row shows the trigger's name, its group (like **Twitch**), a short summary of its settings (like
`Minimum viewers: 0`), and an **on/off switch**. A trigger that is off no longer starts the action; the action's other
triggers still do.

Click a trigger to see its details under the list:

![The Raid trigger selected: TRIGGER · Twitch, its explanation, the On switch, Only while live, Minimum viewers and Variables this gives your action](../../assets/shots/actions/automation-actions-trigger-details.png)

- **TRIGGER · Twitch** and its name, then a plain explanation of when it fires.
- **On** / **Off**: the same as the switch in the list.
- **Always run**: only on triggers with a minimum and a maximum, like bits or viewers. See below.
- **Only while live**: the trigger only fires while you are live, on any connected platform or on the ones you tick. A
  platform Cuebot has not heard from yet counts as offline. **Test trigger** still works while offline.
- Its **settings** (often called filters): they make the trigger pickier. A channel point trigger can be set to one
  reward, a command trigger to one command. Each setting has a hint under it.
- **Variables this gives your action**: click to open it. It lists the `%words%` this trigger hands your action, like
  `%user% — The display name of the raiding streamer`. You can select and copy them.

![Variables this gives your action, opened: %user% and %userName% with what they hold](../../assets/shots/actions/automation-actions-trigger-variables.png)

### Range triggers and Always run

Some triggers have a range, like a Cheer with **Minimum bits** and **Maximum bits**. When one event matches several
triggers **of the same kind**, only the trigger with the **narrowest** range runs. This counts across **all your
actions**, not just inside one action.

- A blank minimum, or a blank or `0` maximum, means "no limit" on that side, so such a trigger has the widest range.
- **Example:** you have a Cheer trigger for 100 to 100 bits in **Big cheer**, and a Cheer trigger with no limits in
  **Thanks**. A 100-bit cheer only starts **Big cheer**, even though they are different actions. A 50-bit cheer
  starts **Thanks**.
- Tick **Always run** on a trigger to make it run anyway, even when a narrower one matches. In the example, tick it on
  **Thanks** to thank every cheerer, also the big ones.

### Remove, copy or move a trigger

- **Delete**: select the trigger and press ++delete++, or click the bin button above the sub-action list (it deletes
  whatever is selected). On the **Flowchart**, select its box and press ++delete++.
- **Copy / Duplicate**: select it and press ++ctrl+c++ or ++ctrl+d++. A pasted trigger goes after the selected
  trigger, or at the end. You can paste triggers into another action, too.
- The order of triggers does not matter: any one of them starts the action, so there is nothing to move.

## The Steps tab (the list editor)

### The toolbar

On the left it counts the steps of the main list, like `2 top-level` (steps inside branches are not counted).

| Button | What it does |
| --- | --- |
| **↑** / **↓** | Move the selected sub-action up or down, inside its own list (++ctrl+up++ / ++ctrl+down++). |
| Bin icon | Delete the selected sub-action, with everything inside it (++delete++). Also deletes a selected trigger. |
| **+ Add step** | Opens the search window. The new step goes after the selected sub-action, or into the selected branch. |

### Add a step

1. Click the step the new one should come **after** (or a branch line like **↳ True**, see
   [Branch steps in the list](#branch-steps-in-the-list)). Click nothing to add at the end.
2. Click **+ Add step**.
3. In the **Add step** window, type a few words, like `obs scene`.

    ![The Add step window, searching for "obs scene": every OBS step with "scene" in it, and the description of the selected one](../../assets/shots/actions/automation-actions-step-picker.png)

4. Pick a line and click **Add**. The new step is selected, and its settings open under the list.
5. Fill in its settings. They save by themselves.

### Where a new step goes

| What is selected | The new (or pasted) step goes … |
| --- | --- |
| A sub-action | right after it, in the same list (inside the same branch). |
| A branch line, like **↳ True** | at the end of that branch. |
| Nothing, or a trigger | at the end of the main list. |

After adding, the new step is selected, so the next one you add goes right after it.

### The list

Each row is one step:

- A **switch** on the left. Turn it off to skip the step without deleting it. A step that is off is skipped when the
  action runs, together with everything inside it.
- The step's **name** in bold, and under it a short **summary** of its settings, like `%viewers% · greater than · 10`.
- The step's **group** on the right, like **Twitch**, **OBS** or **Logic**.
- A **weight badge**, like `Weight 1 · 25%`, when one step is picked at random.

Steps with branches show them as lines starting with **↳**, like **↳ True** and **↳ False**, with their steps
indented underneath. A **Group** step is drawn as a tinted box with a coloured bar on the left, in the group's colour.
See [Branch steps in the list](#branch-steps-in-the-list).

### A step's details

Click a step and its details open under the list:

![The If step selected: under the list, STEP · Logic, its explanation, the On switch, and the settings Value and Operator](../../assets/shots/actions/automation-actions-step-details.png)

- **STEP · Logic** and the step's name, then a plain explanation of what it does.
- **On** / **Off**: the same as the switch in the list.
- **Weight**: only when one step of the list is picked at random. *0 = never picked.*
- Its **settings**. There are text boxes (some suggest values as you type), bigger boxes for long text, tick boxes,
  drop-down lists and, for code steps, a code editor. Each has a hint under it.
- **Variables this adds for the next steps**: click to open. The `%words%` this step creates, which the steps after it
  can use. For example **Split text into inputs** adds `%input0%`, `%input1%`, ...
- A reminder at the bottom: words in `%` signs are swapped for real values, words in `~` signs are saved values.

Changes save by themselves. Typing in a box counts as one undo step per pause.

### Moving steps

- **↑** / **↓** (++ctrl+up++ / ++ctrl+down++) move a step one place, inside its own list.
- ++ctrl+home++ / ++ctrl+end++ move it to the top or bottom of its own list.
- These never move a step into or out of a branch. To do that, drag it on the [Flowchart](flowchart.md#move-a-step-to-another-place-rewire),
  or copy it, select the place you want, paste, and delete the old one.

### Work on several sub-actions at once

1. Click a step.
2. Hold ++ctrl++ (++cmd++ on a Mac) and click more steps, or hold ++shift++ and click to select a run of steps.
   ++ctrl+a++ selects the whole list. A selection stays inside **one list**: clicking a step in another branch starts
   a new selection there.
3. Buttons appear under the list in place of the step's details. ++esc++ goes back to one step.

- **Turn on** / **Turn off**, **Duplicate**, **Copy** and **Delete** work on all of them.
- **Group** (++ctrl+g++) puts them in a new [Group](logic-and-branches.md#group-a-folder-for-steps) where the first one was.
- **↑** / **↓**, ++ctrl+home++ and ++ctrl+end++ move them together and keep their order.
- **Paste** puts what you copied after the last selected step.

Each of these is **one** undo step. The flowchart works on one box at a time, so opening it goes back to one selected step.

### Right-click menu

Right-click a step (it gets selected first) for:

| Menu item | What it does |
| --- | --- |
| **Copy** (++ctrl+c++) | Copies the step with everything inside it. On a branch line it copies that branch's steps. |
| **Paste** (++ctrl+v++) | Pastes after the selected step, or into the selected branch. |
| **Duplicate** (++ctrl+d++) | Puts a copy right under the step. |
| **Delete** (++delete++) | Deletes the step and everything inside it. ++ctrl+z++ brings it back. |
| **Put in a new group** (++ctrl+g++) | Puts the selected steps in a new **Group**, where the first one was. |
| **Copy whole action** | Copies the entire action. |
| **Undo** / **Redo** | Same as ↶ and ↷. |

## The search window

**+ Add trigger** and **+ Add step** open the same kind of window, titled **Add trigger** or **Add step**.

1. Type words in the search box. **Every word must appear**, in any order: `obs scene` finds **OBS › Set scene** and
   **OBS › Create scene**. Lines whose name matches come first; after them come lines that only mention your words in
   their description.
2. The first match is selected for you. ++up++ / ++down++ move the selection.
3. Read the description of the selected line in the box at the bottom. Point at any line to see its description too.
4. ++enter++, a double-click or **Add** adds it. ++esc++ or **Cancel** closes the window.

Each line shows the group in grey (like **OBS**) and then the name. Some lines also have a small coloured word on the
right, like **Untested**, **Partly tested** or **Experimental**. It means that part of Cuebot has not been tried (or
not fully tried) with the real app or service yet. Point at it to read why, or see
[What's experimental](../help/experimental.md).

## Testing: Run and Test trigger

**Run** starts the action now, without trigger values. `%user%` and friends stay empty, so text shows them as typed,
and a step that needs a number from them (like `$math(%bits% / 10)$`) fails. So does a deck button, unless you give it
the values under its **Variables** (for example `bits=100`). Use **Test…** to try such an action.

### Test an action with pretend values

1. Select the action.
2. Click **Test…** (or press ++f5++). The **Test trigger** window opens.
3. Under **Run as if this trigger fired**, pick the trigger to pretend (or **Custom arguments only** at the bottom).
4. Check the lines under **Arguments (one name=value per line)**. Change the values you care about.
5. Click one of the buttons:
    - **Check trigger match**: says whether an event like this would start the action now, and if not, why
      ("Minimum viewers is 10, but this event has viewers = 3"). It runs nothing and uses up no cooldown.
    - **Preview effects**: shows what the action would do, step by step, without running it. See
      [Preview effects](#preview-effects).
    - **Run for real with test values**: runs the action now. Only the values are made up: chat messages are really
      sent, OBS really changes and every other effect happens.
    - **Cancel**: closes the window.

![The Test trigger window: Run as if this trigger fired set to Twitch › Raid, Arguments with user=TestUser and viewers=3, the help line, the bold warning and the four buttons](../../assets/shots/actions/automation-actions-test-trigger.png)

About the **Arguments** box:

- It starts with a made-up value for each of the chosen trigger's variables: a raid gets `user=TestUser` and
  `viewers=3`, a cheer gets `bits=100` (or the trigger's **Minimum bits**, if higher), a Super Chat gets `amount=5`
  and `currency=USD`. Change them as you like; picking another trigger starts again from its own values.
- The values become `%name%` variables. Values that look like numbers become real numbers, and `true` / `false`
  become yes/no values.
- Empty lines and lines starting with `#` are skipped. A bad line shows an error, like `Line 3: expected name=value`,
  and nothing runs.
- Cuebot also adds the trigger's own values: `%triggerType%`, `%triggerName%`, `%triggerCategory%`, `%eventType%` and
  `%eventSource%`, and `%isTest%` = `true`.
- The trigger's settings (filters) are not checked when you run it. The run waits in the action's queue like a real one.

Every run, real or test, also gets these values: `%actionName%` (the action's name), `%actionId%`, `%runId%` (this
run's own id), `%queueName%` (the queue it waited in) and `%actionQueuedAt%` (when it was started).

**Run** and **Run for real with test values** are **real**: the steps really happen. Every run also shows up on the
[History](history.md) page, unless the action has **Exclude from history** ticked.

### Preview effects

**Preview effects** in the Test trigger window follows the action's steps and shows what they **would** do. It is marked
**Preview, nothing ran**: no step runs, nothing is sent, opened or saved, and it does not show up in
[History](history.md). Click a line to open its step.

What it can show:

- **Logic:** If, Switch, While, Group, Run at the same time, Stop, the loop steps, and **Run action** when every step of
  the other action can be previewed. Delays are shown, not waited for.
- **Variables:** Set variable, Split text into inputs, Pick color, and Get global variable with the value it has now.
- **Chat messages** on Twitch, YouTube, Kick and Rumble, and to any platform, with the variables filled in.
- **OBS:** changes to scenes, sources and filters. They are made from the step's settings only. Cuebot does not ask OBS,
  so it cannot tell whether the scene exists.

Everything else says **Not previewed**: code, programs, files, web requests, changes to global variables and user
variables, sounds, speech, integrations, streaming and recording, queues, and so on.

- **Unavailable values.** Cuebot cannot know what a step that is not previewed sets, so it does not guess. After it you
  see, for example, `[%user%: set by a step that is not previewed]`, even for a variable that had a value before. Steps
  known to leave variables alone, like **Write to log**, do not do this.
- **Random is not picked.** A random step shows every possibility with its chance, and a random number shows
  `one of 1 to 6`.
- **Both ways.** When an If depends on something unavailable or random, both ways are shown as **Might do**.
- **Limits.** A loop is followed for 50 rounds and a preview for 3,000 steps and 3 seconds. It lists 200 lines and says
  when it ends early.

A preview assumes that every step works, and does not follow other actions or anything that happens meanwhile. It uses
the values as a real event would, so `%isTest%` is `false`. It does not check the trigger's settings: use **Check trigger
match** for that.

## Copy, paste and duplicate

What ++ctrl+c++ copies depends on what is selected:

| Selected | Copies |
| --- | --- |
| An action in the actions list (the list has the focus) | the whole action |
| A trigger | that trigger |
| A sub-action | that step, with its branches and everything inside |
| A branch line (like **↳ True**) | the steps in that branch (an empty branch copies nothing) |
| Nothing in the action | the whole action |

Cuebot puts the copy on your computer's clipboard too, as text. So you can paste it into **another Cuebot**, or send
it to a friend in Discord, and they paste it with ++ctrl+v++ on their Actions page. Random text on the clipboard is
ignored: only things Cuebot copied can be pasted.

Pasting always makes fresh copies. A pasted action whose name is taken gets `(copy)`, `(copy 2)`, ... added.

**Duplicate** (++ctrl+d++) copies and pastes in one go: a selected step is copied right under itself, a selected
trigger right after itself. A selected branch line (like **True** or **Steps**) is part of its sub-action, so
++ctrl+d++ does nothing there: select the sub-action itself to copy it with all its branches. With nothing selected,
the whole action is duplicated.

## Undo and redo

- Each action has its **own** undo history. Switching to another action and back keeps it.
- It remembers up to 100 changes, until you close Cuebot.
- Typing in one box is merged into one undo step per pause. Ticking a box is one step each.
- Moving boxes on the flowchart and **Auto-arrange** can be undone too.
- A deleted **whole action** comes back with **Undo delete** (see [the actions list](#delete-an-action-and-bring-it-back)).
  Actions deleted together come back together.
- A change to [several actions at once](#work-on-several-actions-at-once) is one undo step while they are still selected.

## Keyboard shortcuts

These work on the Actions page when you are **not** typing in a text box (in a text box, ++ctrl+c++, ++ctrl+v++
and ++ctrl+z++ work on the text as usual). They work the same in the list and on the flowchart.

| Key | What it does |
| --- | --- |
| ++f5++ | **Test…** for the selected action. |
| ++ctrl+c++ / ++ctrl+v++ | Copy / paste (see above). |
| ++ctrl+d++ | Duplicate the selected step or trigger (or, in the actions list, the action). |
| ++delete++ | Delete the selected sub-action (the step list must have the focus; in the flowchart also triggers). In the actions list: delete the action, after a second press. |
| ++ctrl+z++ | Undo. |
| ++ctrl+y++ or ++ctrl+shift+z++ | Redo. |
| ++ctrl+o++ | Switch the selected trigger or sub-action on or off. In the actions list, or with nothing selected: the whole action. |
| ++ctrl+up++ / ++ctrl+down++ | Move the selected sub-action up / down. |
| ++ctrl+home++ / ++ctrl+end++ | Move the selected sub-action to the top / bottom of its list. |
| ++ctrl+r++ | With a **Group** step selected: jump to its **Name** box to rename it. |
| ++ctrl+g++ | Put the selected sub-actions in a new **Group**. |
| ++ctrl+a++ | Select every action (in the actions list) or every sub-action of the list. |
| ++esc++ | Close the search window or the test window. With several sub-actions selected: back to one. |
| ++home++ | On the flowchart: show the whole action. |

The **Settings** page lists every Cuebot shortcut.

## Branch steps in the list

Some steps hold other steps. In the list, their branches show as **↳** lines with the steps indented under them.

| Step | Its branches in the list |
| --- | --- |
| **If** | **↳ True** and **↳ False**. |
| **Switch** | One line per case you type, plus **↳ Default**. Change the cases and the lines change with them. |
| **While** | **↳ Body**: the steps it repeats. |
| **Group** | **↳ Steps**, inside a tinted box in the group's colour. Its summary says `2 sub-action(s), run in order` or `Runs one of 3 sub-action(s), picked by weight`. |
| **Run at the same time** | **↳ Lane 1**, **↳ Lane 2**, ... Its summary says `3 lanes at once, then the next step`. |
| Some other steps | Like **File exists** (**True** / **False**) or **Spend points** (**Paid** / **Not enough**). |

How to put steps into a branch:

1. Add the branch step, like **Logic › If**. Its branch lines appear at once, empty.
2. Click a branch line, like **↳ True**. The panel under the list says **BRANCH** and the branch name: *Sub-actions
   added now go into this branch. After the branch finishes, the action continues with the next sub-action.*

    ![The If step's True branch selected: the BRANCH panel at the bottom](../../assets/shots/actions/automation-actions-branch-selected.png)

3. Click **+ Add step** (or paste). The step goes at the end of that branch.
4. To add a step **after** the If (not inside it), select the If itself and click **+ Add step**.

![A Switch in the list: one branch line per case (red, blue|navy, ...), with the Switch's settings below](../../assets/screens/actions-switch.png)

![Run at the same time in the list: each lane holds its own steps](../../assets/screens/actions-parallel-list.png)

If you remove a case from a **Switch**, its steps are hidden but not lost: type the case again and they come back.

What each of these steps does when it runs is on [Logic and branches](logic-and-branches.md).

## Something wrong?

| Problem | Fix |
| --- | --- |
| The action never starts by itself | Check that the action and its trigger are **On**, and that **Only while live** is not ticked while you are offline. Then open **Home** › **History** › **Trigger viewer**, pick the event and read **Why did (or didn't) this run**. |
| The action says **Locked** | It came from an import and waits for you. See [Locked: approve an imported action](#locked-approve-an-imported-action). |
| Only one of two Cheer (or other range) actions runs | That is the [narrowest-range rule](#range-triggers-and-always-run). Tick **Always run** on the trigger that should run too. |
| `... failed — see Dashboard log` | A step failed. **Home** › **Dashboard**, tab **Log**, says which step and why. [History](history.md) shows the run with the failed step in red. |
| Chat shows `%user%` as a word | You used **Run**, which has no trigger values. Use **Test…**. |
| A new step landed in the wrong place | It goes after the selected step, or into the selected branch. Drag it on the [Flowchart](flowchart.md), or cut and paste it. |
| A deleted action is gone | Click **Undo delete** above the search box (or ++ctrl+z++ with no action selected), before you close Cuebot. |

Next: [The flowchart editor](flowchart.md).
