# Auto-moderation

Cuebot can keep unwanted messages out of your chat by itself: bad words, links, shouting, spam. Whoever keeps doing it
gets **strikes**, and each strike can bring more. **Example:** someone posts a link. Cuebot deletes it and asks them to
stop. The second time they cannot chat for a minute, the third time for ten minutes.

It is **off** until you turn it on, and it works on Twitch, YouTube and Kick. On Rumble it can do less: see
[What works where](#what-works-where).

!!! tip "Where to find it"
    **Chat** (left rail) › **Auto-moderation**. Or press ++ctrl+k++ and type "automod" or "blocked words".

![Chat > Auto-moderation](../../assets/screens/page-auto-moderation.png)

## Turn it on

1. Open the tab **Rules** and turn on the rules you want. For **Blocked words**, type your words too.
2. On the tab **Overview**, type something under **Try a message** and click **Try**. Cuebot says what your rules do with it.
3. Choose **Only watch**. Cuebot now writes in the tab **Log** what it would do, and touches nobody.
4. After a stream or two, read the log. Did it find messages that were fine? Then make a rule milder, or add the word to
   **Words that are always fine**.
5. Choose **On**.

You cannot choose **On** before it has watched once. That way a mistake in a rule never hits your viewers by surprise.

## Bringing rules over from another bot

Imported rules start in **Only watch**. If you already set up rules here, Cuebot keeps yours. Check blocked words,
links, capitals, symbols, emotes and who may chat. Words that used to trigger a ban go under **The worst words**.
Choose the consequence yourself. Read and approve each strike action before switching it on.

Limits and exempt viewers work as they did before. If VIPs and subscribers were exempt together, both stay ticked.
If Cuebot cannot tell who was exempt, the rule stays off and the report tells you to choose.

Strikes come over once per matched viewer. If the backup has the same viewer twice with the same
count, it counts once. With two different counts, neither is used. The import tells you how many strikes that leaves out. Cuebot keeps counts you already had or changed here. A name alone
never gives someone a strike. If you match a waiting viewer to an account yourself, that account also gets
their strikes and personal welcome. Check **Strikes** before turning moderation on. Imported rules keep strikes until
you remove them, unless the backup called for a reset at startup.

## Who is never touched

- You, your moderators, your bot account, known bots and Cuebot itself. This cannot be changed.
- Paid messages: Super Chats, cheers with Bits, Rumble rants. They always go through.
- For each rule you choose who else may do it: VIPs (ticked at first, except for **The worst words**), subscribers,
  regulars, or your own [groups](users-and-groups.md).
- If you untick VIPs, a rule can still keep their messages out of Cuebot. They get no strike or punishment.
  The same goes for messages with no account ID or no information about the writer’s role.

## The rules

Cuebot checks them from top to bottom. The first one that fits decides what happens.

| Rule | What it finds | At first |
| --- | --- | --- |
| **The worst words** | A second list of words, with a harder answer | 10 minutes timeout |
| **Blocked words** | Words and phrases from your list | empty list |
| **Links** | Web addresses, except sites you allow | no site allowed |
| **Who may chat** | People who do not meet what you set (see below) | nothing chosen |
| **Repeated messages** | The same message by the same person | 3 times in 60 seconds |
| **Long messages** | More characters than you set | 400 |
| **Capital letters** | MESSAGES LIKE THIS | more than 80 percent, from 15 letters |
| **Symbols** | Messages full of signs | more than 60 percent, from 15 characters |
| **Emotes** | Too many emotes in one message | more than 15 |

### Words

- Write one word or phrase on each line.
- A word is only found as a whole word. `ass` does not find "class", and "Scunthorpe" is safe.
- Put a `*` where more letters may follow. `spam*` also finds "spammer".
- **Also find tricks** finds the word with look-alike letters, with spaces in it, or with letters written many times.
- Letters with an accent are other letters: `ano` does not find "año".
- Your lists are hidden until you tick **Show words**, in case the page is on your stream.

### Let someone post a link

Make a [command](commands.md) `!permit` that only you and your moderators may use. Give its action the step **Allow a
viewer to post links**. Now `!permit CozyCass` lets CozyCass post a link for a short time.

### Who may chat

You can ask for an account of a certain age, for followers, for [watch time](users-and-groups.md#watch-time-and-regulars)
or for subscribers. If you set more than one, a viewer must meet all of them.

**When Cuebot does not know something about a viewer, that viewer passes.** So a new account can get one message
through while Cuebot looks up its age. **Only watch** makes no lookups, so it can miss these cases.

## What happens to a blocked message

Cuebot keeps a copy in the auto-moderation log. It runs no command, earns no points, joins no giveaway, is not read out and does not
show on your overlays. On top of that you choose for each rule:

- **Only keep it out of Cuebot**: the message stays in the chat on the platform.
- **Delete the message**.
- **Delete and time out**, for the seconds you set.
- **Delete and ban**. A ban stays until you lift it, so a timeout is the safer choice.

You can also write a **message to chat**. `%user%` is the viewer, `%reason%` says why, `%strikes%` is how many strikes
they have. The blocked word is never repeated. Cuebot writes at most one such message every 10 seconds on each platform.

!!! note "Viewers may see it for a moment"
    The platform shows a message right away. Cuebot deletes it a moment later.

## Strikes

A rule with **Gives a strike** ticked counts. Somebody with [linked accounts](games-and-commands.md#linking-accounts)
has one count for all of them.

On the tab **Strikes** you set what the first, the second, and the third and every later strike bring: a timeout, a
message, or one of your actions, for example one that plays a sound.

- Strikes are forgotten 30 days after the last one. You can change that, or set 0 to keep them.
- **Who has strikes** lists everybody. Take one strike away with **Remove one**, all of them with **Reset**, or
  start fresh with **Reset everybody…**.

## The log

The tab **Log** shows every blocked message with the reason. Tick **Show messages** to read them. **Undo** lifts the
timeout or ban where the platform can do that, and takes the strike away. A deleted message cannot come back.

The log keeps at most 500 lines. Lines are deleted after 14 days. You can choose 1 to 30.
Undo skips a timeout or ban that has already ended or been replaced. YouTube cannot end a timeout early, so there Undo only
takes the strike away.

## What works where

| | Twitch | YouTube | Kick | Rumble |
| --- | --- | --- | --- | --- |
| Keep the message out of Cuebot | Yes | Yes | Yes | Yes |
| Delete | Yes, under 6 hours old | Yes, while live | Yes | No |
| Time out | 1 second to 14 days | Up to 24 hours, while live | 1 minute to 7 days | No |
| Ban | Yes | Yes, while live | Yes | No |
| Undo a timeout or ban | Yes | Only a ban, while live | Yes | No |
| Account age, followers | Yes | No, everybody passes | No, everybody passes | No, everybody passes |
| Watch time | If Cuebot counts it | If Cuebot counts it | If Cuebot counts it | If Cuebot counts it |

- **Rumble** has no official way for apps to moderate. Automatic rules only work inside Cuebot, even when you
  enable [manual moderation](moderation.md#rumble).
- **Kick** rounds a timeout up to the next whole minute.
- Strikes count across linked accounts. An automatic timeout or ban applies only to the account that sent the message.
- **Shared chat on Twitch**: a message from another channel is only kept out of Cuebot. It gives no strike.
- **YouTube** gives all Cuebot users together a number of units for each day. Deleting costs 20 and a timeout or ban 200.
  Auto-moderation uses at most 400 a day per profile. The card **Limits** shows how many are used and lets you lower the limit.
  When they are used up, messages are only kept out of Cuebot until the next day.

## Triggers and steps

- Triggers: **Message blocked** and **Viewer got a strike**. They do not run while Cuebot only watches. See
  [Auto-moderation triggers](../../reference/triggers/auto-moderation.md).
- Steps: give, take away, get and reset strikes, let someone post links, and turn auto-moderation on or off. See
  [Auto-moderation steps](../../reference/sub-actions/auto-moderation.md).

Steps that change moderation need your approval when you import an action. Check who can run the action before
you approve it. Imported rule settings start in **Only watch**. You must choose any bans yourself.

## Something wrong?

- **It blocks nothing.** Check that it is **On**, that the rule is on, and that the writer is not a moderator or VIP.
  Your own messages always pass, so use **Try a message**.
- **The message is still in the chat.** Open the **Log**. The orange line says why, for example that you must sign in
  again and allow Cuebot to moderate.
- **It blocks a harmless word.** Add it to **Words that are always fine**.
- **A good viewer got a strike.** Click **Undo** in the log.
- **Many messages at once are not deleted.** Cuebot does at most 60 deletions, timeouts and bans in one minute. You can
  change that in the card **Limits**. A deletion and a timeout count as two. Cuebot keeps at most 64 jobs
  waiting or running. Switching modes stops waiting jobs.
