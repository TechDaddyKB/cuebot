# The flowchart editor

Every action can be shown two ways: as a **list** of steps (the **Steps** tab) or as a **flowchart** (the
**Flowchart** tab). This is the flowchart, also called the **node editor**. It shows the same action as boxes joined
by lines. Change one view and the other changes too: there is only one action.

The flowchart shines when an action makes decisions. You can *see* which steps run when the answer is yes, which run
when it is no, and what happens at the same time.

!!! tip "Where to find it"
    **Automation** (left rail) › **Actions** › click an action › tab **Flowchart** (next to **Steps**).

![An action as a flowchart: the Raid trigger at the top, then the Welcome raiders action box, then its steps. The If splits into True and False, and a purple Celebrate group sits at the bottom](../../assets/shots/actions/automation-actions-flowchart.png)

## Open it

1. Click **Automation** in the left rail, then **Actions**.
2. Click an action in the list.
3. Click the **Flowchart** tab, next to **Steps**. The tab stays open when you click another action, until you
   switch back to **Steps** or close Cuebot.

When you open it, the whole action is fitted to the screen, but Cuebot never zooms out below 65% then, so the text stays
readable. A very long action may start partly off-screen: press ++home++ to zoom out until it all fits (see
[Moving around](#moving-around)). The flowchart likes room: make the Cuebot window wide, or full screen with ++f11++.

Above the canvas are buttons:

| Button | What it does |
| --- | --- |
| **+ Add trigger** | Adds something that starts the action. |
| **+ Add step** | Adds a box after the selected one, or at the end when nothing is selected. |
| **Show all** | Zooms and moves the view so every box fits (++home++). |
| **Auto-arrange** | Puts the boxes back in tidy rows. |
| **Snap to grid** | See [Move a box on the screen](#move-a-box-on-the-screen). |
| **How it works** | The mouse and the keys, in short. |

## Start from nothing

You can build a whole action here, without the **Steps** tab:

1. Click **+ New** above the action list, then the **Flowchart** tab. You see one box, your new action.
2. Under it, Cuebot asks **When should it run?** Click one, like **Twitch follow**. A trigger box appears above your
   action, with a line to it.
3. Cuebot also asks **What should it do?** Click one, like **Play a sound**. A step box appears below your action.
4. The settings of the new box open below the flowchart. Pick the sound with **Browse…**.
5. For the next step, click **+ Add step**, or the small **+** under the last box.

## The words: nodes, ports and wires

| Word | What it is |
| --- | --- |
| **Node** | One box. A trigger, the action itself, or one step. |
| **Port** | A small round dot on the edge of a box, where a line starts or ends. |
| **"+" port** | A dot with a **+** in it. It is an *exit* of a box: click it to add something there, drag from it to a box to connect that box there, or drop a box on it to move that box there. |
| **Plain port** | A dot without a +, on the top of a box. It is the box's *entrance*: lines arrive here. |
| **Wire** | A line from one box's exit to the next box's entrance. It shows the order: Cuebot follows the wire. |

## Reading the flowchart

Read it like a map, from top to bottom. Branches go off to the right.

![Close-up: the Raid trigger, the Welcome raiders action, an If that splits into True and False, and a purple Celebrate group](../../assets/screens/actions-flowchart-close.png)

| What you see | What it means |
| --- | --- |
| **Boxes along the top**, small label **TRIGGER · TWITCH**, orange stripe | The triggers: what starts the action. All of them wire into the action box. |
| **The box under them**, label **ACTION**, blue stripe | The action itself, with its name. Its small text says how it runs, like `Runs queued`, `Queue: Alerts`, `· one random step` or `· steps in parallel`. |
| **Boxes going down** | The steps, in the order they run. The small label is the step's group, like **TWITCH**, **OBS** or **LOGIC**; each group gets its own stripe colour. The bold text is the step's name, the small grey text a summary of its settings. |
| **A box with ports on its right side** | A step with branches, like an **If**. Each branch has its own labelled **+** port, and its steps hang to the right of it. |
| **A dashed coloured frame** | A **Group** step and everything inside it. |
| **Dashed wires** | The ends of **Run at the same time** lanes, joining the next step: "wait here until every lane is done". |
| **A faded box** | Switched off. A step that is off fades together with everything inside it. When the whole action is off, everything is faded. |
| **A thick blue border** | The selected box. When nothing is selected, the **ACTION** box has it: then copy and paste work on the whole action. |
| **A weight in the grey text**, like `Weight 2 · 50%` | The step's chance, when the action (or its group) runs one step at random. |

The canvas follows Cuebot's light or dark theme.

### Where the ports are

| Box | Ports |
| --- | --- |
| Trigger | One **+** at the bottom: adds another trigger. |
| ACTION | A plain port on top (the triggers arrive here). A **+** at the bottom: adds a step at the very start. A **+** on the right, labelled **trigger**: adds a trigger. |
| Step | A plain port on top. A **+** at the bottom: adds a step right after this one. |
| Step with branches | Also one **+** per branch on its right side, labelled with the branch name (**True**, **False**, **Steps**, **Lane 1**, ...): adds a step at the start of that branch. |

Point at a **+** port and it lights up blue, and the mouse pointer turns into a hand.

### Decisions: steps that split

A step that decides has one **+** port per way it can go: **True** and **False** on an **If**, one port per case plus
**Default** on a **Switch**, **Body** on a **While**, **Steps** on a **Group**, **Lane 1**, **Lane 2**, ... on **Run at
the same time**. Steps from other groups can split too, like **File exists** or **Spend points**. The full list is in
[Logic and branches](logic-and-branches.md#other-steps-that-branch).

![A Switch with one port per case (red, blue|navy, green, Default), a While with its Body, and a GROUP · ONE AT RANDOM frame whose steps show their weight and chance](../../assets/shots/actions/automation-actions-flowchart-switch.png)

When the branch that was chosen is done, the action carries on with the box *under* the decision (follow the long
wire on the left).

In the first picture on this page, the raid action asks **If %viewers% greater than 10**. On **True** it switches the
OBS scene and writes a big welcome. On **False** it only says thanks. Then both carry on with the **Celebrate** group.

### Groups: a frame around steps

A **Group** step draws a dashed, tinted frame around itself and the steps inside it. Its label says **GROUP**, or
**GROUP · ONE AT RANDOM** when only one of its steps runs, picked at random. The stripe and the frame use the group's
**Colour** setting. Groups can sit inside other groups; the inner frame is drawn on top.

### Doing several things at once: Run at the same time

![Run at the same time with three lanes (a sound, the VTube Studio model, a confetti source), joined by dashed wires before the chat message](../../assets/shots/actions/automation-actions-flowchart-parallel.png)

Normally one step waits for the one before it. **Run at the same time** (in the **Logic** group) starts several
little lists at the same moment. Think of a relay race where every runner starts at once.

- Its label says **AT THE SAME TIME**, and it has a **+** port for each lane: **Lane 1**, **Lane 2**, ...
- All lanes start together. Inside a lane, the steps still go one after another.
- **Dashed wires** run from the end of each lane to the next step. They mean "wait here until every lane is done".
- Want more lanes? Select the step and change **Lanes** (2 to 10) in its settings. The new port appears at once.

In the picture, a follow plays a fanfare (lane 1), makes the VTube Studio model wave and move (lane 2), and shows a
confetti source for 4 seconds (lane 3). The chat message waits for all three.
[Logic and branches](logic-and-branches.md#do-several-things-at-once) has the rules for variables and errors.

### Steps at the same time, or one at random

Under **More**, an action can run **all its steps at the same time** (**Concurrent sub-actions**), or **only one
step, picked at random** (**Random action**). The flowchart still draws them as one line going down. Only the small
text in the **ACTION** box tells you: `· steps in parallel` or `· one random step`. For a random action, each step
also shows its weight.

## Changing the action

### Add a step or a trigger at a port

1. Point at a **+** port. It lights up blue.
2. Click it. The search window opens (**Add step** or **Add trigger**).
3. Type a few words, like `obs scene`.

    ![The Add step window that opens from a + port, searching for "obs scene"](../../assets/shots/actions/automation-actions-sub-action-picker.png)

4. Pick a line with the mouse or the arrow keys, and click **Add** (or press ++enter++). ++esc++ closes the window
   without adding anything.

| Click the + … | Adds … |
| --- | --- |
| under a step | a step right after that step |
| under the **ACTION** box | a step at the very start |
| on a branch port (like **True**) | a step at the start of that branch |
| under a trigger, or the **trigger** port next to the ACTION box | another trigger |

The new step is selected, and its settings open (see [Select and edit a box](#select-and-edit-a-box)).

### Add a step anywhere on the canvas

1. Right-click an empty spot of the background.
2. Choose **Add step here…**.
3. Pick the step in the search window as above, and click **Add**.

The new box appears where you right-clicked (on the nearest grid dot when **Snap to grid** is on).

A step always has to be part of the running order, or it would never run. So the new step is added at the **end of
the action**, and a wire joins it to the step that was last. To put it somewhere else, drag it onto a **+** port, or
drag from a **+** port onto it (see [Connect boxes](#connect-boxes-by-dragging-from-a-port)).

### Move a box on the screen

Drag a box to move it. Nothing changes in what the action does: this only tidies the picture.

- Steps that hang under or inside the box you move, and that you never moved yourself, **come along**. So dragging
  an If drags its True and False steps with it.
- Moving the **ACTION** box moves the whole chain of steps under it.
- A tiny wiggle (a few pixels) is not a drag, so clicking a box never moves it by accident.
- With **Snap to grid** ticked (the default), the box's top-left corner jumps to the nearest dot of the background,
  so boxes line up easily. Untick it to place boxes freely. Cuebot remembers your choice.
- ++ctrl+z++ undoes a move.

### Move a step to another place (rewire)

1. Press the mouse button on a step box and hold it.
2. Drag the box onto a **+** port somewhere else. The port under the pointer turns **green** when you can drop there.
3. Let go. The step moves to that place in the action, together with everything inside it, and is placed neatly at
   its new spot.

Examples:

- Drag a chat step from the **False** branch onto the **True** port: it becomes the first step of True.
- Drag a step out of a group onto the **+** under the group: it now runs after the group.
- Drag the last step onto the **+** under the ACTION box: it now runs first.

Some drops are not allowed, and the port stays grey:

- A step can't be dropped on its own ports, or into its own branches (a group can't go inside itself).
- Triggers and the ACTION box can't be rewired, only moved on the screen. Trigger ports and the **trigger** port are
  not drop targets.
- If you let go anywhere else, the step simply stays where you put it on the screen.

### Connect boxes by dragging from a port

You can also do it the other way round, from the port to the step:

1. Press the mouse on a **+** port and drag. A dashed line follows the mouse.
2. Move over a step. It gets a **green** outline when it can be connected there.
3. Let go. That step (with everything inside it) moves to run at that port, exactly as if you had dropped the step on
   the port.

- Just clicking the **+** (without dragging) still opens the search window to add a new step.
- Let go anywhere that is not a green step and nothing changes.
- The same rules apply as for dropping: a step can't be connected to its own ports or inside its own branches, and
  triggers and the ACTION box can't be connected this way.

!!! note "Wires follow the running order"
    A wire means "this runs next". Connecting a step to a port moves that one step there: the steps that came after
    it stay where they were and close the gap.

### Disconnect two boxes

1. Right-click a wire between two steps (or from the ACTION box or a branch port to a step). The wire turns blue while
   the menu is open.
2. Choose **Disconnect**.

<!-- SHOT: the wire right-click menu ("Disconnect", wire blue) and the faded Disconnected steps group afterwards; no such screenshot exists yet -->

A step that is not in the running order would never run. But Cuebot does not throw anything away. Instead:

- The step after the wire, **and every step after it** in the same line, move into a new group called
  **Disconnected steps**. That group is **switched off**, so none of them run. The group takes the place of the first
  disconnected step on the screen; it and the wire into it are faded.
- Everything before the wire keeps running as before. Both boxes stay on the canvas.

**Example:** your action runs **A**, then **B**, then **C**. Disconnect the wire between A and B. Now A still runs.
B and C sit in the switched-off **Disconnected steps** group, and do nothing until you connect them again.

To connect them again: drag a step out of the group onto a **+** port (or drag from a port onto it), or switch the
group on (select it, then ++ctrl+o++). ++ctrl+z++ undoes the disconnect at once.

Wires from triggers into the ACTION box, and the dashed wires that end **Run at the same time** lanes, can't be
disconnected.

### Select and edit a box

1. Click a box. It gets a thick blue border, and its settings open below the flowchart, for a step and for a trigger.
2. Change them. They save as you type.
3. Click the **×** to close them and give the flowchart the room.

![The second chat step selected on the flowchart: it has a thick blue border, and its settings are open](../../assets/shots/actions/automation-actions-flowchart-selected.png)

**With the keyboard:** the arrow keys go from box to box, and ++enter++ goes to the settings of the selected one.

### Auto-arrange

**Auto-arrange** (top right) forgets every position you dragged and lays the whole flowchart out neatly again: triggers
in a row at the top, steps going down, branches to the right. ++ctrl+z++ brings your own layout back.

## Moving around

| To … | Do this |
| --- | --- |
| Look at another part (pan) | Drag the empty background. This also unselects the selected box. |
| Zoom in or out | Turn the mouse wheel. It zooms around the mouse pointer, from about a third of the normal size up to about two and a half times. |
| See the whole action again | Click the background, then press ++home++. It zooms out until the whole action fits (down to about a third of the normal size), and never zooms in above 100%. |

## Right-click menu

What the menu offers depends on what you right-click:

- **The empty background**: **Add step here…** (see [above](#add-a-step-anywhere-on-the-canvas)), **Paste**, **Copy
  whole action**, **Undo** and **Redo**.
- **A wire**: **Disconnect** (see [above](#disconnect-two-boxes)), **Undo** and **Redo**.
- **A box**: it gets selected first, then:

| Menu item | What it does |
| --- | --- |
| **Copy** (++ctrl+c++) | Copies the step (with everything inside it) or trigger. On the background or the ACTION box: the whole action. |
| **Paste** (++ctrl+v++) | Pastes after the selected step, or (triggers) after the selected trigger. |
| **Duplicate** (++ctrl+d++) | Puts a copy right after the selected step or trigger. |
| **Delete** (++delete++) | Deletes the selected step or trigger. |
| **Copy whole action** | Copies the entire action. |
| **Undo** / **Redo** | Undo and redo. |

## Keys

Click inside the flowchart first, so it has the focus. The keys are the same as in the list editor (see
[Keyboard shortcuts](action-editor.md#keyboard-shortcuts)), with two extras:

- ++delete++ or ++backspace++ deletes the selected step **or trigger**, without asking. ++ctrl+z++ brings it back.
- ++home++ shows the whole action (see [Moving around](#moving-around)).

## How the layout is saved

The position of every box you dragged is saved inside the action, together with its steps, so the picture looks the
same tomorrow, and a whole action you copy and paste (or duplicate) keeps its layout. Boxes you never
dragged have no saved position: Cuebot places them automatically, under or beside the box they belong to.

A few things forget a position on purpose:

- **Auto-arrange** forgets all of them.
- A step you rewire (drop it on a port, or drag a port onto it) is placed automatically at its new spot.
- Steps you disconnect are placed automatically inside their **Disconnected steps** group.
- Pasted and duplicated steps and triggers are placed automatically at their new spot.
- [Export to code](../developers/export-to-code.md) makes a new action without positions.

## List or flowchart?

Use whichever you like: it is the same action, and you can switch at any moment.

| Use the list (**Steps**) to … | Use the flowchart to … |
| --- | --- |
| add steps quickly, one after another | see the whole action at once |
| change a step's settings (only here) | follow decisions, branches and lanes |
| switch steps on and off with the switches | move a step into or out of a branch by dragging, or connect and disconnect steps with the mouse |
| move a step up or down with **↑** / **↓** | tidy a big action by dragging boxes |

## Something wrong?

| Problem | Fix |
| --- | --- |
| Part of a big action is off-screen | Click the background and press ++home++, or turn the mouse wheel to zoom out. Drag the background to look around. |
| A port stays grey when I drop a step on it | That drop is not allowed: a step can't go into its own branches, and triggers and the ACTION box can't be rewired. |
| Some steps are faded and never run | They are switched off, maybe in a **Disconnected steps** group. Drag them back onto a **+** port, or select the group and press ++ctrl+o++. |
| I can't find a step's settings | Click its box: they open below the flowchart. |
| My layout is gone | **Auto-arrange** resets it. Press ++ctrl+z++ to get your own layout back. |

New to actions? Start with [Your first action](your-first-action.md). Every button of the list editor is on
[The action editor](action-editor.md).
