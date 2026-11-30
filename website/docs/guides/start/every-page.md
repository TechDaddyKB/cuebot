# Every page in Cuebot

This page is a map. It lists every page in Cuebot, in the order of the left rail, with one line about each and a link
to the guide that explains it. Each heading is the title of a rail section; the short name under its rail icon is in
brackets.

!!! tip "Finding a page fast"
    Press ++ctrl+k++ and type part of a page name, like `music`, then press ++enter++.

## Home

| Page | What it is for | Guide |
| --- | --- | --- |
| **Dashboard** | The setup checklist, live readiness, pinned actions, and what just happened. Tabs: **Events**, **Log**, **Runs** and **Connections**. The **Log** tab shows warnings, like a missing Twitch permission. | [The Dashboard](dashboard.md) |
| **Assistant** | Ask an AI to set Cuebot up for you. | [The setup assistant](../ai/assistant.md) |

<div class="grid" markdown>

![Dashboard](../../assets/screens/page-dashboard.png)

![Assistant](../../assets/screens/page-assistant.png)

</div>

## Automation

| Page | What it is for | Guide |
| --- | --- | --- |
| **Actions** | Make actions: the triggers that start them and the steps they do. Tabs **Sub-actions** and **Flowchart**; on a narrow window the triggers get a **Triggers** tab too. **Export to code** turns an action into one C# or Python script. | [How actions work](../actions/how-actions-work.md), [The flowchart editor](../actions/flowchart.md), [Export to code](../developers/export-to-code.md) |
| **Commands** | Chat commands like `!hello`. | [Chat commands](../chat/commands.md) |
| **Timers** | Run actions every few minutes, or on a schedule. | [Timers](../actions/timers.md) |
| **Queues** | Waiting lines, so alerts play one at a time. Tabs **Pending** and **History**. | [Queues](../actions/queues.md) |
| **Variables** | See and change remembered values. Tabs **Persisted**, **Temporary** and **Users**. | [Variables](../actions/variables.md#seeing-and-changing-them) |
| **Watchers** | React to folders, files and programs. Tabs **Folders**, **File tails** and **Processes**. | [Watchers](../actions/watchers.md) |
| **Hotkeys** | Keyboard shortcuts that run actions, and **Desktop**: where notifications appear, and watching the clipboard for the **Clipboard changed** trigger. | [Hotkeys](../actions/hotkeys.md) |
| **Scripting** | Set up Python for code steps, and see the script functions. | [Writing code](../developers/writing-code.md), [Python](../developers/python.md) |

<div class="grid" markdown>

![Actions](../../assets/screens/page-actions.png)

![Commands](../../assets/screens/page-commands.png)

![Timers](../../assets/screens/page-timers.png)

![Queues](../../assets/screens/page-queues.png)

![Variables](../../assets/screens/page-variables.png)

![Watchers](../../assets/screens/page-watchers.png)

![Hotkeys](../../assets/screens/page-hotkeys.png)

![Scripting](../../assets/screens/page-scripting.png)

</div>

## Chat & Events (Chat)

| Page | What it is for | Guide |
| --- | --- | --- |
| **Chat** | Read and answer every platform's chat in one place, and moderate. Tabs **Chatter**, **Mod log** and **Activity**. | [Chat in one place](#the-chat-page), [Moderating your chat](../chat/moderation.md) |
| **History** | Every run, and every event that came in. Tabs **Action history** and **Trigger viewer**. | [History](../actions/history.md) |
| **Users & Groups** | Viewers Cuebot has seen, and groups of them. Tabs **Users** and **Groups**. | [Users & Groups](../chat/users-and-groups.md) |
| **Mod portal** | Invite mods and choose what they may do from their phone or browser. | [The mod portal](../mods/mod-portal.md) |
| **Points** | Your channel money. | [Points](../chat/points.md) |
| **Giveaways & Store** | Giveaways, and a store where viewers spend points. | [Giveaways](../chat/giveaways.md), [The store](../chat/store.md) |
| **Quotes** | Quotes saved from your streams. | [Quotes](../chat/quotes.md) |
| **Credits** | End-of-stream credits. | [Credits](../chat/credits.md) |
| **Top Spenders** | Who spent the most money this stream, today, this week, month, year or all time. | [Top spenders](../chat/top-spenders.md) |
| **Stream Data** | The events and totals behind labels, goal bars and event lists: fix or remove events, clear test events, set totals by hand. | [Stream data](../chat/stream-data.md) |
| **Subathon & Goals** | Subathon timers that events add time to, and points goals with steps. Tabs **Timers** and **Goals**. | [Subathon timers](../services/subathon-timers.md), [Goals](../services/goals.md) |

<div class="grid" markdown>

![Chat](../../assets/screens/page-chat.png)

![History](../../assets/screens/page-history.png)

![Users & Groups](../../assets/screens/page-users-groups.png)

![Mod portal](../../assets/screens/page-mod-portal.png)

![Points](../../assets/screens/page-points.png)

![Giveaways & Store](../../assets/screens/page-giveaways-store.png)

![Quotes](../../assets/screens/page-quotes.png)

![Credits](../../assets/screens/page-credits.png)

![Top Spenders](../../assets/screens/page-top-spenders.png)

![Stream Data](../../assets/screens/page-stream-data.png)

![Subathon & Goals](../../assets/screens/page-subathon-goals.png)

</div>

## Audio

| Page | What it is for | Guide |
| --- | --- | --- |
| **Speech** | Text-to-speech: voices, reading chat and events aloud, the queue and filters. Tabs **Overview**, **Engines**, **Voice aliases**, **Users**, **Chat & commands**, **Filters**, **Events** and **VoiceGate & queue**. | [Text-to-speech](../sound/text-to-speech.md), [Reading chat aloud](../sound/reading-chat-aloud.md) |
| **Media Requests** | YouTube videos viewers ask for in chat, played on your overlay. | [Media requests](../sound/media-requests.md) |
| **Music** | The song you are playing, and Spotify song requests. | [Now playing](../sound/now-playing.md), [Spotify](../sound/spotify.md), [Song requests](../sound/song-requests.md) |
| **Voice Control** | Say a phrase, and Cuebot runs an action. Tabs **Commands**, **Settings** and **Log**. | [Voice control](../sound/voice-control.md) |

<div class="grid" markdown>

![Speech](../../assets/screens/page-speech.png)

![Media Requests](../../assets/screens/page-media-requests.png)

![Music](../../assets/screens/page-music.png)

![Voice Control](../../assets/screens/page-voice-control.png)

</div>

## Decks & Input (Input)

| Page | What it is for | Guide |
| --- | --- | --- |
| **Decks** | Pages of buttons for your phone, tablet or an OBS dock. The phone app shows them too. | [Decks](../apps/decks.md), [The phone app](../mods/phone-app.md) |
| **Stream Deck** | Elgato Stream Deck, with the Stream Deck app or straight over USB. | [Stream Deck](../apps/stream-deck.md) |
| **Input** | MIDI controllers and game controllers. Tabs **MIDI** and **Game controllers**. | [MIDI](../apps/midi.md), [Game controllers](../apps/game-controllers.md) |

<div class="grid" markdown>

![Decks](../../assets/screens/page-decks.png)

![Stream Deck](../../assets/screens/page-stream-deck.png)

![Input](../../assets/screens/page-input.png)

</div>

## Platforms

| Page | What it is for | Guide |
| --- | --- | --- |
| **Twitch** | Sign in, your channel, rewards, polls and moderation. Tabs **Accounts**, **Channel**, **Rewards**, **Polls & predictions**, **Moderation** and **Settings**. | [Twitch](../platforms/twitch.md) |
| **YouTube** | Sign in, your current broadcast and chat. | [YouTube](../platforms/youtube.md) |
| **Kick** | Sign in, your channel and rewards. | [Kick](../platforms/kick.md) |
| **Rumble** | Your Rumble channel and chat. | [Rumble](../platforms/rumble.md) |

<div class="grid" markdown>

![Twitch](../../assets/screens/page-twitch.png)

![YouTube](../../assets/screens/page-youtube.png)

![Kick](../../assets/screens/page-kick.png)

![Rumble](../../assets/screens/page-rumble.png)

</div>

## Overlays & Widgets (Overlays)

| Page | What it is for | Guide |
| --- | --- | --- |
| **Overlays & Widgets** | Overlays for OBS, with widgets, alerts, the designer and the community gallery. | [Overlays](../overlays/overlays.md), [Alerts](../overlays/alerts.md) |

<div class="grid" markdown>

![Overlays & Widgets](../../assets/screens/page-overlays-widgets.png)

</div>

## Integrations (Apps)

| Page | What it is for | Guide |
| --- | --- | --- |
| **Stream apps** | OBS, Streamlabs Desktop and other stream apps. Tabs **OBS & Streamlabs Desktop**, **Meld & PolyPop**, **T.I.T.S.**, **Lumia Stream**, **OBSBOT**, **mtion**, **VTuber apps** and **StreamFog**. | [OBS Studio](../apps/obs.md), [Other stream apps](../apps/other-stream-apps.md) (each app has its own page there), [VTuber apps](../apps/vtuber/index.md) |
| **Apps & devices** | Lights, mixers, apps and your Discord bot. Tabs **Apps & services**, **Lights & cameras**, **Wave Link**, **GoXLR** and **Discord bot**. | [Lights, mixers and other apps](../apps/lights-and-mixers.md) (each device has its own page there), [Discord bot](../services/discord-bot.md) |
| **Donations** | Tips and charity services. | [Tips and donations](../services/tips-and-donations.md) |
| **Webhooks** | Events from web services, through your relay. Tabs **Services** and **Relay**. | [Webhooks](../services/webhooks.md) |
| **Servers** | Doors that let other programs talk to Cuebot. **Pair a phone** connects the phone app. | [Cuebot's servers](../developers/servers.md), [The phone app](../mods/phone-app.md) |

<div class="grid" markdown>

![Stream apps](../../assets/screens/page-stream-apps.png)

![Apps & devices](../../assets/screens/page-apps-devices.png)

![Donations](../../assets/screens/page-donations.png)

![Webhooks](../../assets/screens/page-webhooks.png)

![Servers](../../assets/screens/page-servers.png)

</div>

## Settings (at the bottom)

| Page | What it is for | Guide |
| --- | --- | --- |
| **Settings** | Tabs **General** (tray, theme, zoom, compact layout), **Profiles** (your personas), **Audio & text** (sound devices, number and date format), **Backups**, **Google Drive** and **About** (version, data folder, startup switches and keyboard shortcuts). | [Profiles](../platforms/profiles.md), [Backups](../help/backups.md), [Google Drive backups](../help/google-drive-backups.md), [Your data](../help/your-data.md), [Settings](#the-settings-page) |
| **Import / Export** | Bring in Streamer.bot actions, see what they need (scenes, files, voices) and pick yours, or share your own. Tabs **Import** and **Export**. | [Moving from Streamer.bot](moving-from-streamer-bot.md) |
| **Support** | Report a problem, and check for updates. Tabs **Report a problem** and **Updates**. | [Asking for help](../help/troubleshooting.md#asking-for-help), [Updating Cuebot](updating.md) |

<div class="grid" markdown>

![Settings](../../assets/screens/page-settings.png)

![Import / Export](../../assets/screens/page-import-export.png)

![Support](../../assets/screens/page-support.png)

</div>

## The Chat page

**Chat > Chat** shows the chat of every platform you are signed in to, in one list.

1. Type in the box at the bottom and press ++enter++ (or click **Send**) to write in chat. The first list next to it
   picks where it goes: one platform, or all connected ones. The second picks who posts it: **Default**,
   **Broadcaster**, or **Bot** when a bot account is signed in.
2. Click a message to see what you can do with it: **Reply**, **Delete message**, **Timeout 1 min**, **Timeout 10
   min**, ban the person (click once, then again to confirm), **Unban** and **Warn**. Buttons above the chat clear it
   or switch chat modes. See [Moderating your chat](../chat/moderation.md).
3. In the send box, type `:` for emotes, or `/help` for the slash commands.
4. The chat options let you show emotes as pictures (also from 7TV, BTTV and FFZ), show pronouns, colour messages
   that mention your name or come from first-time chatters, and add **quick action** buttons that run an action.
5. The **Activity** list (a tab when the window is narrow) shows follows, subs, raids, tips and other events. The
   **Mod log** tab lists bans, timeouts, deletions and warnings, also the ones your mods made on the platforms'
   websites.

Want the chat inside OBS? The [HTTP server](../developers/http-server.md) gives you a chat dock and an event dock.

## Make Cuebot bigger or smaller

Press ++ctrl+equal++ to zoom in, ++ctrl+minus++ to zoom out and ++ctrl+0++ to go back to 100%. The zoom runs from 80%
to 200%, covers the whole app with its menus and pop-ups, and is remembered. You can also set it under **Settings >
General > Appearance**, with buttons for 90, 100, 125, 150 and 200%.

If the window is too small for the zoom you picked, it gets scroll bars instead of squeezing the page. In the
Commands list, ++ctrl+minus++ keeps its own job (collapse all groups), so click somewhere else first.

**Compact layout**, in the same place, makes rows, cards and buttons tighter so more fits on screen, at the same text
size. The text in Chat has its own size: see **Chat text size** in [Chat options](../chat/index.md).

## The Settings page

- **General**: **Show an icon in the system tray** (ticked at first) keeps Cuebot next to the clock. **Closing the window keeps
  Cuebot running in the tray** hides it instead of closing it. **Start minimized** starts it hidden. **Theme** picks
  light, dark (the first choice), or **System** (the same as your computer). **Zoom** and **Compact layout** are
  explained in [Make Cuebot bigger or smaller](#make-cuebot-bigger-or-smaller).
- **Profiles**: your personas, each with its own accounts, mods and everything else. Make, rename, recolour, switch
  and delete them here. See [More than one persona (profiles)](../platforms/profiles.md).
- **Audio & text**: pick the **Output devices** (speakers) and **Input devices** (microphones) Cuebot may use. **Culture**
  sets how numbers and dates look, like `1,000.5` or `1.000,5`.
- **Backups** and **Google Drive**: see [Backups](../help/backups.md) and [Backups on Google Drive](../help/google-drive-backups.md).
- **About**: your Cuebot version and where your data folder is. **Open** opens the data folder. It also lists the
  startup switches (see [Command-line options](../help/command-line-options.md)) and every keyboard shortcut.

![Settings > About](../../assets/screens/settings-about.png)

## On your phone

The phone app, **Cuebot Companion**, is not a page in Cuebot, but it shows a lot of the same things. It has five
sections, in a side menu (tap ☰): **Deck** (your deck buttons), **Dashboard** (connections, quick actions, subathon
timers, goals and top spenders), **Chat** (chat from every platform, with the latest events next to it), **Mods**
(changes your mods ask you to approve, and the mod portals you help with) and **Settings**. Pair it on **Apps >
Servers**, under **Pair a phone**. See [The phone app](../mods/phone-app.md).

<div class="grid" markdown>

![The phone app's Deck tab](../../assets/phone/android-deck.png)

![The phone app's Dashboard tab](../../assets/phone/android-dashboard.png)

</div>
