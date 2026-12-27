# Variables, the %words%

A **variable** is a word with a value behind it. You type the word into a message, and when the action runs, Cuebot
swaps the word for its value.

```text
You type:      Thanks for the follow, %user%!
Chat shows:    Thanks for the follow, CozyCass!
```

!!! tip "Where to find it"
    You type variables into the settings of any sub-action (**Automation** › **Actions** › click a step). Saved values
    are on **Automation** (left rail) › **Variables**. Or press ++ctrl+alt+v++ to jump there from anywhere.

There are three kinds, and you can tell them apart by the signs around the name:

| Looks like | Kind | Lasts | Example |
| --- | --- | --- | --- |
| `%user%` | **Variable of this run** (also called an *argument*) | Only while this action runs | the name of the person who followed |
| `~deaths~` | **Global variable** | Between runs, and after a restart if you want | a death counter for your game |
| `$math(2 * 5)$` | **Function**: a little calculator | Worked out on the spot | `10` |

Variables work in almost every text box of a sub-action (not in code boxes).

A name may only use letters, numbers, `_`, `.` and square brackets. So `%my_var%` works, but `%my-var%` and
`%my var%` are not variables: Cuebot writes them as they are.

## %Variables of this run%

When a trigger fires, it hands the action some values. A follow gives you `%user%`. A cheer gives you `%user%` and
`%bits%`. A chat command gives you what was typed after it.

**Where do I find the list?** Click a trigger in your action and open **Variables this gives your action**. Every
sub-action that adds new values has a **Variables this adds for the next steps** list too. The
[trigger reference](../../reference/triggers/index.md) lists them all.

![The Raid trigger with Variables this gives your action opened: %user% and %userName% with what they hold](../../assets/shots/actions/automation-actions-trigger-variables.png)

Some common ones:

| Variable | What it holds | Example |
| --- | --- | --- |
| `%user%` | The viewer's display name | `CozyCass` |
| `%message%` | What they wrote in chat | `hi everyone` |
| `%input%` | Everything typed after a command | for `!so kitsune hi`: `kitsune hi` |
| `%input0%`, `%input1%`… | One word after the command (counting starts at 0) | for `!so kitsune`: `%input0%` is `kitsune` |
| `%bits%` | How many bits someone cheered | `500` |
| `%platform%` | Where it came from | `Twitch` |

Every run also gets these, whatever started it:

| Variable | What it holds |
| --- | --- |
| `%actionName%` | The name of the action that is running |
| `%actionId%` | The action's id (rarely needed) |
| `%runId%` | This run's own id, different every time |
| `%queueName%` | The [queue](queues.md) the run waited in, like `Default` |
| `%actionQueuedAt%` | When the run was started |
| `%isTest%` | `true` during a [test](action-editor.md#testing-run-and-test-trigger), otherwise `false` |

Capital letters do not matter: `%User%` and `%user%` are the same.

### Built-in variables

These work in every action, whatever the trigger. The examples are for 31 October 2026 at 20:15, with the default
**Culture**:

| Variable | Gives you | Example |
| --- | --- | --- |
| `%date%` | Today's date, year first | `2026/10/31` |
| `%time%` | The time, **12-hour clock without am/pm** | `08:15` (use `%time:HH:mm%` for `20:15`) |
| `%longtime%` | The time with seconds, 24-hour clock | `20:15:00` |
| `%datetime%` | Date and time together, **month first** | `10/31/2026 20:15` |
| `%filedatetime%` | Date and time that are safe in a file name | `20261031_201500` |
| `%unixtime%` | The time as one big number (seconds since 1970), handy for maths | |
| `%unixtimems%` | The same in milliseconds | |
| `%random%` | A random whole number from 1 to 100 | `42` |
| `%random:1-6%` | A random whole number from 1 to 6 (a dice roll). Also works with minus numbers, `%random:-5-5%`, and as `%random:1..6%` | `4` |
| `%randomdecimal%` | A random number from 0 to just under 1 | `0.37` |
| `%guid%` | A new random id | |
| `%lf%` | A new line | |
| `%cr%`, `%crlf%`, `%tab%` | Other invisible characters: a carriage return, a Windows new line, a tab | |

**Make your own** with the **Set variable** sub-action: give it a **Variable name** and a **Value**, then use it as
`%name%` in later steps of the same run. Tick **Auto type** to store `5` as a number and `true` as a yes/no value.

!!! tip "A word that is not a variable stays as it is"
    If Cuebot does not know a name, it leaves the text alone. So `100%` and `%nothing%` are written just like that.

### Making numbers and dates look nice

Add a colon and a format after the name:

| You type | You get |
| --- | --- |
| `%amount:c2%` | `$5.50` (money with two decimals) |
| `%count:N0%` | `1,234` (with a thousands separator) |
| `%date:yyyy-MM-dd%` | `2026-10-31` |
| `%time:HH:mm%` | `20:15` (24-hour clock) |

Formats work on global variables too: `~deaths:N0~`. To use another culture for one variable only, add it after a
`|`: `%amount:c2|de-DE%` gives `5,50 €`.

The money sign and the separators come from **Culture** (your language and country). The default is a neutral one
with `$` as the money sign.

To change it:

1. Click **Settings** at the bottom of the left rail.
2. In the page list, click **Audio & text** (a sub-page of **Settings**).
3. Open the **Text formatting** card and pick a **Culture**. The line under it shows how money and dates will look.

![The Text formatting card: the Culture list and a preview line showing %amount:c2%, %n:N2%, %date% and %time%](../../assets/shots/actions/card-settings-text-formatting.png)

## ~Global variables~

A **global variable** remembers a value between runs. Use it for counters and anything you want to keep.

**Example: a death counter.**

1. Make an action `Death` with a command trigger for `!death`.
2. Add **Set global variable**: **Variable name** `deaths`, **Mode** `Increment` (add one), leave **Value** empty.
3. Add **Send chat message (any platform)** with: `That is death number ~deaths~!`

Every `!death` adds one and chat shows the new number.

Decimals work too: add `0.5` or `0.1` and the sum is exact. Type them with a point, not a comma.

Settings of **Set global variable**:

| Setting | What it does | Default |
| --- | --- | --- |
| **Variable name** | The name, used as `~name~`. Capital letters do not matter: `~Deaths~` is `~deaths~`. | empty |
| **Mode** | **Value** sets it, **Increment** adds, **Decrement** takes away. Increment and Decrement fail when the old value is not a number. | **Value** |
| **Value** | The new value, or for Increment / Decrement the amount (empty means 1). | empty |
| **Keep after restart** | Ticked: the value is saved. Unticked: it is *temporary* and is gone when Cuebot closes. | Ticked |
| **Auto type** | Store `5` as a number and `true` as a yes/no value, instead of as text. | Off |
| **Also save in variable** | Also puts the new value in a run variable with this name, for the next steps. | empty |

To use a global's value inside a calculation or an **If**, you can also copy it into a run variable with **Get global
variable**. It goes into **Save in variable** (the variable's own name when empty), then you use it as `%deaths%`.
**Default value** is used when the global does not exist yet, and **Auto type** (on) keeps numbers as numbers.

Other steps for globals, all in the **Variables** group: **Delete global variable**, **Clear temporary global
variables**, and **Random number** (a random whole number between **Minimum** and **Maximum (inclusive)**, saved in
`%random%` unless you pick another name).

### Seeing and changing them

**Automation** › **Variables** shows every global variable, on the tabs **Saved** and **Temporary**.

![The Variables page, Saved tab: the Name and Value boxes with Persisted, Auto type, Set and New, and a list with deaths, hugCount and lastRaider](../../assets/shots/actions/automation-variables.png)

To add or change one:

1. Type a **Name** and a **Value** in the boxes at the top. Click a row in the list to fill them in from it.
2. Tick **Persisted** to keep it after a restart, and **Auto type** to store numbers as numbers.
3. Click **Set**. If the name exists, its value is replaced.
4. **New** empties the boxes for the next one. It deletes nothing.

Each row has **Delete**. **Delete all…** (above the list) deletes every variable on that tab, after asking you first.
The list shows the **TYPE** (like `text` or `integer`) and the **LAST WRITE** time of each one.

### A counter that starts over, or shows in a file

On the **Saved** tab there are two extras for a variable. Both are off unless you set them, and both are saved when you
click **Set**.

- **Start at 0 each time Cuebot starts:** for counts of one stream, like deaths today. Switching profiles or
  reconnecting to chat keeps the saved count.
- **Also keep the value in a text file:** type the full path or use **Choose file…**. Cuebot writes the value into the
  file and keeps it up to date, at most a few times a second. A text source in OBS can read it. The folder must exist,
  and what was in the file is replaced. Choose a file outside Cuebot’s data folder. Each counter needs its own
  file, and the path must go directly to the file.
- **After moving to a new computer:** check where the file should go, then click **Set** to allow Cuebot to write it.
  Cuebot waits for that step before writing to a saved path on the new computer.

Deleting the variable on this page removes its extras too.

**Counters you move from another bot** keep decimal values and can start over at zero. Cuebot skips numbers above
1,000,000,000,000,000 or below −1,000,000,000,000,000. If a name is taken, look for a number after it, like **wins2**.

For each text file, check the suggested path in **Cuebot counters** in your documents folder. Create the folder if it
doesn't exist, or choose a new file in an existing folder. Use a different file for each profile. Click **Set** to allow
Cuebot to write that file, then point OBS at it. Undoing the import leaves the text file on your computer.

## Viewer variables

A **user variable** belongs to one viewer. "CozyCass has 3 hugs, Kitsune has 7." They are not written with signs in
text. Instead you use the sub-actions **Get user variable**, **Set user variable** and **Delete user variable**.

- **Platform**, **User id** and **User name** say which viewer. Leave **User id** empty and Cuebot uses the viewer
  who started the action, or looks the viewer up by **User name**.
- **Get user variable** puts the value into a run variable, so you can write `%hugs%` in the next message. Like
  **Get global variable** it has **Save in variable**, **Default value** and **Auto type** (on).
- **Set user variable** has the same **Mode**, **Keep after restart**, **Auto type** (on here) and **Also save in
  variable** as **Set global variable**.
- **Delete user variable** with **For all users** ticked removes it from every viewer.
- **Clear temporary user variables** forgets all the user variables that were not kept after a restart.

The **Users** tab on **Automation** › **Variables** shows them. It has a **Platform**, **User id** and **User name
(optional)** box to add one by hand, a platform filter, **Delete for all users** (removes the selected variable from
every viewer on the chosen platform) and **Delete all…**.

![The Users tab: one row per viewer and variable, with the platform, the viewer, the name, the value, the type and the last write](../../assets/shots/actions/automation-variables-users.png)

!!! note
    For a channel currency, use [Points](../chat/points.md) instead. It has earning and leaderboards built in, and
    viewers can spend their points in your [store](../chat/store.md).

## $Functions()$

A function does a small job with text or numbers. Write a `$`, the function name, the input in brackets, and a closing
`$`.

| You type | You get |
| --- | --- |
| `$math(2 * %bits%)$` | twice the bits |
| `$math(round(%count% / 3, 1))$` | a division, rounded to 1 decimal |
| `$upper(%user%)$` | `COZYCASS` |
| `$lower(%message%)$` | the message in small letters |
| `$length(%message%)$` | how many letters the message has (an emoji counts as one) |
| `$trim(%input%)$` | the text without spaces at the start and end |
| `$replace(%message%,cat,dog)$` | the message with every "cat" changed to "dog" |
| `$substring(%user%,0,4)$` | the first 4 letters: `Cozy`. A start below 0 counts from the end. |
| `$pick(Heads,Tails)$` | one of them, at random |
| `$urlencode(%input%)$` | text made safe to put in a web link |
| `$parse(line%i%)$` | the value of the variable whose name is built while running, like `%line2%`. Write `$parse(%name%)$` or `$parse(~name~)$` to look only at run variables or only at globals. |

**Example: a coin flip.** Make a `!flip` command and send: `%user% flips a coin... $pick(Heads,Tails)$!`

`$math()$` knows much more than `+ - * /` and `round`: for example `min`, `max`, `abs`, `floor`, `ceil`, `sqrt`,
`mod` and `if(condition, yes, no)`. It understands the same maths as Streamer.bot's `$math()`, which is the mXparser
syntax: see the [mXparser list of functions](https://mathparser.org/mxparser-math-collection/).

Cuebot first fills in the `%variables%` and `~globals~`, then works out the functions, inside ones first. What viewers
type is never run as a function. If a viewer writes `$math(1+1)$` in chat, it stays plain text.

To write a function name as plain text, put a `\` in front: `\$math(` stays `$math(`. Inside a function, `\,`, `\(`
and `\)` write a comma or a bracket that is not part of the function.

## Old codes in imported actions

If the action editor says it understands old `$codes`, you can keep using them in that action.
For example, `$targetusername` gives the name of the person you picked and `$arg1text` gives the first word after a command.
Chat messages stay plain text, even when someone types a code.

Cuebot changes matching codes like `$username` to `%userName%` when it brings the action over.
In a text like `%off%`, Cuebot puts a backslash before the first sign, so the word is not read as a variable.
You can use `%variables%` and Cuebot's own functions, like `$upper(...)$`, in the same action.
Check the move report for codes that need a different trigger or that Cuebot cannot fill in yet.
If a lookup fails, the code stays in the text and the log says why once (**Home** › **Dashboard**, tab **Log**).

A copy of the whole action still understands old codes.
If you paste only its steps into another action, the codes stay as plain text there. Cuebot tells you when that happens.
The same goes for **Export to code**, and for an older Cuebot that opens the action.

## Something wrong?

| Problem | Fix |
| --- | --- |
| Chat shows `%user%` as a word | The action ran without that value (with **Run**, or from a trigger that has no `%user%`). Test it with **Test…**. |
| `%my-var%` is not replaced | Names can't have a dash or a space. Use `%my_var%`. |
| `%time%` says 08:15 in the evening | `%time%` is a 12-hour clock without am/pm. Use `%time:HH:mm%`. |
| `%datetime%` shows the month first | That is the default culture. Pick yours under **Settings** › **Audio & text** › **Text formatting**, or write your own format, like `%datetime:dd.MM.yyyy HH:mm%`. |
| A function is shown as text, like `$math(5/0)$` | It had a mistake. Cuebot leaves the function in the text, with the `%words%` already filled in, and writes a warning in the log (**Home** › **Dashboard**, tab **Log**). |
| **Increment** fails | The global holds text, not a number. Set it to a number first with **Mode** **Value**. |
| A saved value is gone after a restart | **Keep after restart** (or **Persisted** on the Variables page) was not ticked. |

Next: [Words you will see](../start/glossary.md).
