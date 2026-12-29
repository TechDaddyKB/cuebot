---
description: "How to move from Mix It Up to Cuebot: what comes over, what works differently, and how to switch without two bots answering at once."
---

# Moving from Mix It Up

Cuebot can read a backup of Mix It Up. It shows you what works, brings over what it can, and lists what is left for you
to do. You do not have to switch at once: you can try Cuebot first and import a newer backup later.

!!! note
    Cuebot is its own project. It is not affiliated with Mix It Up.

!!! tip "Where to find it"
    In Cuebot: **Settings** (left rail, at the bottom) › **Import / Export** › tab **Import from another bot**. Or press
    ++ctrl+k++ and type "import".

## The short version

1. Make a backup in Mix It Up. [How](#before-you-start-make-a-backup)
2. Choose it in Cuebot and read the report. Nothing changes yet.
3. Answer a few questions and click **Import**. What could answer or act by itself comes in **off**.
4. Work through the to-do list. Read and approve your actions.
5. On the day you switch: import a last backup, stop Mix It Up, then switch things on in Cuebot.

## What comes over

The report in Cuebot tells you this for each of your own commands. This is the overview.

| From Mix It Up | In Cuebot |
| --- | --- |
| **Comes over** | |
| Chat commands and action groups | Come in **off**, with their words, prices, cooldowns and most rules about who may use them. You approve each one before it can run. |
| Commands for events, like a follow or a raid | The same, for the events Cuebot has. |
| Timers | Come in as timer groups, **off**. |
| Points and ranks | Balances, ranks and rules. Earning is **off** until you turn it on. The **On Host** bonus becomes the raid bonus, because Mix It Up paid it for raids. |
| Watch time | The minutes of each viewer, and how many hours make someone a regular. |
| Quotes | Text, number, game and date. If the backup uses a number twice, only the first usable quote can move. Your existing quotes keep their numbers. Leaving all quotes out keeps your numbering settings. The layout of your quote messages does not come over. |
| Counters | The names and numbers. Text files need your yes again. |
| Your notes and titles for viewers | Only if you want them. |
| Hotkeys | Come in **off**. Cuebot cannot wait for a key to be let go. |
| **Works differently** | |
| Commands that deleted the viewer's message | Review and approve **Delete the chat message** for Twitch, YouTube and Kick. Mix It Up could ask to delete even a refused command. Cuebot tries only when the action starts and it has the message ID. Messages from you, moderators and VIPs stay. On YouTube each one costs [quota](../chat/moderation.md#youtube-quota). Chat games leave the message. |
| Moderation rules and strikes | Come in **only watching**. Bans are never imported. |
| Spin, Slots, Duel, Steal and Heist | Come in as [chat games](../chat/chat-games.md), **off**. A game with unclear bets or payouts stays behind. If a game had more than one points rule, the first one becomes the bet and the others stay behind. If it had several chat words, one of them starts it. |
| Overlays | Become overlays with a new address. Most widgets have a Cuebot widget that looks a little different. Live totals and timers start fresh. |
| Starting the end credits | Hides the credits roll for a second and shows it again, so it rolls from the start. A step that adds a line of text becomes a disabled note. |
| Code you wrote for a widget or page | Comes in hidden and does not run until you read and approve it. |
| Prize wheel | Comes over with its prizes and chances. Its prize actions come in **off**. |
| Voices and sounds | Speech gets the same voice, or a voice on your computer. Sounds need their file on this computer. |
| Channel rewards | A command stays linked to its Twitch reward. Cuebot can only change rewards it made itself, so make the others again if you want that. |
| Web links (webhooks) | Need a **new address**. Make a [custom webhook](../services/custom-webhooks.md) with the name from the report, then paste its address into the other service. |
| C# and Python scripts | Come in, but you have to adapt the code. JavaScript stays off. |
| **Does not come over** | |
| Logins, passwords and keys | Never. [Sign in again](#sign-in-again). |
| Inventories, stream passes and the redemption store | Cuebot has nothing for them yet. A command that costs an inventory item stays off. Text codes for them cannot be filled in. |
| Old statistics | They stay in your backup. |
| Other games, like Trivia, Hangman, Roulette and Bet | Not in Cuebot. |
| Built-in chat commands, giveaway settings, music folders, window and chat looks | Set these up in Cuebot yourself. |
| Rules for a Patreon benefit, one YouTube membership level or a custom Trovo role | Cuebot cannot check these. The command comes in but stays off, and the report says why. |
| Platforms Cuebot does not have, like Trovo, Velora or Joystick | Their events do not start anything. Viewers who are only there keep waiting. |

A single step that Cuebot cannot do becomes a switched-off **note** in the action. The note says what is missing, and the
other steps still work.

## Before you start: make a backup

In Mix It Up:

1. Open **Settings**, then **Advanced**.
2. Next to **Backup your current settings**, click **Backup Settings**.
3. Choose a folder and save. The file name ends in `.miubackup`.

!!! warning "Keep this file safe and private"
    The file contains your logins. Do not send it to anyone, and do not post it when you ask for help.

    It is also the only place for what Cuebot does not take over, like old statistics, inventories and stream passes.
    **Keep it, also after you have finished the move.** Cuebot only reads it and never changes it.

## Move step by step

### 1. Read the report

1. In Cuebot, open the tab **Import from another bot**.
2. Click **Choose a backup file…** and pick your file, or drop it on the page.
3. Wait a moment. **Cancel** stops it.

You can use **Choose a folder…** instead, for a folder with a `.miu3` and a `.db3` file. Close Mix It Up first. If you see
several profiles, look at the name and date to choose one.

The report starts with your commands, timers and events. Click a number to see only those.

| It says | It means |
| --- | --- |
| **Will work** | Cuebot can do the same. |
| **Works a little differently** | It works, but not exactly as before. |
| **Needs you** | Pick a file, sign in, read a step or answer a question. |
| **Needs a look** | Cuebot cannot tell. Check it yourself. |
| **Waits for a later version** | Cuebot cannot do this part yet. |
| **Stays off** | Cuebot has nothing for a part of it, or cannot check who may use it. This also counts for what you leave out or deleted in Cuebot. For a setting it says **Not moved**. |

Click a line to read why. An item gets the answer of its worst part, so one missing step can mark a whole command.

Lines that start with **Not brought over** name options that stay in your backup. Cuebot groups repeated notes and leaves known
defaults off the list. Check shared waits before switching on commands. If two waits have names that differ only in
capital letters or spaces at the ends, Cuebot uses the first time in the backup for both.

The report follows your choices. If you leave something out before you import, or deleted it in Cuebot after an earlier
import, the report and the anonymous counts reflect that choice. If you keep a command you edited in Cuebot,
the report leaves out any steps or rules that apply only to the backup. Save the report again after changing an
answer if you want the new results in a file.

The report also shows how many points, minutes and strikes come over, wait or stay out, and why. It counts accounts
without an ID or name, because Cuebot cannot tell whose they are and gives them to nobody. Old account dates, roles and
personal command lists stay in your backup. Cuebot checks current roles before letting someone use a command.

- **To do** lists what only you can do.
- **Voices** shows which voice will speak for each old voice. **Listen** plays a local one. Your stream may pick up the
  sound. See [Voices from another bot](../sound/text-to-speech.md#voices-from-another-bot).
- **Save report…** makes a file for yourself. It has your command names in it, so keep it private.
- **Copy anonymous summary…** shows only counts and your Cuebot version. You can share that when you ask for help.

### 2. Answer the questions

Click **Next: import…**. Under **Before you import** you see only the questions your backup needs. Not sure? Leave them as
they are.

| Question | If you leave it |
| --- | --- |
| Let a voice on this computer speak until you enter your key? | Those voices stay silent until then. |
| Which speech service did you use? | Those steps are left out and become a note. |
| What does this quote date mean? | Those quotes come in without a date. |
| Bring over your notes about viewers? | They come in. Only you can see them. |
| Which folder is for counter files? | Cuebot suggests one. It writes nothing before you say yes to each file. |
| Use a backup that is older, or has no date? | What would go back to an older version is left out. |

**What happens** lists what comes in, what stays as you made it, and what does not come in and why.

### 3. Import

Click **Import**. Cuebot makes a backup of itself first. Commands, timers and points in Cuebot wait until it is done.
**Cancel** puts everything back. If Cuebot closes in the middle, it puts things right at the next start.

### 4. Work through the to-do list

After the import you see **To do**. Tick what is done; Cuebot remembers it. **Open** with a page name takes you to the
right place. You find it all again under **Your last import** at the top of the tab: click **Show it**.

These are worth a check:

- **Files and sound devices**: pick them again if they are missing. Do this before you approve the action.
- **Overlays**: add the new address to OBS. See [Put it in OBS](../overlays/overlays.md#put-it-in-obs).
- **Text codes**, like `$username`: most work. If Cuebot cannot fill one in, it tells you, and the command stays off.
- **Who speaks in chat**: Cuebot uses the account you choose for each chat.
- **Names**: when a name was already taken, Cuebot adds a number, like "Coins (2)". It looks at each kind of item by itself,
  so a command can become "Hello (2)" while its action is still called "Hello".

If a program is closed or a scene, person or file is missing, imported actions
[go on with the next step](../actions/logic-and-branches.md). [History](../actions/history.md#the-steps-of-a-run) then
says **Carried on**.

### 5. Approve your actions

**To approve** lists every imported action. None of them can run before you have read it.

1. Click **Open** next to an action.
2. Read all its steps. If there is a box with steps to tick, tick the ones you trust. Not every action has one.
3. Click **Approve**.

Take care with web links, programs and scripts. Cuebot removes the keys it recognises, but it can miss one inside a text.
More: [Locked: approve an imported action](../actions/action-editor.md#locked-approve-an-imported-action).

### 6. Switch on

**Ready to switch on** lists what you approved and what was on in Mix It Up. **Switch them on** turns on all of it.
**Keep off** takes one thing off the list; you can turn it on yourself later.

!!! warning
    While Mix It Up still runs, both bots would answer. See [Try both side by side](#try-both-side-by-side) first.

### Viewers who wait

Cuebot gives points and watch time only when it is sure who somebody is. The others wait, and nothing is lost. Under
**Waiting viewers**, click **Show the list…** to see who waits and why.

- **Give to…** gives what they had to a viewer you choose. You can do this once for each waiting viewer. Be sure it is
  the same person: anybody can take a name.
- **Leave out…** deletes what they had. A later import does not bring it back.
- **Ask YouTube again** checks YouTube channels.

**YouTube viewers** first need a check that their channel still exists. For that you have to be
[signed in to YouTube](../platforms/youtube.md). Cuebot checks up to **3,000 of them a day**, so a big channel takes a few
days. Someone who writes in your chat does not have to wait. YouTube viewers who have been away too long
[are not kept](../chat/users-and-groups.md#youtube-viewers-who-stay-away).

### Import a newer backup

Click **Import a backup…** as often as you like, with a newer file each time.

- Cuebot replaces what changed in Mix It Up.
- It keeps what you changed or deleted in Cuebot. To replace one of those, tick it under
  **Changes you made in Cuebot**.
- Approving an action, or switching on an action, command or timer, does not count as your change. Switching on a chat game
  or auto-moderation does.

**Points and watch time have their own rule.** They become the number in the backup, plus what the viewer had in Cuebot
before the **first** import. What they earned or spent in Cuebot in between is replaced.

| Example: Kitsune | Points in Cuebot |
| --- | --- |
| Before the first import | 20 |
| The first backup says 500 | 500 + 20 = **520** |
| Kitsune earns 30 in Cuebot | 550 |
| The next backup says 600 | 600 + 20 = **620**. The 30 are gone. |

So let viewers earn and spend in Mix It Up until you switch.

### I have switched

Stopped using Mix It Up? Import one last backup, then click **I have switched…**. From now on the points, watch time and strikes in
Cuebot count, and a later import leaves them alone. Clicked too early? **I still use my other bot…** takes it back, until
you finish the import.

### Undo or finish

**Undo the import…** takes back the last import. It first shows what goes away, what is put back and what stays because you
changed it. Nothing happens before you say yes. You can do this for **60 days**. Near the end Cuebot shows a notice, and
you get at least a week after it.

**Finish for good…** is for when you are happy with everything. What you imported stays. Cuebot deletes what it kept for
the undo, together with the viewers who still wait. After that you cannot undo, and points and watch time never come in
from a backup again. You do not have to finish.

Older Cuebot backups can still hold imported viewer data. See
[Your data and privacy](../help/your-data.md#profiles-from-another-bot).

## Try both side by side

Right after an import, your imported commands, timers and games are off in Cuebot, so Mix It Up can go on as before. But
Cuebot also has things of its own:

- **Cuebot answers `!points`, `!top`, `!slots` and a few more by itself.** Turn off the ones that Mix It Up answers too,
  under **Community › Games & Commands**. See [Games and commands](../chat/games-and-commands.md).
- **Leave earning off** for your imported points.
- **Leave auto-moderation on Only watch.** Then only one bot deletes messages.

To try one command: approve its action, turn that command **off in Mix It Up**, and turn it **on in Cuebot**. Turn it back
when you are done. To see what an action would do without running it, use **Test…** and then
[**Preview effects**](../actions/action-editor.md#preview-effects).

## Your switch day

Pick a day without a stream.

1. Finish open bets and wheel spins in both bots.
2. Make a new backup in Mix It Up and import it in Cuebot.
3. Close Mix It Up, and make sure it does not start with your computer.
4. Click **I have switched…**.
5. Click **Switch them on**. Check **Chat Commands**, **Timers**, **Chat games** and **Hotkeys** for what is still off.
6. Turn on [earning](../chat/points.md#how-viewers-earn-points) for your points, and the automatic reset if you used one.
7. Tick [**Count watch time**](../chat/users-and-groups.md#watch-time-and-regulars) if you want Cuebot to go on counting.
8. Replace the old overlay addresses in OBS with the new ones.
9. Paste the new web links into the services that use them.
10. Try a few commands, an alert and a voice while you are not live.
11. After a stream or two, read the auto-moderation log and choose **On**.

Keep Mix It Up installed for a while, just not running. And keep your last backup file.

## Sign in again

Logins and keys **never** come over. In Cuebot:

- Sign in to [Twitch, YouTube and Kick](../platforms/index.md), and with your bot account if you have one.
- Connect [OBS](../apps/obs.md) and your other [stream apps](../apps/index.md).
- Connect your [donation services](../services/tips-and-donations.md) and your
  [Discord bot](../services/discord-bot.md).
- Enter the keys of online voices under **Audio › Text to Speech › Engines**.

## Moderation and games

- **Auto-moderation only watches at first.** It writes in its log what it would do, and touches nobody.
- **Strikes add up.** The import shows how many strikes are in the backup, how many come in, how many wait, and which ones
  do not count and why. If the backup has a viewer twice, the same number counts once. If the numbers disagree, neither
  counts. A saved zero counts as a number. A missing count does not.
- **Bans are never imported.** Words that led to a ban go under **The worst words**. You choose what happens with them.
- If you already made rules in Cuebot, yours stay and the imported ones do not come in.
- **Games come in off.** Check the bets, chances and replies first. Steal also needs your permission to take points.
- **The prize wheel** can be visible on its overlay, but its prize actions are off. Approve them and turn them on before
  anyone spins.

More: [Auto-moderation](../chat/auto-moderation.md#bringing-rules-over-from-another-bot) and
[Chat games](../chat/chat-games.md#bringing-games-over-from-another-bot).

## On a Mac or Linux

You can make the backup on Windows and import it on a Mac or a Linux computer. Copy the file over in a private way.

- **Voices**: Cuebot has no built-in voice for macOS, and Windows voices only speak on Windows. **Before you import**,
  [download a free voice](../sound/text-to-speech.md#the-voice-library-free-voices-on-your-computer) such as Piper. It then
  stands in for voices that are missing. Or use an online service with your own key. Did you import first? Add a voice and
  import the same backup again.
- **Files**: a place like `C:\Sounds\horn.mp3` does not exist here. Copy your sounds, pictures and videos to this
  computer and pick each one again in its step.
- **Programs**: a step that starts a Windows program needs a program for your system.
- **Hotkeys** need your permission first. See [Windows, Linux and Mac](../actions/hotkeys.md#windows-linux-and-mac).
- Some apps, like Voicemod, are made for Windows. Their steps need that app.

## Privacy

Cuebot reads your backup on this computer and does not upload it. While it reads, a copy is in a private folder of your
Cuebot data. Cuebot deletes the copy before it shows the report. If the computer stops at that moment, Cuebot tries to
delete it the next time it starts. Only the **channel IDs** of YouTube viewers are sent, to
YouTube, to check that the channel still exists. No names, points or notes go with them. That happens when you click
**Ask YouTube now**, and by itself after an import while you are signed in to YouTube.

Once an action is on, its steps use the services you chose. An online voice, for example, gets the text it has to say.

## Questions and problems

| What you see | What to do |
| --- | --- |
| The backup **is damaged and could not be read** | Make a new backup in Mix It Up and try again. |
| **This is not a profile or backup of another bot that Cuebot can read**, or **This archive is not a backup of another bot that Cuebot can read** | You picked another file. Choose the one that ends in `.miubackup`. |
| It was saved by **an old version of the other bot** | Update Mix It Up, open it once and make a new backup. |
| It was saved by **a newer version** than Cuebot knows | [Update Cuebot](updating.md). |
| **The other bot has this profile open** | Close Mix It Up completely, or use a backup file: that works while it is open. |
| **A chat game has open bets** | Wait until the game ends or cancel it, then try again. The same goes for a wheel that spins and a paid viewer queue command that still runs. Nothing was changed. |
| **Something in your Cuebot changed meanwhile** | Look at the new list and click **Import** again. |
| **These viewers belong to a different source profile** | Cuebot already has viewers from another profile. Make a separate [Cuebot profile](../platforms/profiles.md) for these. |

**A viewer's points are missing.** Look for them under **Waiting viewers** › **Show the list…**. If they are there, ask
them to write something in your chat, or use **Give to…**. Not there? Look under **Your viewers** before an import: it
says how many viewers stay out and why, and how many points, minutes and strikes that is.

**A viewer has fewer points than yesterday.** You probably imported a newer backup. Read
[the rule about points](#import-a-newer-backup).

**A command does not answer.** Check that its action is approved, and that the action and the command are both on. A new
import that changes a command locks its action again.

**A step is missing.** Open the action and look for the note **Not brought over**. It says why.

**Something else?** See [Troubleshooting](../help/troubleshooting.md). Send the anonymous summary with your report, never
the backup.
