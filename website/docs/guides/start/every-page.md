# Every page in Cuebot

This page is a map of the whole app. It lists every page, in the order of the left rail, and under each page its
sub-pages or tabs and its cards, in the order you see them. Every entry links to the guide that explains it. Use it
when you know what you want but not where it is.

!!! tip "Finding something fast"
    Press ++ctrl+k++ and type part of a page or card name, like `music` or `sign in`, then press ++enter++. Cuebot opens
    the page and the card. See [Finding your way around](finding-your-way.md#the-jump-box-ctrlk).

How to read this map:

- Each heading is a **section** of the left rail.
- A page with a star (\*) is behind **Show … more** under the page list in the
  [simple view](finding-your-way.md#the-simple-view), until you use it.
- **Sub-pages** are listed under the page name in the page list (six pages have them). **Tabs** are a strip of names
  on the page itself. [Finding your way around](finding-your-way.md) shows the difference in pictures.
- **Cards** are the folding boxes on a page. "(one per …)" means there is one card for each item you have.
- Some features were not yet tried with the real app or service. They have a small **Untested**, **Partly tested** or
  **Experimental** badge in the app. See [What's experimental](../help/experimental.md).

## Around every page

These are not pages, but they are always there. See [Finding your way around](finding-your-way.md).

- **Top bar**: **Cuebot** and its version; **by Tech Daddy Digital** (opens **Settings › About**); the **profile chip**
  (switch [profile](../platforms/profiles.md), or **Manage profiles…**); the jump box **Find a page or setting…
  Ctrl+K**; and a **connection chip** for each service you use.
- **Banners** above the page: a crash report, a backup that could not be restored, an update, a question from Cuebot
  (like switching your stream category) and a mod's change waiting for approval.
- **Status bar** at the bottom: connections ("2 of 3 connected"), "Actions N · Triggers N", how long Cuebot has been
  up, the problems count (click it to open **Home › Dashboard › Log**) and the clock.

![The Cuebot window: top bar, left rail, page list, page and status bar](../../assets/shots/start/home-dashboard.png)

## Home

- **Dashboard** ([The Dashboard](dashboard.md)): is everything ready, and what just happened.
    - Tiles **CONNECTED**, **RUNS TODAY**, **EVENTS TODAY**, **PROBLEMS**, and the button **Connect all**.
    - Card **Get ready for your first stream** (on a new profile).
    - Tabs **Events** | **Log**.
    - Cards **Ready to stream?**, **Pinned actions**.
    - Tabs **Runs** | **Connections**, and the link **Setup checklist**.
- **History** ([History](../actions/history.md)): every run, and every event that came in.
    - Tabs **Action history** | **Trigger viewer**.
- **Assistant** ([The setup assistant](../ai/assistant.md)): ask an AI to set Cuebot up for you.
    - Card **AI, model and approvals**, then the conversation.

<div class="grid" markdown>

![Home › Dashboard](../../assets/shots/start/home-dashboard.png)

![Home › Assistant](../../assets/shots/start/home-assistant.png)

![Home › History](../../assets/shots/actions/home-history.png)

</div>

## Connect

Everything Cuebot talks to: your platforms, OBS, your other apps and the services that send it tips and events.

- **Twitch** ([Twitch](../platforms/twitch.md)): your Twitch account, channel and settings.
    - Tab **Accounts**: cards **Broadcaster account**, **Sign in**, **Bot account (optional)**, **Send a test
      message**.
    - Tab **Channel**: cards **Stream info**, **Quick actions**.
    - Tab **Rewards**.
    - Tab **Power-ups**.
    - Tab **Polls & predictions** ([Polls and predictions](../chat/polls-and-predictions.md)): cards **Poll**,
      **Prediction**.
    - Tab **Moderation**: cards **User**, **Chat modes**, **Announcement**.
    - Tab **Settings**: cards **Permissions (scopes)**, **Polling**, **Watched channels**, **Sub counter**, **Event
      availability**.
- **YouTube** ([YouTube](../platforms/youtube.md)): cards **Connection**, **Accounts**, **Your own Google Cloud
  project**, **Polling and quota**, **Send a test message**.
- **Kick** ([Kick](../platforms/kick.md)): cards **Connection**, **Channel**, **Channel rewards**, **Ads**, **Kick app
  and sign-in**, **Events**, **Send a test message**.
- **Rumble** ([Rumble](../platforms/rumble.md)): cards **Connection**, **Send chat (optional)**, **Moderation**.
- **OBS & Stream Apps** ([Stream apps](../apps/index.md)): OBS, Streamlabs Desktop and other streaming apps. Sub-pages, in
  the order of the page list:
    - **OBS & Streamlabs Desktop** ([OBS Studio](../apps/obs.md), [Streamlabs
      Desktop](../apps/streamlabs-desktop.md)): **+ Connection** (for more than one OBS); cards **Connection**,
      **Controls** (when connected), **Scenes and sources**, **Audio** (when connected), **Streamlabs Desktop**.
    - **Meld & PolyPop**: cards **Meld Studio** ([Meld Studio](../apps/meld-studio.md)), **PolyPop**
      ([PolyPop](../apps/polypop.md)).
    - **T.I.T.S.** ([T.I.T.S.](../apps/tits.md)): cards **Connection**, **Items and triggers**.
    - **Lumia Stream** ([Lumia Stream](../apps/lumia-stream.md)): cards **Connection**, **Commands**.
    - **OBSBOT** ([OBSBOT](../apps/obsbot.md)).
    - **mtion** ([mtion studio](../apps/mtion-studio.md)).
    - **VTuber apps** ([VTuber apps](../apps/vtuber/index.md)): cards **veadotube (mini or full)**
      ([veadotube](../apps/vtuber/veadotube.md)), **PNGTuber Remix** ([PNGTuber
      Remix](../apps/vtuber/pngtuber-remix.md)), **RahiTuber** ([RahiTuber](../apps/vtuber/rahituber.md)), **VNyan**
      ([VNyan](../apps/vtuber/vnyan.md)), **VRChat (OSC)** ([VRChat](../apps/vtuber/vrchat.md)), **Warudo**
      ([Warudo](../apps/vtuber/warudo.md)), **nizima LIVE** ([nizima LIVE](../apps/vtuber/nizima-live.md)),
      **Animaze** ([Animaze](../apps/vtuber/animaze.md)), **VMC (VSeeFace, VMagicMirror and other 3D apps)**
      ([VMC](../apps/vtuber/vmc.md)).
- **Apps & devices** ([Lights, mixers and other apps](../apps/lights-and-mixers.md)): VTube Studio, lights, mixers,
  Discord and other apps. Sub-pages:
    - **Apps & services**: cards **VTube Studio** ([VTube Studio](../apps/vtuber/vtube-studio.md)), **Voicemod**
      ([Voicemod](../apps/voicemod.md)), **Pulsoid** ([Pulsoid](../services/pulsoid.md)), **HypeRate**
      ([HypeRate](../services/hyperate.md)), **StreamLoots** ([StreamLoots](../services/streamloots.md)), **Crowd
      Control** ([Crowd Control](../services/crowd-control.md)).
    - **Lights & cameras**: cards **Lights (Control Center)** ([Elgato lights](../apps/elgato-lights.md)), **Camera Hub
      (webcams)** and **Elgato Studio** ([Elgato cameras](../apps/elgato-cameras.md)).
    - **Wave Link** ([Wave Link](../apps/wave-link.md)): cards **Connection**, the channels, **Level meters** (when
      Wave Link is available).
    - **GoXLR** ([GoXLR](../apps/goxlr.md)): cards **Connection**, **Device**.
    - **Discord bot** ([Discord bot](../services/discord-bot.md)): cards **1. Create your bot**, **2. Extra switches
      (only if you need them)**, **3. Invite the bot and connect**, **Your bot's servers**, **Slash commands**.
- **Donations** ([Tips and donations](../services/tips-and-donations.md)): a **Services** list on the left with
  [Streamlabs](../services/streamlabs.md), [StreamElements](../services/streamelements.md),
  [TipeeeStream](../services/tipeeestream.md), [DonorDrive](../services/donordrive.md),
  [TreatStream](../services/treatstream.md) and [Pally.gg](../services/pally.md); the picked service's settings on the
  right; and the card **Last events**.
- **Webhooks** ([Webhooks](../services/webhooks.md)): events from web services.
    - Tab **Services**: one card per service ([Ko-fi](../services/ko-fi.md), [Patreon](../services/patreon.md),
      [Fourthwall](../services/fourthwall.md), [Shopify](../services/shopify.md), [Throne](../services/throne.md),
      [Buy Me a Coffee](../services/buy-me-a-coffee.md)),
      then **Ko-fi extras**, **Patreon extras**, **Fourthwall extras**, **Shopify extras**, **Custom webhooks**
      ([Custom webhooks](../services/custom-webhooks.md)), **Last events**.
    - Tab **Relay**: cards **The easy way: Cuebot's shared relay** (when available), **Or your own relay**, **Webhook
      URLs**, **Recent deliveries**.
- **Servers** \* ([Cuebot's servers](../developers/servers.md)): doors that let other programs talk to Cuebot. The button
  **Apply and restart servers**, then the cards:
    - **Network and security** (**Allow LAN connections…**, **Allow file:// pages and local overlay files**);
    - **WebSocket server (Streamer.bot API)** ([WebSocket API](../developers/websocket-api.md));
    - **Overlay server**;
    - **HTTP server** ([HTTP server](../developers/http-server.md));
    - **UDP server** ([UDP server](../developers/udp-server.md));
    - **Speaker.bot API** ([Speaker.bot API](../developers/speakerbot-api.md));
    - **Phone app and REST API** ([REST API](../developers/rest-api.md)), with **Pair a phone** and **Show pairing code** for the
      [phone app](../mods/phone-app.md);
    - **MCP server (AI assistants)** ([AI apps](../ai/ai-apps.md));
    - **Custom WebSocket servers**;
    - **WebSocket clients** ([WebSocket clients](../developers/websocket-clients.md));
    - **Remote instances** ([Linking two Cuebots](../developers/linking-two-cuebots.md)).

More than one persona? See [Profiles](../platforms/profiles.md).

<div class="grid" markdown>

![Connect › Twitch › Accounts](../../assets/shots/start/connect-twitch-accounts.png)

![Connect › YouTube](../../assets/shots/start/connect-youtube.png)

![Connect › Kick](../../assets/shots/start/connect-kick.png)

![Connect › Rumble](../../assets/shots/start/connect-rumble.png)

![Connect › OBS & Stream Apps › OBS & Streamlabs Desktop](../../assets/shots/start/connect-obs-stream-apps-obs-streamlabs-desktop.png)

![Connect › Apps & devices › Apps & services](../../assets/shots/start/connect-apps-devices-apps-services.png)

![Connect › Donations](../../assets/shots/start/connect-donations.png)

![Connect › Webhooks](../../assets/shots/start/connect-webhooks.png)

![Connect › Servers](../../assets/shots/start/connect-servers.png)

</div>

## Chat

Your chat, and everything Cuebot says in it.

- **Chat** ([The Chat page](../chat/chat-page.md), [Moderating your chat](../chat/moderation.md)): read and answer
  every platform's chat in one place, and moderate it.
    - The chat list, a platform filter and **Options** (Moderation, Banned accounts and bots, Display, Highlights,
      Quick actions, Emotes from 7TV, BTTV and FFZ, YouTube member emotes).
    - The send box, with two lists: where it goes, and who posts it (**Default**, **Broadcaster**, **Bot**).
    - Side tabs **Chatter** | **Mod log** (when you can moderate) | **Held** ("Held (3)", when a platform holds
      messages for review) | **Mod tools** (Shield Mode, Unban requests, Blocked terms) | **Activity** (only on a
      narrow window; otherwise the event list is beside the chat).
- **Chat Commands** ([Chat commands](../chat/commands.md)): chat commands like `!hello`.
    - The command list (**+**, templates, duplicate, delete) and the editor.
    - With no commands yet: **Make a chat command**, where you type the word and the answer. Below it are ready-made
      commands (**Use this**), **Blank command** and **Import from Streamer.bot…**.
- **Timers** ([Timers](../actions/timers.md)): run actions every few minutes, or on a schedule. **+ Timer**; no cards.
- **Quotes** ([Quotes](../chat/quotes.md)): quotes saved from your streams. Buttons **Import…**, **Replace all**,
  **Export JSON…**, **Export CSV…**, **Re-index**; no cards.
- **Users & Groups** ([Users and groups](../chat/users-and-groups.md)): viewers Cuebot has seen, and groups of them.
    - Tabs **Users** (with **Forget viewer…**, **Export data** and how long **YouTube viewers** are kept) | **Groups**.
- **Auto-moderation** ([Auto-moderation](../chat/auto-moderation.md)): rules that keep bad words, links and spam out, with strikes.
    - Tabs **Overview** (off, only watch or on, and **Try a message**) | **Rules** | **Strikes** | **Log**.
- **Mod portal** ([The mod portal](../mods/mod-portal.md)): let your mods help from their phone or browser.
    - Cards **Let your mods help from anywhere**, **Invite a mod**, **Mods**, **Recent changes by mods**, **Roles**.

<div class="grid" markdown>

![Chat › Chat Commands](../../assets/shots/start/chat-commands.png)

![Chat › Timers](../../assets/shots/actions/chat-timers.png)

![Chat › Chat](../../assets/shots/chat/chat-chat.png)

![Chat › Users & Groups](../../assets/shots/start/chat-users-groups.png)

![Chat › Mod portal](../../assets/shots/start/chat-mod-portal.png)

![Chat › Quotes](../../assets/shots/start/chat-quotes.png)

</div>

## Automation

"When this happens, do that."

- **Actions** ([How actions work](../actions/how-actions-work.md), [The action editor](../actions/action-editor.md),
  [The flowchart editor](../actions/flowchart.md)): make actions, the triggers that start them and the steps they do.
    - The action list (**+** new action, duplicate, delete, undo delete).
    - The **Triggers** column with **+ Add trigger**.
    - Tabs **Steps** | **Flowchart** (and **Triggers** on a window narrower than about 1280 pixels).
    - Buttons **Run**, **Test…** (++f5++) and **More** (with **Export to code…**, see
      [Export to code](../developers/export-to-code.md)).
- **Queues** \* ([Queues](../actions/queues.md)): waiting lines, so alerts play one at a time.
    - Tabs **Pending** | **History**.
- **Variables** \* ([Variables](../actions/variables.md)): see and change remembered values.
    - Tabs **Saved** | **Temporary** | **Users**.
- **Watchers** \* ([Watchers](../actions/watchers.md)): react to folders, files and programs.
    - Tabs **Folders** | **File tails** | **Processes**.
- **Scripting** \* ([Writing code](../developers/writing-code.md), [Python](../developers/python.md)): set up Python for
  code steps, and see the script functions.
    - Cards **Python runtime**, **Python packages**, **Output**, **Script API**.

<div class="grid" markdown>

![Automation › Actions](../../assets/shots/start/automation-actions.png)

![Automation › Queues](../../assets/shots/start/automation-queues.png)

![Automation › Variables](../../assets/shots/actions/automation-variables.png)

![Automation › Watchers](../../assets/shots/actions/automation-watchers.png)

![Automation › Scripting](../../assets/shots/start/automation-scripting.png)

</div>

## On stream

What your viewers see.

- **Overlays & Widgets** ([Overlays](../overlays/overlays.md), [Alerts](../overlays/alerts.md),
  [Widgets](../overlays/widgets/index.md), [The overlay designer](../overlays/overlay-designer.md)): overlays for OBS
  browser sources. No cards.
    - Buttons at the top: **Start overlay server** (when it is off), **Import from StreamElements…**, **Import
      package…**, **Browse gallery…**, **Share yours…**.
    - **Alerts**: **Pause alerts**, **Skip alert**, **Mute alerts**.
    - **Chat poll and prediction (every platform)** (folds open).
    - For each overlay: **Copy link**, **New link**, **Design…**, **Add Cuebot widget**, **Add widget…**, **Share**,
      **Delete**.
- **Subathon & Goals** ([Subathon timers](../services/subathon-timers.md), [Goals](../services/goals.md)): subathon
  timers that events add time to, and points goals with steps.
    - Tabs **Timers** | **Goals** | **History**.
- **Top Spenders** ([Top spenders](../chat/top-spenders.md)): who spent the most this stream, day, week, month, year,
  all time, or between dates you choose. Parts **Currency**, **What things are worth (US dollars)**, **Counting**; no cards.
- **Credits** ([Credits](../chat/credits.md)): end-of-stream credits. Parts **Collecting** and **Overlay JSON**; no
  cards.
- **Game categories** ([Game categories](../platforms/game-categories.md)): switch your stream category to the game
  you play.
    - Cards **Game detection**, **Switch the stream category**, **Try it**.
- **Totals & Corrections** \* ([Stream data](../chat/stream-data.md)): the events and totals behind labels, goal bars and event
  lists. Parts **When this stream's totals reset**, **Change a total by hand**, **Backup**; no cards.

<div class="grid" markdown>

![On stream › Credits](../../assets/shots/start/on-stream-credits.png)

![On stream › Top Spenders](../../assets/shots/overlays/on-stream-top-spenders.png)

![On stream › Subathon & Goals](../../assets/shots/services/on-stream-subathon-goals.png)

![On stream › Game categories](../../assets/shots/platforms/on-stream-game-categories.png)

![On stream › Overlays & Widgets](../../assets/shots/overlays/on-stream-overlays-widgets.png)

</div>

## Audio

What your viewers hear, and Cuebot listening to you.

- **Text to Speech** ([Text-to-speech](../sound/text-to-speech.md), [Reading chat aloud](../sound/reading-chat-aloud.md)):
  voices, reading chat and events aloud, the queue and filters.
    - Sub-page **Overview**: inner tabs **Queue** | **Spoken**; cards **Behaviour**, **Output and routing**.
    - Sub-page **Engines**: one card per voice engine, first the ones on your computer (Windows voices, eSpeak NG,
      Piper, Kokoro, Kitten, Matcha, VoxCPM2), then the cloud ones (Microsoft Azure, Amazon Polly, Google
      Cloud, IBM Watson, Acapela Cloud, CereProc, ElevenLabs, OpenAI, TTS Monster, UberDuck).
    - Sub-page **Voice aliases**.
    - Sub-page **Users**.
    - Sub-page **Chat & commands**: cards **Read chat aloud**, **The !tts command**, **Speaking commands**,
      **Moderation**.
    - Sub-page **Filters**: cards **Which profile applies**, **Replacements**, **Voice ignore profiles**.
    - Sub-page **Events**: cards **Speak events**, **Variables**.
    - Sub-page **VoiceGate & queue**: cards **VoiceGate**, **Queue**.
- **Music** ([Now playing](../sound/now-playing.md), [Spotify](../sound/spotify.md), [Song
  requests](../sound/song-requests.md)): the song you play now, and Spotify song requests.
    - Cards **Now playing**, **Show it in OBS**, **Spotify song requests**.
- **Media Requests** ([Media requests](../sound/media-requests.md)): YouTube videos viewers ask for in chat.
    - Cards **Now playing**, **Queue**, **Settings**.
- **Voice Control** ([Voice control](../sound/voice-control.md)): say "Hey Cuebot" and ask, or say a phrase of
  your own.
    - Tabs **Wake word** (cards **Wake word**, **Questions and answers**, **What it can do already**, **Try it**) |
      **Commands** | **Settings** (cards **Listening**, **Recognition engine**, and **Whisper model** when the
      engine is Whisper) | **Log**.

<div class="grid" markdown>

![Audio › Text to Speech › Overview](../../assets/shots/sound/audio-text-to-speech-overview.png)

![Audio › Text to Speech › Engines, with the sub-pages listed under Text to Speech](../../assets/shots/sound/audio-text-to-speech-engines.png)

![Audio › Media Requests](../../assets/shots/sound/audio-media-requests.png)

![Audio › Music](../../assets/shots/sound/audio-music.png)

![Audio › Voice Control](../../assets/shots/sound/audio-voice-control.png)

</div>

## Community

Points, games and prizes for your viewers.

- **Points** ([Points](../chat/points.md)): your channel money.
    - Cards **Names and symbol**, **Earning**, **Multipliers**.
- **Games & Commands** ([Games and commands](../chat/games-and-commands.md), [Linked
  accounts](../chat/identity-links.md)): `!points`, leaderboards, linking accounts and points games in every chat.
    - Sub-pages **Commands** | **Games** | **Linked accounts**.
    - One card per points command or game; **Games** also has the card **Rules**.
- **Giveaways & Store** ([Giveaways](../chat/giveaways.md), [The store](../chat/store.md)): giveaways, and a store
  where viewers spend points.
    - Cards **Giveaway**, **Store**.

<div class="grid" markdown>

![Community › Points](../../assets/shots/start/community-points.png)

![Community › Games & Commands › Commands](../../assets/shots/start/community-games-commands-commands.png)

![Community › Giveaways & Store](../../assets/shots/start/community-giveaways-store.png)

</div>

## Buttons

Buttons, keys and knobs that run your actions.

- **Phone & Web Decks** ([Decks](../apps/decks.md)): pages of buttons for your phone, tablet or an OBS dock. **+ Deck**, then the
  deck editor with its pages and buttons; no cards.
- **Stream Deck** ([Stream Deck](../apps/stream-deck.md), [StreamController](../apps/streamcontroller.md)): Elgato
  Stream Deck keys, through the plugin or straight over USB.
    - Cards **Direct USB (no Stream Deck app)**, **Set up**, **Connected Stream Deck apps**.
- **Hotkeys** ([Hotkeys](../actions/hotkeys.md)): keyboard shortcuts that run actions.
    - **+ Hotkey**, **+ Group**, the list.
    - Section **Desktop**: **Notifications appear** (Auto, In-app, System) and **Watch the clipboard ('Clipboard
      changed' trigger)**.
- **MIDI & Controllers** ([MIDI](../apps/midi.md), [Game controllers](../apps/game-controllers.md)): MIDI devices and game
  controllers.
    - Sub-page **MIDI**: cards **New device settings**, **MIDI In**, the events card (its title changes with the
      device you picked), **MIDI Out**, **Incoming messages**.
    - Sub-page **Game controllers**: cards **Status**, **Learn an input**, **Connected controllers**.

<div class="grid" markdown>

![Buttons › Hotkeys](../../assets/shots/actions/buttons-hotkeys.png)

![Buttons › Phone & Web Decks](../../assets/shots/apps/buttons-phone-web-decks.png)

![Buttons › Stream Deck](../../assets/shots/apps/buttons-stream-deck.png)

![Buttons › MIDI & Controllers › MIDI](../../assets/shots/devices/buttons-midi-controllers-midi.png)

</div>

## Settings (at the bottom of the rail)

- **Settings**: Cuebot itself. Sub-pages:
    - **General**: cards **Window and tray** (**Show an icon in the system tray**, what its menu shows, **Closing the window keeps Cuebot
      running in the tray**, **Start minimized**) and **Appearance** (**Theme**, **Zoom**, **Compact layout**). See
      [Make Cuebot bigger or smaller](finding-your-way.md#make-cuebot-bigger-or-smaller) and
      [Linux](../help/linux.md) for the tray.
    - **Profiles** ([Profiles](../platforms/profiles.md)): cards **Your profiles**, **New profile**.
    - **Audio & text**: card **Audio** shows the sound **Backend** and the **Output devices** (speakers) and **Input
      devices** (microphones) Cuebot finds, with **Refresh**; sound and speech steps pick a speaker by these names.
      Card **Text formatting**: **Culture** sets how numbers, money and dates are written, like `1,000.5` or
      `1.000,5`.
    - **Backups** ([Backups](../help/backups.md)): automatic backups, **Back up now**, **Open folder**, **Restore...**
      and the list. No cards.
    - **Google Drive** ([Backups on Google Drive](../help/google-drive-backups.md)): **Sign in with Google**, the
      advanced own-project settings, **Upload now**, **Refresh**, **Restore...** and the list. No cards.
    - **About**: cards **About Cuebot** (version, data folder with **Open**, display backend, runtime, system, licence;
      see [Your data](../help/your-data.md)), **Startup switches** (see [Command-line
      options](../help/command-line-options.md)), **Keyboard shortcuts** (see [Keyboard
      shortcuts](finding-your-way.md#keyboard-shortcuts)).
- **Import / Export** ([Moving from Streamer.bot](moving-from-streamer-bot.md)): bring in your Streamer.bot folder, a
  Streamer.bot or Cuebot code, share your own, or import a backup of [another bot](moving-from-mix-it-up.md).
    - Tabs **Import** | **Export** | **Import from another bot**.
- **Support** ([Troubleshooting](../help/troubleshooting.md), [Updating Cuebot](updating.md)): report a problem, and
  check for updates. ++f1++ opens it.
    - Tab **Report a problem**: cards **What went wrong?**, **Include**, **Preview (exactly what will be sent)**.
    - Tab **Updates** (no cards).

<div class="grid" markdown>

![Settings › Settings › General, with the sub-pages listed under Settings](../../assets/shots/start/settings-settings-general.png)

![Settings › Import / Export](../../assets/shots/start/settings-import-export.png)

![Settings › Support](../../assets/shots/help/settings-support.png)

</div>

## On your phone

The phone app, **Cuebot Companion** (Android, iPhone and iPad), is not a page in Cuebot, but it shows a lot of the same
things. Its side menu (tap ☰) has:

- **Deck**: your deck buttons;
- **Dashboard**: connections, pinned actions, subathon timers, goals and top spenders;
- **Chat**: chat from every platform, with the latest events;
- **Mods**: changes your mods ask you to approve, and the mod portals you help with;
- **Settings**.

Pair it on **Connect › Servers**: open the **Phone app and REST API** card, then click **Show pairing code**. See [The phone
app](../mods/phone-app.md).

<div class="grid" markdown>

![The phone app's Deck](../../assets/phone/android-deck.png)

![The phone app's Dashboard](../../assets/phone/android-dashboard.png)

</div>
