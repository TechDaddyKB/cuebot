# How actions work

Everything Cuebot does is built from a few pieces. Once you know them, you know Cuebot. This page explains the ideas.
The pages after it show you every button.

!!! tip "Where to find it"
    **Automation** (left rail) › **Actions**. Or press ++ctrl+k++ and type "actions".

## The three pieces

```text
  TRIGGER                      ACTION                      SUB-ACTIONS (the steps)
  "someone raided me"  ──▶     "Welcome raiders"   ──▶     1. Write "Welcome, raiders!" in chat
                                                           2. Switch to the "Party" scene
                                                           3. Play a sound
```

| Piece | What it is | Stream example |
| --- | --- | --- |
| **Action** | A job, with a name. | "Welcome raiders" |
| **Trigger** | *When* the job starts. | "Someone raided my channel" |
| **Step** (also called a sub-action) | One *do this* step of the job. An action has a list of them. | "Write *Welcome, raiders!* in chat" |

Think of a recipe card. The **action** is the card. The **sub-actions** are the steps written on it, done from top to
bottom. The **trigger** is the moment you pick the card up and start cooking.

- One action can have **many triggers**. "Say thanks" could start on a follow *and* on a sub.
- One kind of trigger can start **many actions**. A raid could start "Welcome raiders" *and* "Play raid sound".
- An action with **no trigger** only runs when something starts it on purpose: you with the **Run** button, a chat
  command, another action (the **Run action** sub-action), a hotkey's **Run action** box, a deck button, a pinned
  action on the Dashboard, and so on.
- When one event matches two triggers of the same action, the action still runs only once.

!!! warning "Triggers with a minimum and a maximum"
    Some triggers have a range, like a Cheer trigger with **Minimum bits** and **Maximum bits**. When one event matches
    several of them, only the trigger with the **smallest range** runs, even when the triggers sit in **different
    actions**. Tick **Always run** on a trigger to let it run anyway. See
    [Range triggers and Always run](action-editor.md#range-triggers-and-always-run).

## Steps run in order, and some steps choose

Sub-actions run from top to bottom. Each one waits for the one before it to finish. Some steps can make decisions:
an **If** step asks a question and then runs either its **True** list or its **False** list. A **Group** keeps steps
together like a folder. **Run at the same time** does several lists at once. These lists inside a step are called
**branches**. When a branch is done, the action carries on with the next step under it.

[Logic and branches](logic-and-branches.md) explains every step that decides, repeats, waits or picks at random.

## Variables: the %words%

A trigger hands your action some facts. A raid gives `%user%` (who raided) and `%viewers%` (how many came along).
Type these words, with the `%` signs, into any sub-action text and Cuebot swaps in the real value when the action
runs. So `Welcome %user% and your %viewers% friends!` becomes *Welcome CozyCass and your 25 friends!*

Every run also gets a few values of its own, like `%actionName%` (the action's name) and `%runId%`. Some sub-actions
add new variables for the steps after them. Words in `~` signs, like `~deaths~`, are saved values that last between
runs. [Variables, the %words%](variables.md) explains them all.

## Queues: taking turns

When ten people follow at once, the follow action is started ten times. A **queue** is a waiting line: the runs wait
their turn, so the alerts play one after another instead of all at the same time.

By default every action is in the **Default** queue. There, a new run of an action waits for that **same** action's
earlier run. **Different** actions still run at the same time. To make different actions take turns (all your alerts,
for example), put them in a queue of your own with **Blocking** ticked. [Queues](queues.md) explains the options.

## On and off

Every action, trigger and sub-action has its own on/off switch.

- An action that is **off** is not started by its triggers. It looks faded in the list. Starting it on purpose still
  works: **Run**, the **Run action** step, a hotkey's **Run action** box, a deck button and the API all run it, on or
  off. That is handy for helper actions that should never start by themselves.
- A trigger that is **off** no longer starts the action. Other triggers still do.
- A sub-action that is **off** is skipped, together with everything inside it.

## Two ways to look at the same action

The editor has two tabs. Both edit the **same** action. Change one and the other changes too.

| Tab | Looks like | Best for |
| --- | --- | --- |
| **Steps** | A list, like a to-do list. | Adding steps and changing their settings. |
| **Flowchart** | Boxes joined by lines, like a map. | Seeing decisions and branches at a glance, and dragging steps to another place. |

![The same raid action as a flowchart: the trigger at the top, then the action, then the steps. The If splits into True and False](../../assets/shots/actions/automation-actions-flowchart.png)

## Where to go next

1. [Your first action](your-first-action.md): build a raid welcome, click by click, and test it.
2. [The action editor](action-editor.md): every button, menu and shortcut of the list editor.
3. [The flowchart editor](flowchart.md): the same action as boxes and lines.
4. [Logic and branches](logic-and-branches.md): If, Switch, loops, groups, random picks and doing things at once.
5. [Variables](variables.md) and [Queues](queues.md).

There are hundreds of triggers and sub-actions. The [trigger reference](../../reference/triggers/index.md) and the
[sub-action reference](../../reference/sub-actions/index.md) list every one, with all their settings.

## Scripts (for the curious)

When no sub-action does what you want, a code step lets you write a little program in C# or Python. This is optional
and needs some coding. The steps are in the **Code** group of the sub-action list; see the
[Code sub-actions](../../reference/sub-actions/code.md). C# code written for Streamer.bot (the `CPH` methods) works in
Cuebot too. [Writing code (C# and Python)](../developers/writing-code.md) walks you through it, and
[Turn an action into code](../developers/export-to-code.md) shows how Cuebot can write the script for you.
