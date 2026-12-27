---
description: "Have your Twitch, YouTube, Kick and Rumble chat read out loud, with a !tts command, a voice for each viewer, and filters for bad words and links."
---

# Reading chat and events aloud

Cuebot can read your chat out loud, let viewers use a `!tts` command, and say something when someone follows, subs or
raids, like "Kitsune is raiding with 12 viewers!". It uses the voices you set up on **Audio > Text to Speech**. New to voices?
Start with [Text-to-speech](text-to-speech.md) to pick an engine and make a voice alias first.

!!! tip "Where to find it"
    **Audio** (left rail) › **Text to Speech** › sub-page **Chat & commands** (cards **Read chat aloud**, **The !tts command**,
    **Speaking commands**, **Moderation**), sub-page **Events** (cards **Speak events**, **Variables**) and sub-page
    **Users**. Or press ++ctrl+k++ and type "read chat aloud".

![Audio > Text to Speech > Chat & commands, with the Read chat aloud and The !tts command cards open](../../assets/shots/sound/audio-text-to-speech-chat-commands.png)

## Read chat out loud

1. Open **Audio > Text to Speech** and click **Chat & commands** under **Text to Speech** in the page list.
2. On the **Read chat aloud** card, flip the switch in the card's top right to **On**.
3. Pick a **Voice alias** (empty uses the default one).
4. Type something in chat. Cuebot reads it as "*name* says *message*".

The same switch is at the top of **Text to Speech** › **Overview**. The line under it says who is read, and **Change**
opens the card above.

### Every setting (Read chat aloud)

| Setting | What it does | Default |
| --- | --- | --- |
| On / Off switch | Reads chat out loud when on. | Off |
| **Mode** | **Every message**: all chat is read. **Only speaking commands**: only messages that start with one of the [speaking commands](#speaking-commands) are read. | Every message |
| **Voice alias** | Which voice reads chat. | Default voice |
| **Filter profile** | Which [filter profile](text-to-speech.md#filters) cleans the text (bad words, links, emotes). | Default profile |
| **Who is read aloud** | Everyone, or only Moderators, VIPs, Subscribers and/or Regulars. | Everyone |
| **Always read users marked Forced** | People marked **Forced** on the **Users** sub-page are always read, even if the choice above leaves them out. | ticked |
| **Message template** | What is said for each message. `%user%` is the name and `%message%` what they wrote. You can use `%platform%`, `%userId%`, `%nickname%` and every other variable the chat trigger gives. | `%user% says %message%` |
| **Template when the same user speaks again soon** | Said instead when the same person writes again within the seconds below, so their name is not repeated. | `%message%` |
| **Seconds the repeat template applies (0 is off)** | How long the second template is used. | 0 (off) |
| **Platforms (comma separated, empty for all)** | Only read chat from these platforms, like `Twitch, Rumble`. | empty (all) |
| **Speak nicknames instead of names** | Says a viewer's nickname instead of their chat name, handy for names like "xX_Gamer_1987_Xx". | ticked |
| **Random voice per user** | Each viewer gets a random voice, unless they already have one. Voices in the active voice ignore profile are skipped. | unticked |
| **Keep a user's random voice (sticky)** | With random voices: a viewer keeps the same random voice every time. | ticked |

## The !tts command

On the **The !tts command** card (switch **On** by default), viewers type `!tts` and a sub-command, like
`!tts voice Narrator` to pick their own voice or `!tts nick Kitsune` to set the name that is said for them. Moderators
can type `!tts pause`, `!tts skip` or `!tts off`.

| Setting | What it does | Default |
| --- | --- | --- |
| **Command word** | The word viewers type. You can rename it. | `!tts` |
| **Viewer cooldown (seconds)** | How long a viewer waits before using a speech command again. 0 is no wait. | 5 |
| **Aliases viewers may pick (empty: all)** | Which voice aliases viewers may choose, separated by commas. | empty (all) |
| **Reply when not allowed (empty for none)** | What Cuebot answers someone who may not use a sub-command. | `@%user%, you are not allowed to use that.` |
| **Silence chat replies** | Cuebot does not write answers to speech commands in chat. | unticked |
| **Viewers may set their own nickname** | Viewers can choose the name said for them (`!tts nick`). | ticked |
| **Allow moderator whispers** | Moderators may whisper `!tts` and speaking commands to your Twitch account; they run as if typed in chat, without replies. | unticked |

**Sub-commands** is a table with one row per sub-command. Its switch turns it on for the viewers you pick; unticked
sub-commands are left to you, the broadcaster. **Kind** says whether it is a **Viewer** or **Moderator** command,
**Allowed for** who may use it, **Cooldown** its own wait (empty uses the viewer cooldown; moderators skip
cooldowns), and **Reset** puts the row back to how it was.

- Viewer sub-commands: `voices`, `voice [alias|reset]`, `speed <-10..10|reset>`, `pitch <-10..10|reset>`,
  `nick <nickname|reset>`, `me on|off`, `commands`, `about`, `status`.
- Moderator sub-commands: `pause`, `resume`, `clear`, `skip [user]`, `on`, `off`, `mode all|command`,
  `ignore add|del <user>`, `ignored`, `reg add|del <user>`, `events on|off`, `random reset <user>`, `set …`,
  `assign …`, `profile [list|<name>|none]`, `voicegate [<profile>|none]`.

## Speaking commands

![The Speaking commands card: prefixes, who may use them, and + Command](../../assets/shots/sound/card-speech-speaking-commands.png)

Speaking commands are chat words that make Cuebot say whatever comes after them, like `!say hello there`.

| Setting | What it does | Default |
| --- | --- | --- |
| **Prefixes whose text is spoken** | The words, separated by commas. | `!say, !"` |
| **Who may use them** | Everyone, or only Moderators, VIPs, Subscribers and/or Regulars. | Everyone |
| **Custom commands with their own voice** | Click **+ Command**, type a word like `!pirate` and pick a voice alias. `!pirate ahoy` is then read with that voice. **Remove** deletes one. | none |

With **Mode** set to **Only speaking commands** on **Read chat aloud**, only these messages are read.

## Moderation

The **Moderation** card stops reading a message when it no longer should be heard. All three are ticked by default.

| Setting | What it does |
| --- | --- |
| **Stop a message when a moderator deletes it** | A deleted message is not read, or stops being read. |
| **Stop a user's messages when they are timed out** | Their waiting messages are thrown away. |
| **Stop a user's messages when they are banned** | Their waiting messages are thrown away. |

## One viewer: the Users sub-page

Viewers show up on the **Users** sub-page once their chat was read or a moderator used `!tts` on them. Pick one to give
them their own **Voice alias**, a **Nickname (spoken instead of the name)**, a **Rate override** or **Pitch override**,
or to mark them **Ignored** (never read), **Forced** (always read), **Regular** or **Opted out**.

## Read events out loud

![Audio > Text to Speech > Events: the Speak events card, the Event kinds list and the Variables card](../../assets/shots/sound/audio-text-to-speech-events.png)

1. Open the **Events** sub-page.
2. On the **Speak events** card, flip the switch to **On**. (The same switch is **Speak events (follows, subs,
   raids...)** on the **Overview** sub-page.)
3. Under **Event kinds**, click a kind, like **Follow**. Switch it to **Spoken** or **Silent**, pick a **Voice alias**,
   and change its text under **Messages**. Add more texts with **+ Message**: one enabled message is picked at random,
   by weight. **Reset to default** brings back Cuebot's text.

| Setting (Speak events card) | What it does | Default |
| --- | --- | --- |
| On / Off switch | Reads events out loud when on. | Off |
| **Voice alias** | The voice for events (each kind can pick its own). | Default voice |
| **Filter profile for viewer-written text** | Cleans the parts viewers wrote, like a sub message. | Default profile |
| **Minimum raid viewers** | Smaller raids are not read. | 0 |
| **Minimum cheer bits** | Smaller cheers are not read. | 0 |
| **Minimum tip amount** | Smaller tips are not read. | 0.00 |
| **Speak each follower only once per session** | Someone who unfollows and follows again is not read twice. **Reset session** forgets who was read. | ticked |

The event kinds and their default texts:

| Event kind | Default text | Default |
| --- | --- | --- |
| Follow | `%name% just followed!` | spoken |
| Subscription | `%name% subscribed! %message%` | spoken |
| Gift subscription | `%name% gifted %gift% subs!` | spoken |
| Cheer (bits) | `%name% cheered %bits% bits! %message%` | spoken |
| Tip / donation | `%name% tipped %amount%! %message%` | spoken |
| Merch purchase | `%name% bought %product%! %message%` | spoken |
| Raid | `%name% is raiding with %viewers% viewers!` | spoken |
| Reward redemption | `%name% redeemed %title%. %input%` | spoken |
| Stream online | `The stream is live!` | off |
| Stream offline | `The stream has ended.` | off |

The **Variables** card lists every word you can use: `%name%` (the viewer), `%user%`, `%platform%`, `%kind%`,
`%description%`, `%level%`, `%gift%` (the number of gifted subs), `%subtier%`, `%tier%`, `%title%` (the reward),
`%cost%`, `%bits%`, `%amount%`, `%percent%`, `%currency%`, `%recipient%`, `%cumulative%`, `%message%`, `%input%` (what
the viewer typed), `%viewers%`, `%product%` and `%quantity%`. Missing values are left empty.

## Something wrong?

| What you see | What to do |
| --- | --- |
| Nothing is read | Check **Speech enabled** on **Overview**, the **Read chat aloud** switch, and **Who is read aloud**. Messages starting with `!` and chat bots are skipped by the Default filter profile ([Filters](text-to-speech.md#filters)). |
| Only `!say` messages are read | **Mode** is on **Only speaking commands**. Set it to **Every message**. |
| One viewer is never read | They are marked **Ignored** or **Opted out** on the **Users** sub-page, or were muted with **Mute user** in the queue. |
| Events are not read | Turn on **Speak events**, and check that the kind is **Spoken** and above the minimums. |
| Viewers get "you are not allowed to use that." | That sub-command is a moderator one, or its row is switched off in **Sub-commands**. |
