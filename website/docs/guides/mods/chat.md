# Chat for mods

**In short:** the **Chat** page of the [mod portal](mod-portal.md) shows your Twitch, YouTube, Kick and Rumble chat
in one list. Your mods can delete messages, time people out, ban and unban from there, in their browser or on their
phone. Cuebot does it for them with your accounts, and writes down who did what.

**Example:** Riley mods for you from a phone. Someone spams links on Kick. Riley taps the line, picks **Timeout**,
types "spam" as the reason, and Cuebot times the person out on Kick. Your mod log now says Riley did it.

!!! tip "Where to find it"
    **For your mods:** the mod portal (`portal.techdaddydigital.com` in a browser, or **Mods** in the
    [phone app](phone-app.md#for-mods)) › page **Chat**. The tabs at the top are **Chat**, **Mod tools** and
    **Mod log**.
    **For you:** what each role may do is set in Cuebot under **Chat** (left rail) › **Mod portal** › card **Roles**.

![The mod portal's Chat page in a browser: chat from every platform in one list](../../assets/screens/portal-chat.png)

## What your mods see

- **One list for every platform.** Each line shows the time, the platform and the person's name. **All platforms**
  at the top switches to one platform.
- **Click a line** to get the tools for it: **Delete message**, **Timeout** (pick how long), **Ban**, **Unban** and
  **Warn**, and a box **Reason (optional, kept in the mod log)** for up to 500 characters. **Ban** asks first.
  A timeout with no length picked lasts 10 minutes.
- **Click a name** for the person's **user card**: their platform, their user id, their recent messages here, what
  mods did to them before, and the same tools.
- The tabs at the top of the page:
    - **Chat**: the list itself.
    - **Mod tools**: Shield Mode, unban requests and blocked terms (see [Twitch's moderation queues](#twitchs-moderation-queues)).
      It only shows when a platform has these tools and the mod's role has chat modes, ban rights or blocked terms.
    - **Mod log**: every moderation action, newest first: by you, by mods in the portal, by Cuebot's own rules, and
      by mods on the platform's website. It only shows for roles with **See the mod log (every mod's actions)**.
- **Pop out** opens the chat on its own in a tall window, without the menu. Put it on a second screen.

New messages, deletions and log rows appear by themselves. If a mod's browser cannot get live updates, the page
refreshes every few seconds instead.

### On a phone

The Chat page works in a phone's browser, and in the [phone app](phone-app.md#for-mods) under **Mods**.

- The portal's menu becomes a row across the top. Swipe it sideways to see every page.
- Tap a line for its tools. Tap a name, and the user card slides up over the lower part of the screen.

![The mod portal's Chat page on a phone](../../assets/screens/portal-chat-phone.png){ width="320" }

!!! tip "Look at the user id, not the name"
    Anyone can copy a display name, with lookalike letters too. The user card shows the platform and the account's
    user id, which nobody can copy. Check it before a ban.

## Each tool says what it will do

The platforms do not all allow the same things. Before a mod clicks, each button says what will happen on that
platform. Hover over it to see:

![A message clicked in the mod portal: Delete message, Timeout with its length, Ban, Unban, Warn and User card, with a box for the reason](../../assets/screens/portal-chat-actions.png)

| Button looks | What it means | Example |
|---|---|---|
| Normal | It works. | Ban on Twitch |
| Normal, with a note | It does the closest thing, and the note says how it differs. | Kick counts timeouts in whole minutes: 9 min 30 s becomes 10 min |
| **(website)** | There is no way to do it from Cuebot. The button opens the platform's own page. | Clear chat on Kick |
| Greyed out | Not possible on this platform, or not part of the mod's role. The note says which. | Warn on Rumble |

The timeout list shows what a platform really applies. On Kick it says **14 days (applies 7 days)**, because Kick's
longest timeout is 7 days.

**YouTube.** Each action uses some of your daily YouTube allowance (quota): a deletion or a warning costs 20 units; a
timeout, a ban or an unban costs 200. The tool notes say how much. See
[YouTube quota](../chat/moderation.md#youtube-quota). Everything except **Delete message** only works while a
broadcast is live. **Unban** only works for bans Cuebot made (Cuebot keeps YouTube's ban number); other bans are lifted
in YouTube Studio, and the button opens it. YouTube cannot end a timeout early.

**Rumble.** Rumble has no official way for apps to moderate. Normally **Delete message**, **Timeout** and **Ban** open
Rumble's own chat page. If you switched on the unofficial Rumble moderation in Cuebot (**Connect › Rumble**, card
**Moderation**; off at first, see [Rumble](../platforms/rumble.md)), they work from the portal while you are live:
a timeout becomes a 5-minute mute (or a mute until the stream ends, when it is longer), and a ban becomes a mute for
good. **Unban** always means unmuting the person on Rumble's website.

**Chat modes and clear chat** (slow mode, followers-only, subscribers-only, emote-only, and Shield Mode on Twitch)
are in a fold-out bar above the chat called **Chat modes and clear chat**, one row per platform, for roles that have
them. **Clear chat** asks "Clear all of Twitch's chat for everyone?" (with the platform's name) first.

**Mods can't type chat messages here.** The Chat page has no box for writing in your chat. Two things still put text
in your chat: **Warn** on Kick and YouTube posts "@name Warning from the mods: …" with the mod's reason, as Cuebot's
account; and an action with a **Send message** step that the mod's role may run.

## Twitch's moderation queues

Twitch holds some messages back, and keeps lists that the other platforms do not have. The portal shows them for
Twitch only. (The streamer's side is explained in
[Moderating your chat](../chat/moderation.md#twitch-held-messages-shield-mode-and-more).)

- **Held for review**, above the chat, lists the messages AutoMod or one of your blocked terms held back, with the
  number waiting. **Allow** lets a message into chat; **Deny** keeps it out. Messages decided a moment ago (by any
  mod, here or on Twitch) are under **Recently decided**. Twitch drops a held message nobody decides in time.
- The **Mod tools** tab has, for each platform that offers them:
    - **Shield Mode**: whether it is on and who turned it on, and a button to turn it on or off. Shield Mode uses
      the strict settings you chose for it on Twitch.
    - **Unban requests**: what each banned viewer wrote, a box for an answer they will see, and **Approve (unban)**
      or **Deny**. Approving lifts the ban; the portal asks first.
    - **Blocked terms**: the words and phrases Twitch keeps out of your chat. Type one and click **Block**, or
      **Remove** one (the portal asks first).
- **The user card** of a Twitch viewer says whether Twitch or a mod marked them suspicious, with **Monitor** (their
  messages are flagged for mods), **Restrict** (only mods see their messages) and **Not suspicious**.

Held messages, Shield Mode and new unban requests appear by themselves. Like every other tool, these are written to
the mod log with the mod's name.

## Safety limits

Cuebot checks every click from a mod before it reaches the platform:

- **Limits per mod.** A mod can make 10 bans and 30 timeouts in 10 minutes. After that the portal says, for example,
  *"Riley has made 10 bans in the last 10 min. Wait a little, or ask the streamer."* Other mods are not held up.
- **Protected people.** Mods cannot act against:
    - you (your channel on each platform);
    - the account Cuebot chats as (your bot) on Twitch, Kick, YouTube and Rumble, while it is signed in;
    - platform moderators and VIPs (from their chat badges, and from the platform's moderator list where it has one);
    - on Twitch: members of your mod portal who signed in with Twitch. A mod who signed in with Google or Discord, or a
      mod's account on another platform, is only protected if they are a moderator there.

    Only you can act against them, from Cuebot. **Unban** and **Not suspicious** are always allowed.
- **Paused and removed mods** can do nothing, at once. With **Must stay a Twitch mod** switched on, a mod you remove on
  Twitch is paused here too.

A refused click is written to the mod log as **Not sent**, with the reason.

## Who may do what

Moderation is not a "change": it never waits for your approval. It happens at once and goes into the mod log.

What a mod may do comes from their role: in Cuebot, **Chat › Mod portal**, card **Roles**. The tick boxes there have
these names:

![The Roles card: each role with its name, highest level, changes, groups and the permission tick boxes](../../assets/shots/mods/card-mod-portal-roles.png)

| Tick box on the role | Standard Mod | Lead Mod | Tech Lead | Needed for |
|---|---|---|---|---|
| **See the combined chat** | Yes | Yes | Yes | The Chat page; seeing whether Shield Mode is on |
| **Chat: delete messages, time out, warn** | Yes | Yes | Yes | Those tools; held messages (**Allow**, **Deny**); seeing whether a viewer is suspicious, and **Monitor** |
| **Chat: ban and unban (made with your account)** | Yes | Yes | Yes | **Ban**, **Unban**; **Restrict** and **Not suspicious**; unban requests (**Approve (unban)**, **Deny**) |
| **Chat modes, clear chat, Shield Mode, pins** | No | Yes | Yes | The **Chat modes and clear chat** bar, Shield Mode on or off, pinning messages |
| **Blocked terms** | No | Yes | Yes | Seeing and changing blocked terms |
| **See the mod log (every mod's actions)** | Yes | Yes | Yes | The **Mod log** tab |

Notes and linked accounts have their own tick boxes; see [Linked accounts in the portal](#linked-accounts-in-the-portal).

**Bans by your mods are made with your account.** So the platform's own log shows you, not the mod. To help:

- On Twitch and Kick the reason starts with the mod's name, like `[mod: Riley] spam`.
- Cuebot's mod log always names the mod.

!!! note "Portals set up before the Chat page"
    Standard Mod, Lead Mod and Tech Lead get the rights in the table above when Cuebot starts. Roles you made yourself
    get **See the combined chat** and **See the mod log** only, or every chat right if the role could already end the
    stream and ban (**End stream, ban, title and category**). To tick more, open the **Roles** card.

## Linked accounts in the portal

!!! warning "Pending review: off by default"
    Linked accounts are **off** until you turn on **Identity links** in Cuebot (**Chat** › **Chat** page ›
    **Options** button › section **Moderation**). The privacy position, the wording for viewers and how long links and
    notes are kept are still being checked by a reviewer. Read [Linked accounts and linked bans](../chat/identity-links.md)
    before you turn it on. While it is off, your mods see nothing about links or notes in the portal, and Cuebot
    refuses every link request from them.

With identity links on, your mods get the same link tools in the portal as you have in Cuebot. (Not sure what a link
is? Read [How sure is a link?](../chat/identity-links.md#how-sure-is-a-link) first.)

- **The user card** has a **Linked accounts** section: the person's other accounts, how sure each link is
  (**Suggested, not confirmed**, confirmed by whom, for example **confirmed by Kitsune and Riley**, or
  **Verified by the viewer**), and the evidence stored with it. Same names on other platforms show as a hint only;
  they never link anything.
- **Same person as...** lets a mod pick the other account from the recent chat (or a same-name hint), tick the
  messages that show it (for example the viewer saying "I'm rowdyguy on Kick"), and add a note. It is a
  **suggestion** until someone else confirms it: you, or a mod whose role may confirm links. Nobody can confirm their
  own suggestion. If the other account already belongs to someone, the portal asks whether to merge the two people or
  move just that account.
- **Verify with !link** shows the mod a one-time code with a 10-minute countdown. The mod sends it to the viewer
  privately; the viewer types `!link CODE` from their other account. That link is **verified**.
- **Confirm**, **Wrong** and **Unlink** are next to each account. **Unlink** lists the bans and timeouts that were made
  through the link and are still in force, and offers to lift them (ticked when the link was wrong).
- **Notes** about a viewer follow their linked accounts. The portal reminds mods not to write down health, religion,
  politics, sexuality, beliefs or similar personal details.

**Ban** and **Timeout** on a linked account open a preview first. Nothing is sent yet. It has one row per account,
with:

- the link, and how sure it is;
- what will happen there: the timeout each platform really applies, or the YouTube quota a ban costs;
- whether the row is ticked.

Confirmed and verified links start ticked. Suggestions start unticked, and a mod cannot ban through a suggestion at
all. A platform Cuebot can't moderate shows **By hand**, with a link to the website (Rumble, unless you switched on
its unofficial moderation). A reason is required. A permanent ban on more than one platform asks a second time
("Ban 3 accounts on 3 platforms?").

The result shows each platform:

- **done**;
- **failed**, with **Retry**. A failure on one platform does not undo the others;
- **by hand**: open the website, do it there, then click **I did it**.

**Undo incident** lifts every ban and timeout of that decision that is still in force. It is in the dialog, and next to
the incident in the **Mod log**, where the rows of one decision are grouped. Lifting needs the ban and unban right.
Deleted messages cannot be restored, and bans done by hand are lifted by hand.
A YouTube timeout ends by itself.

When an account is newly linked to someone banned elsewhere, a **Banned elsewhere** strip above the chat asks
"... is linked to a person banned on Twitch. Apply here too?". **Ban here too** needs a reason; **Dismiss** leaves it.

You are told about every linked ban or timeout a mod makes, and can undo it. Undoing everything one mod did in the
last hour stays with you, in Cuebot; mods do not have it.

| Tick box on the role | Standard Mod | Lead Mod | Tech Lead | What it allows |
|---|---|---|---|---|
| **Read notes about viewers** | Yes | Yes | Yes | See notes on the user card; see linked accounts |
| **Add notes about viewers** | Yes | Yes | Yes | Write notes, and change or delete their own |
| **Delete notes about viewers** | No | Yes | Yes | Change or delete other mods' notes |
| **Suggest linked accounts** | Yes | Yes | Yes | **Same person as...**, **Verify with !link**; see linked accounts |
| **Confirm linked accounts** | No | Yes | Yes | **Confirm**, **Wrong** and **Unlink** (a mod can always withdraw their own suggestion) |
| **Time out across linked accounts** | Yes | Yes | Yes | Time out through linked accounts (also needs the timeout right) |
| **Ban across linked accounts** | Yes | Yes | Yes | Ban through linked accounts, **Ban here too** (also needs the ban right) |

A mod whose role lacks the linked right still gets the plain tools for the account they clicked. Rows of the mod log
about links (who linked or unlinked whom) are shown only to roles that may see linked accounts. Each mod may make 5
linked **bans** an hour; linked timeouts only count towards the normal 30 timeouts in 10 minutes.

Cuebot reads the accounts, names and the messages attached as evidence from its own chat, never from the mod's
browser, and checks every request again.

## Tell your mods (and viewers)

**The mod log records what each mod does**: who deleted, timed out, warned or banned whom, when, the reason, and the
text of deleted messages. It also keeps held messages a mod allowed or denied, the text of unban requests and the
answer sent, and the terms blocked or removed. Tell your mods before you invite them. The invite page says so too.

The log stays on your computer, in Cuebot's data folder (it is part of your backups). Nothing about your chat is kept
on the portal relay. Old details are blanked after a while:

- deleted message text after 60 days;
- the person's details on timeouts, warnings and deletions after 180 days;
- a ban 24 months after it was lifted;
- link suggestions nobody confirmed after 60 days;
- notes 24 months after they were last changed.

## Every setting

These mod settings live in `moderation.json` in Cuebot's data folder. Cuebot has no page for them yet; close Cuebot
before you edit the file. (The same file holds the switches on the Chat page's **Options**, which you change there.)

| Setting | What it does | Default |
|---|---|---|
| `MemberBansPerWindow` | Bans one mod may make in the time window. 0 turns the limit off. | 10 |
| `MemberTimeoutsPerWindow` | Timeouts one mod may make in the time window. 0 turns the limit off. | 30 |
| `RateWindowMinutes` | The time window for the two limits above, in minutes. | 10 |
| `MemberLinkedBansPerHour` | Linked bans one mod may make in an hour. 0 turns the limit off. | 5 |
| `SoftWarnings` | **Warn** on Kick and YouTube (which have no warnings) posts an @-message in chat. `false`: Warn is greyed out there. | `true` |
| `MessageTextDays` | Days the text of a deleted message is kept. | 60 |
| `TimeoutDays` | Days timeouts, warnings and deletions keep the person's details. | 180 |
| `BanMonthsAfterEnd` | Months a lifted ban keeps the person's details. | 24 |
| `UnconfirmedLinkDays` | Days a link suggestion nobody confirmed is kept. | 60 |
| `NoteMonthsAfterEdit` | Months a note is kept after its last change. | 24 |

The keeping periods can only be made shorter, down to 1 day; a bigger number counts as the default.

It is a good idea to say in your channel rules that you moderate every platform you stream on together, and how
viewers can ask about a ban.

## Something wrong?

- **A button is grey.** The note under it says why: the platform can't do it, it isn't connected in Cuebot, or the
  mod's role doesn't have the right. Tick the right on the role (**Chat › Mod portal › Roles**).
- **"has made 10 bans in the last 10 min"**: the per-mod limit. Wait, or raise it in `moderation.json`.
- **A click shows Not sent in the mod log.** The reason is next to it: often a protected person (see
  [Safety limits](#safety-limits)), or a paused mod.
- **YouTube tools do nothing.** Only **Delete message** works when you are not live, and your daily quota may be used
  up; it comes back at midnight Pacific time.
- **No Mod tools or Mod log tab.** The role lacks the rights for them (see the table above), or no connected platform
  has those tools.
