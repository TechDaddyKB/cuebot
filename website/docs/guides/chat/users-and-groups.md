# Users and groups

Cuebot remembers the viewers it has seen. You can sort them into **groups**, like `Regulars` or `Friends`, and then
give a group special rights or more points. **Example:** put CozyCass and Kitsune in `Regulars`, and only `Regulars`
can use your `!clip` command.

!!! tip "Where to find it"
    **Chat** (left rail) › **Users & Groups**, tabs **Users** and **Groups**. Or press ++ctrl+k++ and type "users".

![Chat > Users & Groups](../../assets/screens/page-users-groups.png)

## The Users tab

The list shows every viewer Cuebot has seen chat on a connected platform, with **USER**, **PLATFORM**, **FIRST SEEN**,
**LAST SEEN**, **MESSAGES** and **ROLES**.

- The box on the left of the list shows one platform only (**All** = every platform).
- **Search name or id** narrows the list.
- Click a viewer to see their [watch time](#watch-time-and-regulars) below the list. Type other minutes and click
  **Set time** to change it. You see this once Cuebot has counted some watch time.
- Click a viewer to write a [title and a private note](#notes-about-a-viewer) about them.
- **Export data** saves what Cuebot holds about the selected viewer (and accounts linked to them) as a JSON file, for
  when they ask for a copy. See [When a viewer asks what you hold](identity-links.md#when-a-viewer-asks-what-you-hold-or-to-be-forgotten).
- **Forget viewer…** shows which accounts will go and where shared points will move. For a YouTube viewer, only
  that account goes unless you tick the box to include their other confirmed accounts. Check the names before
  you click **Forget viewer**. Active bans keep the account ID. Logs and older backups can still hold their data.
  Restoring an older backup can bring the viewer back.

### Importing viewers

Until you choose **I have switched**, each import starts with the points and minutes you had before the first
import and adds the amounts in the backup you chose. Points earned or spent while trying Cuebot can be replaced.
Check the totals before continuing. After you switch, Cuebot keeps its own numbers.

A name alone is not enough to match a viewer. Their points and minutes wait until you choose an account.
Cuebot checks up to 3,000 new YouTube channel IDs a day. If you are offline, signed out or out of quota,
those viewers wait for a check or their next chat. The [time limit for inactive viewers](#youtube-viewers-who-stay-away) still applies.

Accounts linked by a profile import share points and watch time. A link from an import cannot give another account
access to commands for regulars or viewers of a certain rank. Only links confirmed in Cuebot count for those checks.

### Personal welcomes

An imported personal welcome uses **First words**. Keep the **Imported welcome ID** in the trigger so it runs
only for accounts linked to that welcome. Clearing it lets the trigger match everyone. A name alone never matches.
Read and approve the action before switching it on. Personal and general welcomes share one queue and run one at a time.

A viewer whose personal welcome is on gets only that one, not the imported general welcome too. Viewers you left out
in the other bot never get the imported general welcome.

### Notes about a viewer

Click a viewer. Type a **title** (like `Gardener`) or a **note** below the list, and click **Save note**. To remove
them, empty both boxes and click **Save note** again.

- A command can show the title in chat. It cannot show the private note.
- It is one note for the whole person: accounts linked for points share it.
- A viewer with a note is in the list even if they have not chatted yet.
- **Forget viewer** removes the note, and **Export data** puts it in the file for the viewer.

These are not the [notes for your team](identity-links.md#notes), which moderators can read.

## Groups

Use groups to:

- let only that group use a command, or keep it out (see [Chat commands](commands.md#permissions));
- give that group a points multiplier (see [Points](points.md#how-viewers-earn-points)).

![The Groups tab: New group name and Create, and the groups Regulars (2 members) and VIP raiders (1 member)](../../assets/shots/chat/chat-users-groups-groups.png)

**Make a group:**

1. Open the **Groups** tab.
2. Type a **New group name**, like `Regulars`.
3. Click **Create**.

**Put people in a group, from the Users tab:**

1. Click the viewer in the list.
2. Pick the group under **Add to**.
3. Click **Add user**.

**Or from the Groups tab:**

1. Click the group.
2. Under **Add a member**, type the **Platform** (like `Twitch`) and the **User name**.
3. Optional: the **User id**. It stays the same when the person changes their name, so the group keeps working.
4. Click **Add**.

**Remove** takes one person out. **Clear members** empties the group; **Delete group** removes it. You can rename a
group in its **Name** box.

!!! note "Renaming a group"
    If you rename a group, commands that allow or deny it follow the new name by themselves.

Cuebot also has **built-in groups** that fill themselves, like `@Followers`, `@Regulars` or `@Banned`. They are not
listed here, but you can tick them in a command's permissions: see [Built-in groups](commands.md#permissions).

## First words

The **First words** trigger runs for a viewer's first chat message, handy for a "welcome in!". "First" means the first
since Cuebot started, since the stream went live (when **Reset when a stream goes live** is ticked), or since you
clicked **Reset first words now**. So after a restart of Cuebot, everyone is welcomed again.

![The First words and People in chat settings](../../assets/screens/card-first-words.png)

| Setting | What it does | Default |
| --- | --- | --- |
| **Reset when a stream goes live** | Everyone counts as new again each time you go live, so each viewer is welcomed once per stream. | On |
| **Reset first words now** | Forgets who already chatted. It applies to the platform picked in the box on the left of the list (**All** = every platform). | |

## People in chat

The **People in chat (every few minutes)** trigger runs regularly with everyone who chatted recently, for example to
give them points for watching.

| Setting | What it does | Default |
| --- | --- | --- |
| **Present if they chatted in the last** … min | A viewer counts as here while they chatted within this many minutes. [Points](points.md) use the same window for watching. | 10 |
| **Fire 'People in chat (every few minutes)' every** … min | How often the trigger runs. 0 turns it off. | 5 |

!!! note "Not the same as the Twitch trigger"
    The Twitch trigger **People in Twitch chat (checked regularly)** is a different one: it asks Twitch who is
    connected to your chat, lurkers included. It is set on **Connect** › **Twitch** › tab **Settings**. See
    [Twitch triggers](../../reference/triggers/twitch.md).

## Watch time and regulars

Cuebot can count how long each viewer watches your streams, and make viewers who watch a lot **regulars**. This is off
until you tick **Count watch time**.

**Example:** set **A viewer is a regular after** to 10 hours, and tick `@Regulars` under **Allowed groups** of `!clip`.
Now viewers with 10 hours of watch time can use it.

![The Watch time settings](../../assets/screens/card-watch-time.png)

| Setting | What it does | Default |
| --- | --- | --- |
| **Count watch time** | Gives everyone who is watching one minute for each minute you are live. Turning it off keeps the time people have. | Off |
| **Count each chat message for** … min | A chat message counts as watching for this many minutes, on sites that do not say who is in chat. | 15 |
| **Also count time while offline** | Counts time in chat while you are not live. It is kept apart: it makes nobody a regular and is not on the leaderboard. | Off |
| **A viewer is a regular after** … hours | How long someone must watch to be a regular. 0 means nobody is a regular. | 0 |
| **Leave out chat bots** | Bots get no time. These are your bot account and the bots Cuebot knows from the Points and Moderation pages. | On |
| **Leave out these viewers** | Names with commas between them. They get no time and are not on the leaderboard. | empty |
| **Leave out these groups** | The same, for everyone in these groups of yours. | empty |

You are always left out yourself.

!!! note "Watch time is an estimate"
    No site tells Cuebot who is really watching.

    - **Twitch** says who is connected to your chat. They all count, also people who never type. For this, sign in to
      Twitch and leave its viewer list on (**Connect** › **Twitch** › tab **Settings**). Without the list, Twitch works
      like the other sites.
    - **YouTube, Kick, Rumble and other sites** do not say it. There, only people who chat count, for 15 minutes after
      each message. Someone who watches for hours without a word gets nothing.

**Good to know:**

- [Linked accounts](identity-links.md) are one person. Their time is added up, and being in two chats at once counts once.
- Live on two sites? Each viewer still gets one minute per minute.
- Moving the clock forward gives no extra minutes. Long breaks while your computer sleeps or Cuebot is closed do not count. After a crash, the last minute or two can be
  missing.
- If Twitch sends no list for a moment, Cuebot goes on with the last one.
- **Regulars get no moderator rights.** `@Regulars` is only a group. Use it for
  [commands](commands.md#permissions), for [extra points](points.md#extra-points-for-groups) and in the step
  **User in group**.
- `@Regulars` is not the same as a group you made yourself and called `Regulars`. You can have both. The **Regular** box for text to speech is separate. It only affects speech permissions.

When two viewers share a name, use the **User id** field in watch time steps to pick the right account.

**Show it in chat:** make a command `!watchtime` with the step **Get watch time**, and then send
`%watchUser% watched %watchTime%`. **Get watch time leaderboard** lists who watched longest. The trigger
**Became a regular** runs when someone reaches your hours, handy for a thank-you. It does not run when linking two
accounts takes someone over the hours.

## YouTube viewers who stay away

YouTube has a rule: 30 days after Cuebot last heard about a viewer from YouTube, it must check them again or erase them.
Cuebot does the checking for you, so a viewer who takes a long break keeps their points.

| Setting | What it does | Default |
| --- | --- | --- |
| **Keep YouTube viewers who stay away** | Cuebot asks YouTube about once a month whether these viewers still exist, and updates their names. Unticked, checks stop. Viewers go 30 days after their last chat or successful check, whichever came later. | On |
| **Erase them after** … months | A viewer who has not been active for this long is erased. 12 is the most. | 12 |

The line below the settings shows how many viewers are kept, when the next check is, and how many were erased and why.

**Who is kept?** Viewers with something worth keeping, like points, watch time, notes, a group, a quote, a linked
account or a voice you picked. Someone who only said hello once is erased after 30 days.

Sign in to YouTube and run Cuebot regularly. Check this page for warnings about missed checks.
If the dates were saved by a newer Cuebot, update Cuebot to resume automatic checks and erasing.

- **Cuebot was closed or asleep for more than 2 days?** Viewers worth keeping who passed their deadline get
  3 extra days from the first check after the break. Restarting does not give them more time.
  Cuebot also gives overdue viewers these 3 days when it first finds them after an update.
- **YouTube left a channel out?** It may be hidden. Cuebot tries again. If the channel still cannot be checked
  by the deadline, Cuebot erases the viewer.
- **The viewer shares points with another account?** Cuebot saves their points, watch time and pending refunds on the other
  account before removing the link. It tries Twitch first, then Kick. Private text from store orders is removed.
  If the move fails, Cuebot keeps the link so you can try again.
- **Your computer's clock went back?** Cuebot waits with checking and erasing until it is right again, 3 days at most.

The checks are cheap: about 24 units of your [YouTube quota](../platforms/youtube.md#quota-youtubes-daily-limit) a month for
1,000 viewers. Twitch and Kick viewers are not checked and not erased.

## Triggers and sub-actions

- Triggers: **First words**, **People in chat (every few minutes)** and **Became a regular**. See
  [Users triggers](../../reference/triggers/users.md).
- Sub-actions for users and groups: see [Users sub-actions](../../reference/sub-actions/users.md) and
  [Groups sub-actions](../../reference/sub-actions/groups.md).

## Something wrong?

- **A viewer is missing.** They show up once they chatted on a connected platform. YouTube viewers are erased after a
  while: see [YouTube viewers who stay away](#youtube-viewers-who-stay-away).
- **A viewer gets no watch time.** Tick **Count watch time** and check that you are live. On sites other than Twitch
  they must chat. Check that they are not left out.
- **Everyone got welcomed again.** Cuebot was restarted, or **Reset first words now** was clicked.
- **A group member's command stops working after they changed their name.** Add them again with their **User id**.
