# Chat commands

A **chat command** is a word your viewers type in chat, usually starting with `!`, like `!hello`, `!discord` or
`!so bob`. Cuebot sees it and runs an action, or answers with a text reply.

!!! tip "Where to find it"
    **Chat** (left rail) › **Chat Commands**. Or press ++ctrl+k++ and type "commands".

A command has up to two halves:

1. **The command** (on **Chat > Chat Commands**): which word, who may use it, how often, and optionally a text reply.
2. **The action** (on **Automation > Actions**): what happens beyond a reply. It is linked to the command with a
   **Command triggered** trigger. A command that only answers with text needs no action.

!!! tip "Commands Cuebot already answers"
    `!points`, `!top`, `!give`, `!linkkick` and the other points commands, and the games `!gamble`, `!slots` and
    `!duel`, work right away without a command or an action. See [Games and commands](games-and-commands.md). If you
    make a command here with the same word, yours runs instead.

## Start from a template

![The templates on the Chat Commands page](../../assets/screens/commands-templates.png)

While no command is selected, **Chat > Chat Commands** offers ready-made ones (the button with four squares brings them
back):

| Command | What it does | Needs |
| --- | --- | --- |
| `!uptime` | How long you have been live | Twitch |
| `!so name` | A shout-out with a link and the last game; **Moderator** and up, Twitch chat only | Twitch |
| `!followage` | How long the viewer has followed | Twitch |
| `!sr song` | Puts a song in your queue; each viewer waits 30 seconds between requests | [Spotify](../sound/spotify.md) |
| `!points` | The viewer's points, in your own words | nothing |
| `!quote` | A random quote, or the one with that number | nothing |

With no commands at all, the page shows **Make a chat command**:

- At the top you type the word and the answer, like `!discord` and your invite link. **Make it and turn it on** makes
  the command, and it works right away.
- Below that are the templates, with **Use this** on each one. `!hello` is a template too.
- **Blank command** makes an empty one, and **Import from Streamer.bot…** opens the **Import / Export** page.

A template works like this:

1. Click **Use this**. Cuebot makes the command and its action together, both **off**.
2. Read what it would write, with a made-up viewer and made-up values. Nothing is sent. **Open the action** changes it.
3. Click **Turn on**. If something else answers the same word, a line says so first.

When something is missing, the card says what, and its button opens the place to set it up. You never get the same
template twice: **Show** opens the one you have.

!!! note "Cuebot's own commands"
    `!points` from the template replaces [Cuebot's own](games-and-commands.md) while it is on. For `!sr`, close
    [media requests](../sound/media-requests.md) first if they use that word, or viewers get two answers.

If you have not made one yet, [Your first five minutes](../start/first-five-minutes.md#4-your-first-chat-command-hello)
walks you through `!hello` step by step.

## Making a command

![Chat > Chat Commands](../../assets/screens/page-chat-commands.png)

1. Go to **Chat** › **Chat Commands** and click **+**.
2. **Name**: a name just for you, like `discord`. Viewers never see it.
3. **Commands**: what viewers type, like `!discord`. Put each one on its own line. Extra lines are other names for the
   same command (aliases), like `!dc`. They share one cooldown and one counter. If another command already uses a
   word, a line under the box says so.
4. Leave the switch **On**.

**Listed by 'Get commands'** decides whether the command shows up when an action builds a list of your commands for
chat (with the **Get commands** sub-action). It does not change whether the command works.

For a command that only answers with text, fill in **Reply** (see [Text replies](#text-replies)) and you are done.
Otherwise link an action:

1. Go to **Automation** › **Actions** and make (or pick) an action.
2. Click **+ Add trigger**, choose **Commands › Command triggered** and click **Add**.
3. In the trigger's **Command** box, pick your command's name.

!!! warning "An empty Command box means every command"
    If you leave the trigger's **Command** box empty, the action runs for *all* your commands.

## Using what viewers type

Everything typed after the command is handed to your action as variables. For `!so bob is awesome`:

| Variable | Value |
| --- | --- |
| `%input%` | `bob is awesome` |
| `%input0%` | `bob` (the first word) |
| `%input1%` | `is` (the second word) |
| `%inputCount%` | `3` (how many words) |
| `%rawInput%` | `bob is awesome` (the same as `%input%`) |
| `%user%` | the person who typed it |
| `%command%` | `!so` (the word they typed, also an alias) |
| `%commandName%` | the command's **Name**, like `discord` |
| `%commandId%`, `%commandGroup%`, `%commandDescription%` | the command's id, **Group** and **Description** |
| `%commandSource%` | the platform, in small letters, like `twitch` |
| `%commandType%` | the kind of chat message, like `message` or `whisper` |
| `%msgId%` | the chat message's id, for example to delete or reply to it |
| `%counter%`, `%userCounter%` | how often it was used, in total and by this viewer (see [Counters](#counters)) |

**Example: a shout-out.** Command `!so`, and an action that sends:

```text
Go check out %input0% at https://twitch.tv/%input0% - they are awesome!
```

More about variables: [Variables, the %words%](../actions/variables.md).

## Settings, one by one

### Matching

- **Mode**: **Basic** for plain words like `!hello` (pick this). **Regex** is a search pattern for advanced users (see
  [Regex commands](#regex-commands)).
- **Location**: where the command must be in the message.
    - **Start**: the message begins with it. `!so bob` works.
    - **Exact**: the whole message is the command, nothing else.
    - **Anywhere**: the command appears somewhere as its own word.
    - A Twitch reply starts with the name of the person it answers (`@Bob !so`). Cuebot skips that name, so the command
      still works. `%message%` keeps the whole text.
- **Case sensitive**: ticked means `!Hello` and `!hello` are different. Most people leave it unticked.
- **Ignore the bot account** (ticked at first): your bot's own messages cannot start this command.
- **Ignore messages sent from Cuebot** (ticked at first): stops a command from starting itself when Cuebot writes it in
  chat.
- **Sources**: limit the command to some chats, one per line, like `Twitch`, `YouTube` or `Twitch:Whisper`. `YouTube`
  alone means every kind of YouTube chat message. `*` is a wildcard: `*:Whisper` is whispers on every platform,
  `Twitch:*` everything from Twitch. Empty means every chat on every platform.
- **Only while live**: the command only works while you are live, on any connected platform or on the ones you tick.
  Offline it stays silent and does not use up its cooldown.

### Text replies

Type a message into **Reply** and Cuebot sends it to chat whenever the command runs, after the usual permission and
cooldown checks. Variables work: `Welcome %user%, the Discord is https://discord.gg/example`.

- **Which line**: with several lines, **First** always sends the first, **Random** picks one, **Rotate** takes turns.
- **Send as**: **Default** uses the same account as the chat send box. **Bot** or **Broadcaster** picks one.
- **Send to**: **SamePlatform** answers where the command was typed. **AllPlatforms** posts in every connected chat.
- **Preset arguments**: `name=value` lines become variables for the reply and for linked actions, so `sound=airhorn`
  gives `%sound%`. One action can then serve several commands. A preset never replaces a variable from chat.
- **Description** (at the top of the editor) is a note for you and your mods, also available as `%commandDescription%`.

A reply and an action can be used together. To stop loops and abuse, a command with a reply always ignores the bot and
Cuebot's own messages. A reply is not sent if viewer text would turn it into a chat command like `/ban`, or if it would
start another reply command.

### Cooldowns

A cooldown is a wait time, so one viewer cannot spam a command.

- **Global**: after anyone uses it, *nobody* can use it again for this many seconds.
- **Per user**: after Bob uses it, *Bob* has to wait this many seconds. Others can still use it.

`0` means no wait. The broadcaster skips these two waits. [Extra rules](#extra-rules) can give everyone a wait.

Want to answer "slow down!" when someone is too quick? Make an action with the **Command cooldown** trigger and a chat
message like `Slow down %user%, wait %cooldownLeft% s`. It gives:

| Variable | What it holds |
| --- | --- |
| `%cooldownType%` | `Global` or `User`: which wait stopped them |
| `%remaining%`, `%remainingMs%` | Seconds (and milliseconds) left of that wait |
| `%globalCooldownLeft%`, `%userCooldownLeft%` | Seconds left of each wait |
| `%cooldownLeft%` | The longer of the two |

### Permissions

- **Minimum role**: the lowest chat role allowed. The order is **Everyone**, **Subscriber**, **Vip**, **Moderator**,
  **Broadcaster**, and every role above the one you pick is let in too. So a VIP can use a Subscriber command.
- **Allowed users** / **Allowed groups**: people who may use it even if their role is too low. Type one person per
  line: a name (`bob` or `@bob`), a user id, or `Platform:name` (like `Kick:bob`) for one platform only. Groups are a
  list of tick boxes.
- **Denied users** / **Denied groups**: people who may never use it. A deny always wins.
- The broadcaster skips these permissions. Extra rules still apply.

Groups come from **Chat** › **Users & Groups** (see [Users and groups](users-and-groups.md)). Example: make a group `Regulars`, then allow it on your `!clip` command.

!!! tip "Only some people"
    To let **only** the people on your lists use a command, set **Minimum role** to **Broadcaster** and add them under
    **Allowed users** or **Allowed groups**.

**Built-in groups** appear in both group lists and fill themselves:

| Group | Who is in it |
| --- | --- |
| `@Moderators`, `@VIPs`, `@Subscribers` | Viewers with that role in the chat they typed in (YouTube members count as subscribers) |
| `@Subscribers T2+`, `@Subscribers T3` | Twitch subscribers at that tier or higher |
| `@Followers` | Viewers who follow you on Twitch |
| `@Regulars` | Viewers who watched long enough. You set the hours on [Users & Groups](users-and-groups.md#watch-time-and-regulars) |
| `@Banned` | Accounts Cuebot knows are banned |
| `@KnownBots` | Common chat bots and the ones you listed under **Banned accounts and bots** |

Example: for a followers-only command, set **Minimum role** to **Broadcaster** and tick `@Followers` under **Allowed
groups**. If you already have your own group with one of these names, yours keeps working as before.

Follower and tier checks ask Twitch the first time and remember the answer (followers 30 minutes, subs 10), so that
viewer's command can take a moment longer. Kick, YouTube and Rumble have no follower or tier check, so nobody counts as
a member of those groups there. If Twitch cannot be asked, the command is denied, also when the group is under
**Denied groups** and the viewer's role would let them in (reason `statusUnknown`).

To answer people who are turned away, make an action with the **Command denied** trigger. `%deniedReason%` says why:
`role`, `denyList`, `notFollower`, `tier` or `statusUnknown`. `%requiredRole%` is the **Minimum role**. It runs at most
once every 5 seconds per viewer and command.

### Extra rules

Open **Extra rules** on a command when you want to set a price, check what people type or share a wait
between commands. Pick a check and click **Add rule**. Use **Up** and **Down** to put the checks in order.
Click **Apply extra rules** before you leave the command. The section opens on its own next time.

For example, let three viewers start a dance together. Give `!dance` a reply or an action. Add **Cost in points**
with a fixed amount of 5, then a **Viewer target** of 3 and a time of 30 seconds. The first two viewers pay
nothing while they wait, and are told how many are still missing. When the third joins, Cuebot checks everyone
again. If all three qualify, each pays 5, the waits start and the command runs once for the last viewer. Someone
who can't pay any more loses their place, and the others keep waiting. Tick **Run once for each viewer in turn**
to run it three times instead. Repeating the command updates that viewer's entry. Linked accounts count once.
Zero seconds lets people join until the target is met. Closing Cuebot clears the waiting list and cooldowns.

If a **Run action** step checks these rules with **Run once for each viewer in turn** ticked, it runs once
for the last viewer and only that viewer pays. In chat, each viewer gets a turn and pays.

- **Allowed groups** accepts any one of the groups you list. For subscribers only, leave **Minimum role** at
  **Everyone** and put `@Subscribers` here. Being a VIP alone won't count. Use `@Broadcasters` to include yourself.
  For a group you made, Cuebot checks the viewer's platform and ID.
  An imported command limited to tier 1 alone or tier 2 alone stays blocked because the subscriber groups
  also include higher tiers.
- **Word after the command** checks one word at a time, in order. Choose text, a whole number, a decimal like
  `1.5` or a viewer (an `@name` or someone active in that chat). Name a word `size` to use `%size%` in the reply.
  An optional word may be missing. If someone types it, it must still pass the check.
- **Cost in points** takes a fixed price or the amount a viewer picks, with a minimum and an optional maximum.
  For `!play 25` use word 1. Word 0 tries the first two words and uses the minimum if there are no words.
  Leave the points name empty for your main points. Add another cost to charge two kinds of points together.
  **Minimum balance** only checks how much the viewer has.
- **Cooldown** can cover the whole command or each viewer separately. To share a wait, give commands the same
  group name and choose **Shared group** or **Each viewer in a shared group**. The command that runs sets the wait.
  If an imported group has the same name as one of yours, Cuebot adds a number so the waits stay separate.
- **Named rank** asks for a [rank](points.md#ranks), like `Gold`: at least, exactly or at most that one. Someone who
  has no rank yet is below every rank. If the rank or the points name does not exist, the command stays blocked. The
  reply and the action can use `%rankName%`, `%rankAmount%`, `%nextRankName%`, `%nextRankAmount%` and
  `%pointsToNextRank%`. **Example:** "You need Gold. Only %pointsToNextRank% more for %nextRankName%!"
- An **Unsupported rule** blocks a command, for example if it needs an item in a viewer's inventory.

The first failed check stops the command. Nobody pays and no wait starts. Leave the reply empty for a short
explanation, or write your own for each check. Variables like `%user%` work, and `%remaining%` gives the seconds
left of a wait. Choose **Stay quiet** if your own **Command denied** or **Command cooldown** action answers.
The default is one reply per rule every 10 seconds. You can share that limit across a command, a kind of rule or all commands.
If the command never starts, Cuebot gives the points back and clears its waits, also when you close Cuebot while it
is still in a queue. Tick **Also refund** to do that when a run starts and then fails. When it runs for each viewer,
only the viewer whose run failed gets points back. A refund cannot undo things an action has already done.

#### Pick one winner

Tick **Pick one winning command per message** on the commands that should compete. Other commands still
run as usual. A personal command needs a platform and viewer ID and takes priority for that viewer.
Within each set, **Start** and **Exact** come before **Anywhere**. The longest matching phrase wins,
with **Exact** winning a tie. For `!play` to beat `!play music`, tick **Prefer the shortest phrase** on both.
For identical words the last command wins. A failed check stops there.

**Add !** lets you enter `play` and listen for `!play`. Leave it off to use exactly the words you enter.
**Anywhere** looks for a phrase between spaces or at the edges, ignoring capital letters. It uses the first
match, leaves punctuation alone and takes only the words after the phrase. It never adds a `!`.

### Counters

Cuebot counts how often a command was used, in total (**Used** … time(s)) and per viewer. Your action gets these as
`%counter%` and `%userCounter%`. Example: `This is hug number %counter%!`

- **Reset counter** / **Reset user counters** set them back to 0.
- **Keep the counter after a restart** keeps the number when Cuebot closes. **Keep per-user counters after a
  restart** does the same for each viewer's own count.

## Regex commands

Set **Mode** to **Regex** to match a pattern instead of a word. **Example:** `!roll (?<sides>\d+)` matches `!roll 20`
and gives `%sides%` = `20`.

- **Location** **Start** puts the pattern at the start of the message, **Exact** makes it match the whole message,
  **Anywhere** finds it anywhere.
- A pattern that is not valid gets a red line under the box and matches nothing.
- A pattern gets at most 1 second per message, so a slow one cannot freeze Cuebot.

Your action gets:

| Variable | What it holds |
| --- | --- |
| `%match%` (or `%match[0]%`) | The text the whole pattern matched |
| `%match[1]%`, `%match[2]%`… | Each part in brackets, in order |
| `%match.count%` | How many of those there are, plus 1 |
| `%group1%`, `%group2%`… | The numbered parts again |
| `%name%` | A named part `(?<name>…)`, by its name |

## Keeping the list tidy

- Type into **Search commands** to find one.
- The buttons above the list: **+** makes a command, the four squares show the templates, the copy button duplicates
  the selected command, and the bin deletes it. **Copy id** in the editor copies a command's id.
- Give commands a **Group** name to sort them into folders. The switch on a group turns all its commands on or off.
- ++delete++ deletes the selected command, ++ctrl+o++ turns it on or off.

## The Twitch-only "Chat command" trigger

There is a second way: the **Twitch › Chat command** trigger. You type the command word right into the trigger, with
its own cooldowns and permission, and skip the Chat Commands page. It only works for Twitch chat. Rumble has a command
trigger of its own too.

Cuebot's own [points commands](games-and-commands.md) also stay quiet for a word that a Twitch **Chat command** trigger
uses, but only in Twitch chat. The example **!hello**
action in the **Examples** group uses it (it is off in a new Cuebot).

For most people, the Chat Commands page is the better choice: it works on every platform and keeps all your commands in one
list.

## Sub-actions for commands

Actions can also change commands while you stream, for example to switch a command off during a game. See the
**Commands** group in the [sub-action reference](../../reference/sub-actions/index.md): **Set command state**, **Get
commands**, **Reset command counters** and more.
