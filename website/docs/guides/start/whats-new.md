# What's new

What changed in each version of Cuebot, newest first. Each line links to the guide that explains it.

To get the newest version, see [Updating Cuebot](updating.md). For every place to download Cuebot and the phone app, see
[Where to get Cuebot](get-cuebot.md).

## 1.2.1

Bring your whole setup from another bot, find your way more easily, and use phone apps made for every screen. Everything you made
keeps working, and nothing was taken out. Update Cuebot, and update the phone app from Google Play or the App Store.

- **YouTube viewers are kept longer.** Viewers with points, notes or other saved values used to be erased 30 days after you last saw them. Cuebot now checks them with YouTube about once a month and keeps them for up to 12 months. You can shorten this or switch it off. See [YouTube viewers who stay away](../chat/users-and-groups.md#youtube-viewers-who-stay-away).

- **Bring everything from Streamer.bot.** Choose your Streamer.bot folder, or one of its backup zips. Besides actions, commands and timers, Cuebot now brings what Streamer.bot's export leaves out, like viewers, counters and settings. You see it all first, and a list tells you what is still to do. See [Moving from Streamer.bot](moving-from-streamer-bot.md#bring-everything-across).
- **Fixed: Streamer.bot commands for YouTube chat** came in for every chat, with a warning. They now listen to the chat they had in Streamer.bot. See [Moving from Streamer.bot](moving-from-streamer-bot.md).
- **Fixed: more of a Streamer.bot import works straight away.** Commands for moderators, VIPs or subscribers work for them. An action goes on after a step that fails, as it does in Streamer.bot. A chat message set to fall back to your own account does so while no bot account is signed in. To fix actions and commands you imported before, import again and choose **Overwrite all**, then switch them on again. See [Moving from Streamer.bot](moving-from-streamer-bot.md).
- **A menu in the order you need it.** **Connect** has your platforms, OBS and your other apps. **Chat** has commands and reminders. **On stream** is what viewers see, **Audio** is what they hear. Looking for a page by its old name? Type it in the box at the top (++ctrl+k++): it still finds it. See [Finding your way around](finding-your-way.md#the-left-rail).
- **A simple view.** A new Cuebot shows only what most streamers need. **Show … more** and the box **Show everything** bring the rest. Did you use Cuebot already? Then you go on seeing everything, until you untick that box. See [The simple view](finding-your-way.md#the-simple-view).
- **Make an action from nothing.** A new action asks when it should run and what it should do, with the common choices one click away. This works on the **Flowchart** too, which now has its own **Add trigger** and **Add step** buttons and shows the settings of the box you click. See [Start from nothing](../actions/action-editor.md#start-from-nothing).
- **Your first command, reminder and overlay in one step.** **Chat Commands**, **Timers** and **Overlays & Widgets** ask only what they need: the word and the answer, the reminder, or what you want on your stream.
- **Import reports** now follow changes to your choices, including when you keep your own edits. Repeated quote numbers no longer cause the first quote to be skipped.
- **Moving from another bot?** Bring over [moderation rules and strikes](../chat/auto-moderation.md#bringing-rules-over-from-another-bot), [chat games](../chat/chat-games.md#bringing-games-over-from-another-bot) and [personal welcomes](../chat/users-and-groups.md#personal-welcomes). New rules only watch. Games and actions start off. Check **Not brought over** under each item for options that stay in the backup. The report also explains how duplicate viewer balances and strikes are counted.
- **[Chat games](../chat/chat-games.md)** let viewers play Spin, Slots, Duel, Steal and Heist for fictional channel points. You choose which games to add.
- **[Read imported widget code](../overlays/widget-editor.md#approve-imported-code)** before it runs. If the code changes, Cuebot asks again.
- **[Carried on](../actions/history.md#the-steps-of-a-run)** in History tells you when an imported step missed a viewer, file or program and later steps still ran. You can turn this off in the step’s settings.
- **[Viewer queue](../chat/viewer-queue.md)**: viewers type `!join` to play with you, and you pick who is next. Show the line on stream with the new widget. If you charge points, viewers who cannot get a place get their points back.
- **[Prize wheels](../overlays/overlays.md#prize-wheel)** let viewers spin for a prize on your overlay. Set the chances, try a test spin and choose what happens when the wheel stops.
- **Change an overlay in an action.** Show or hide layers, change their content or play something once. See [Overlay steps](../overlays/overlays.md#change-an-overlay-from-an-action).
- **Timer groups** take turns posting reminders and running actions on a shared clock. See [Timer groups](../actions/timers.md#take-turns-with-a-timer-group).
- **Read chat aloud** is a switch at the top of **Text to Speech**.
- **Connect a Stream Deck with one click.** Click **Connect** in the plugin and **Allow** in Cuebot. No more copying a token. See [Connect the plugin](../apps/stream-deck.md#step-3-connect-the-plugin-to-cuebot).
- **[Buy Me a Coffee](../services/buy-me-a-coffee.md)** joins Ko-fi and the other webhook services: donations, shop orders, commissions, wishlist payments and memberships can start your actions, alerts and timers.
- **PolyPop starts with the plugin's own port,** `38031`, so there is nothing to change. A port you already saved stays. See [PolyPop](../apps/polypop.md).
- **Recent deliveries say why.** The list on the webhooks' **Relay** tab now shows the reason when a message was refused or skipped. It no longer shows the Throne URL token. Patreon's own **Send test** now counts as a test, not as money.
- **Fixed: text from a Speak step kept talking.** **Stop user's speech** now also stops texts from actions that viewer started. A ban, a timeout or a deleted message stops them too, when they repeat what the viewer wrote.
- **Fixed: a new Stream Deck plugin was not installed over the old one.** The Stream Deck app skipped it because both had the same version number. The plugin now has Cuebot's version.
- **Fixed: screen readers** read program names for the rows of some lists. They now read the words in the row.
- **Fixed: eSpeak NG left out the last character** of a text without a full stop at the end: "It costs 25" was read as "It costs two".
- **Fixed: Now Playing** did not start on Windows.
- **Fixed: Kokoro voices** could not be downloaded any more, because the voice package changed. See [free voices on your computer](../sound/text-to-speech.md#the-voice-library-free-voices-on-your-computer).
- **Fixed: the Stream Deck plugin lost a pasted API token** when you clicked another key right after pasting. It is now saved at once.
- **Cards you need first are open.** A sign-in card is open until you are signed in, and folds away after that.
- **Plainer words.** "Live readiness" is now **Ready to stream?**, sub-actions are called **steps**, "Input" is **MIDI & Controllers**, "Stream Data" is **Totals & Corrections**.
- **A short tray menu.** The menu of the tray icon no longer lists every app and service. Want to see what is connected, or what you set up that is not? Tick it on **Settings › Settings › General**, card **Window and tray**. See [The tray icon](../help/linux.md#the-tray-icon).
- **[Importing viewers](../chat/users-and-groups.md#importing-viewers).** Bring over points, ranks, watch time, quotes and private notes. Each balance goes to one account. [Restoring a backup](../help/backups.md) clears the private copy used to undo the last import.
- **Extra rules for chat commands.** Charge points, share a wait, check words or let several viewers start an action together. See [Extra rules](../chat/commands.md#extra-rules).
- **Top spenders for the dates you choose.** Pick **Since date** or **Date range** and a calendar opens, on the computer and in the phone apps. See [Choose the dates yourself](../chat/top-spenders.md#choose-the-dates-yourself).
- **Watch time and regulars.** Turn on watch time to give regulars their own commands, extra points or a points multiplier.
  The viewer list scrolls sideways in small windows. See [Watch time and regulars](../chat/users-and-groups.md#watch-time-and-regulars).
- **Your own notes about viewers.** Click a viewer on **Users & Groups** and write a title or a private note. See [Notes about a viewer](../chat/users-and-groups.md#notes-about-a-viewer).
- **Auto-moderation.** Rules for bad words, links, capitals, spam and more, with strikes that bring a warning, a timeout or an
  action. It is off until you turn it on, and it only watches first. Imported steps that change moderation need your approval.
  See [Auto-moderation](../chat/auto-moderation.md).
- **Points are saved during busy streams too.** Changes to points and viewer variables reach the disk within about five seconds, even when
  chat never goes quiet, and Cuebot no longer pauses them while it saves.
- **Reminders stay quiet in an empty chat.** Cuebot's own posts counted as chat, so a reminder could go on posting with nobody
  there. Now someone else must have written since the last one.
- **No more overlapping parts.** Pages keep their margins, and text no longer runs over buttons in a small window.
- **Carry on after a failed step.** Later steps can still run after a failure. History marks the run and any action waiting for it as failed. It is a tick box in the **More** menu, and off until you tick it. See [When a step fails](../actions/logic-and-branches.md#when-a-step-fails).
- **Counters with extras.** A saved variable can start at 0 each time Cuebot starts, or be kept in a text file for OBS after you approve the path on this computer. See [A counter that starts over, or shows in a file](../actions/variables.md#a-counter-that-starts-over-or-shows-in-a-file).
- **Get last quote.** A new step gives the quote with the highest number. See [Quotes](../chat/quotes.md#triggers-and-sub-actions).
- **More for the Run action step.** Pass your own values or words to the other action, check the rules of its command first, skip it when it is switched off, or let it wait in its own queue. See [Logic and branches](../actions/logic-and-branches.md).
- **A lock for actions from others.** An action can wait until you have read its risky steps and approved it. See [Locked: approve an imported action](../actions/action-editor.md#locked-approve-an-imported-action).
- **Send and pin a Twitch message.** Imported commands can send a message as the broadcaster and pin it for 20 minutes. If Twitch cannot pin it, nothing is sent. **Send chat message** can also save the message id for later steps. See [Twitch sub-actions](../../reference/sub-actions/twitch.md#send-and-pin-chat-message).
- **More counters can move from another bot.** Counters with decimals, counters that start over and counters written to a text file keep doing that. You allow each text file first. See [A counter that starts over, or shows in a file](../actions/variables.md#a-counter-that-starts-over-or-shows-in-a-file).
- **Stop everything with one step.** **Cancel running actions** can now stop all actions, running or waiting in a queue. When you move from another bot, its "cancel all" step comes over this way. See [Logic and branches](../actions/logic-and-branches.md).
- **Pause welcome commands together.** Imported commands can pause and resume a shared queue for welcomes. Resuming all queues or restarting Cuebot ends the pause. If any welcome needs to wait, they run one at a time.
- **Speed, pitch and volume for one line.** The **Speak** step can change them without a second voice alias. See [Make an action talk](../sound/text-to-speech.md#3-make-an-action-talk).
- **Bring your setup from another bot.** Choose a backup and see what works in Cuebot, then import it. Your commands, points, watch time and quotes come in, and everything that could start by itself stays off until you have read it. When you import again, choose which of your changes to replace. The list of things ready to switch on survives a restart. You can undo the import and say when you have switched. See [Moving from Mix It Up](moving-from-mix-it-up.md).

Cuebot's connections were checked against each service's own documentation, and many small faults are gone. These ones need
something from you:

- **OBS 33: "only you hear it" could be heard on stream.** OBS 33 no longer has **MonitorOnly** and sends that sound to your stream too. Cuebot now switches off the source's audio tracks first. Do you use OBS 33 and **Set audio monitoring** with **MonitorOnly**? Run that step once more. See [OBS](../apps/obs.md#something-wrong).
- **Fourthwall gift links are private.** Never post `%fw.giftUrls%` in chat: whoever opens a link first can take the gift. Use `%fw.gifts[0].redeemUri%`. To let Cuebot pick the winners, click **Let Cuebot run gift draws** while you are not live. See [Stream gifts](../services/fourthwall.md#stream-gifts).
- **Shopify may hide your buyers' names.** Ask Shopify for **Protected customer data access**. Do you have more than one stock location? Connect the Shopify API, or **Sold Out** may not run. See [Connect the Shopify API](../services/shopify.md#connect-the-shopify-api-optional).
- **YouTube timeouts end by themselves.** YouTube has no way to end one early and allows at most 24 hours, so Cuebot no longer offers it. A ban can still be lifted. YouTube also no longer says who deleted a message, so `%moderator%` is empty there. See [Moderation](../chat/moderation.md).
- **Signing out of Google keeps your other sign-ins.** Signing out of Google Drive could also sign out YouTube. See [Signing in to YouTube](../platforms/youtube.md#signing-in).
- **Twitch: commands in a reply work,** and `/me` messages are read correctly. For the **AutoMod settings changed** trigger, sign in to Twitch once more. If you chose your own permissions, tick the new one first. See [Permissions](../platforms/twitch.md#permissions).
- **VRChat on another PC** needs a launch option before Cuebot hears it. See [VRChat on another PC](../apps/vtuber/vrchat.md#vrchat-on-another-pc).
- **VNyan:** is **OSC port** empty on the VNyan card? Type 28569. See [VNyan](../apps/vtuber/vnyan.md).
- **OBSBOT:** **Toggle** in **Wake / sleep camera** only works for the camera that is selected in OBSBOT Center. For another one, choose **Wake** or **Sleep**. See [OBSBOT](../apps/obsbot.md#something-wrong).
- **StreamElements contests and giveaways:** steps without an id use the active one. If there is none, fill in the id. See [Steps you can use in actions](../services/streamelements.md#steps-you-can-use-in-actions).
- **Streamlabs widgets you made yourself:** for a Super Chat, `amount` is now in millionths, as on Streamlabs. See [Streamlabs widgets](../overlays/streamlabs-widgets.md).
- **Old backups can hold readable logins:** the nizima LIVE token, the Linux keyboard token and the Fourthwall webhook address. New backups leave them out. Keep old ones to yourself, or delete them. See [Backups](../help/backups.md).

The phone apps, for Android, iPhone and iPad:

- **Made for every screen.** Each page now fits a small phone, a big phone and a tablet, held upright or sideways. A tablet you set up new keeps the menu open beside the page. See [On a tablet](../mods/phone-app-screens.md#on-a-tablet-the-menu-kept-open-and-sideways).
- **Only what you use.** The Dashboard shows the platforms and apps you set up, with problems first. **Show all** brings the rest. See [Dashboard](../mods/phone-app-screens.md#dashboard).
- **A clear start.** Your own Cuebot? **Pair a Cuebot**. Helping a streamer? **Join with an invite**. Can't connect? The app says what to check, with the names you see in Cuebot. See [Phone app](../mods/phone-app.md).
- **Chat without surprises.** What you read (**Show**) and where you send (**To:**) are apart, and the app says where your message went. See [Chat](../mods/phone-app-screens.md#chat).
- **Deck buttons you can read.** Long names get smaller letters instead of being cut off, and buttons use the room there is.

## 1.1.1

Talk to Cuebot, give it a voice of your own, and phone apps that keep up by themselves. Update Cuebot, and update the
phone app from Google Play or the App Store.

- **"Hey Cuebot!"** Call Cuebot by its name and ask. It can tell the time, make a clip, start a recording, switch scenes, run your actions and more, all by itself. If you have set up an AI, it answers your other questions too, out loud. Your voice never leaves your computer. See [Hey Cuebot](../sound/voice-control.md#hey-cuebot-the-wake-word).
- **A card for each voice engine.** Piper, Kokoro, Kitten and Matcha used to share one crowded card. Now each has its own, so you pick the one you want and click **Download**. Your voices and voice aliases move along by themselves. See [free voices on your computer](../sound/text-to-speech.md#the-voice-library-free-voices-on-your-computer).
- **Hear a voice before you use it.** Every engine card has **Play test**, which says "This is a test of the currently selected voice." or your own words. See [Hear a voice](../sound/text-to-speech.md#hear-a-voice-before-you-use-it).
- **Your own voice, or a made-up one.** The new **VoxCPM2** engine copies a voice from a few seconds of recording, or makes one up when you describe it. It can whisper, laugh or be very excited, and it all happens on your own computer. It is a big download, and wants a strong computer. See [VoxCPM2](../sound/text-to-speech.md#voxcpm2-your-own-voice-or-a-made-up-one).
- **A mood for one line.** The [Speak step](../sound/text-to-speech.md#3-make-an-action-talk) has a **Style**, for voices that can do that.
- **Updates find you, and nothing is in their way.** A Cuebot that stays open for days now looks for a new version once a day, not only when it starts. And an AI app like Claude Desktop that is connected to Cuebot no longer stops an update. Updating from 1.1.0? Close such an app first, one last time. See [Updating Cuebot](updating.md).
- **Linux: Cuebot shows its own icon.** The taskbar, dock and title bar now show Cuebot's icon instead of a plain one. The AppImage also puts itself in your app menu the first time you start it.

The phone apps:

- **Always up to date.** A new deck, a renamed action, another profile or a platform that just connected shows up in the phone app by itself. No need to close and open it. See [Phone app](../mods/phone-app.md).
- **iPhone and iPad: hear about requests.** When a mod asks for something that needs your yes, your phone tells you once. Your phone asks first whether Cuebot may do that.
- **iPhone and iPad: safer pairing.** Opening a pairing link now asks before it connects your phone to a Cuebot. And if Cuebot no longer knows your phone, **Pair again** is right there.
- **Android: one alert for each request.** Restarting the app no longer alerts you again about the same ones.

Fixes:

- **Overlays, decks, imports, platforms and stream apps** got many small fixes, and texts in Cuebot now say what the buttons really do.
- **Overlay widgets** only talk to Cuebot's own pages, so another web page cannot listen in.

## 1.1.0

Cuebot updates itself from now on, the Dashboard says whether you are ready to go live, and you can see why an action did
or did not run.

- **Updates in one click.** When there is a new version, Cuebot asks: **Update now**, **After my stream** or **Skip this version**. It checks the download, makes a backup, and opens the new version. Never while you are live. See [Updating Cuebot](updating.md).
- **One last update by hand.** Cuebot 1.0.6 and older cannot do this, so put this version in place [the old way](updating.md#by-hand) once. After that, Cuebot does it for you.
- **A safety net.** If a new version does not start, Cuebot goes back to the one you had and, if you could not use the new one, your data from before the update. A version whose window keeps failing counts as one that does not start properly. You can also [go back yourself](updating.md#going-back).
- **Update automatically after my stream** is a setting for people who do not want to be asked. It is off at first.
- **Flatpak.** The **Updates** tab now points to your software center, once Cuebot's own Flatpak repository has the new version. See [Flatpak](updating.md#flatpak).
- **Backups made before an update** are kept on top of your usual number of [backups](../help/backups.md).

The Dashboard and your actions:

- **A setup checklist for new profiles.** The Dashboard takes you through signing in, OBS (you can skip it), a first command and an overlay. The command and its action are made together, switched off, with a preview that sends nothing. See [The Dashboard](dashboard.md#the-setup-checklist).
- **Live readiness.** The Dashboard says whether chat arrives, OBS answers and your overlays are connected: passing, blocked, stale or unverified, with one button that helps. It never runs anything. See [Live readiness](dashboard.md#ready-to-stream).
- **A Dashboard you can read.** "2 of 3 you use" instead of "0 of 48", **Connect all**, one line for each event with filters and **Why?**, and pinned actions that stay in place (they replace the quick actions that moved around). See [The Dashboard](dashboard.md).
- **Command templates.** `!uptime`, `!so`, `!followage`, `!sr`, `!points` and `!quote`, made off and previewed first. See [Start from a template](../chat/commands.md#start-from-a-template).
- **Why did (or didn't) this run.** The [Trigger viewer](../actions/history.md#trigger-viewer) shows which actions an event started, and why the others did not run, with the values: "Minimum viewers is 10, but this event has viewers = 3". **Check trigger match** in the [Test trigger window](../actions/action-editor.md#testing-run-and-test-trigger) tells you beforehand, without running anything.
- **Preview effects.** The [Test trigger window](../actions/action-editor.md#preview-effects) shows what an action would do, step by step, without running it: chat messages, changes in OBS, and the way each If takes. [History](../actions/history.md#preview-it-first) does the same with the variables of a past run. Code, files, integrations and other steps it cannot preview say so, and what they set is unavailable instead of guessed.
- **The steps of a run.** [History](../actions/history.md#the-steps-of-a-run) lists every step of a run with its result, time and error, and opens the failed one in the editor. **Copy details** leaves out passwords and names.

Voices:

- **Voice library.** Piper voices old and new, Kokoro (in six languages), Kitten, Matcha and sherpa-onnx voices such as GLaDOS all work, on Windows, macOS and Linux, after a one-time **Get voice engine**. See [the voice library](../sound/text-to-speech.md#the-voice-library-free-voices-on-your-computer).
- **Import voices.** Add a Piper voice (`.onnx` and `.onnx.json`) or a `.tar.bz2` / `.tar.gz` voice package, and open the voices folder from Cuebot. Voices you copy in show up without a restart. Imported voices are in your backups; downloaded ones are not, since Cuebot can download them again.
- **Your Piper voices move in** by themselves, without downloading them again.

Easier to find your way:

- **Cards fold.** Pages with many cards start with each card as one line with its status, so nothing is far to scroll. Click a card to open it; Cuebot remembers the ones you leave open. **Expand all** and **Collapse all** do the whole page, and a problem shows in red without opening anything. On the Assistant page, the settings fold by themselves once an AI works. See [Cards](../start/first-five-minutes.md#cards).
- **Jump to a card.** ++ctrl+k++ also finds cards, like "VNyan" or "REST API", opens them and scrolls to them.
- **One kind of on/off switch** for actions, triggers, sub-actions, commands, timers, watchers, hotkeys, rewards and servers, and an **Off** badge on actions that are switched off.
- **Screen readers** hear a name for every button and switch, and what colours mean is also said in words.
- **What was tried.** Badges in Cuebot say which parts are untested, partly tested or experimental, on their pages and in the pickers. Click one to open [What's experimental](../help/experimental.md).
- **Skip and mute in the speech queue.** Every waiting text has **Skip**, and chat texts have **Mute user**, which never reads that viewer's chat again. See [The queue and VoiceGate](../sound/text-to-speech.md#the-queue-and-voicegate).
- **Start overlay server.** When the overlay server is off, the Overlays page has a button that starts it, and says why if it cannot. See [The overlay server](../overlays/overlays.md#the-overlay-server).

Imports and restores:

- **Safer imports.** An import replaces nothing you have unless you choose **Overwrite** (and while **Settings › Backups › Back up before an import replaces data** is ticked, as it is at first, overwriting makes a backup first), and everything that starts by itself comes in switched off. Pick what to switch on afterwards; code, programs, web requests, raw OBS requests, and reading files or the clipboard in an import that also sends things need your own tick. A queue you already have is used, not copied. The import report stays on the page. See [bring your actions across](../start/moving-from-streamer-bot.md#switch-on-what-you-imported).
- **What an import needs.** Before you import, Cuebot lists the OBS scenes, files, voices, accounts and other things it names that you do not have, and you pick yours instead. After the import it says what is still to settle, and it asks before it switches such an action on. See [settle what it needs](../start/moving-from-streamer-bot.md#settle-what-it-needs).
- **Safer restores.** Cuebot checks the whole backup first and swaps it in completely or not at all. If it fails, you keep the data you had and Cuebot tells you why. See [Backups](../help/backups.md#if-a-restore-does-not-work).
- **For developers: imports through the REST API and the Assistant's tools** follow the same rules. `POST /import/apply` and `apply_import` without a `mode` now add copies instead of overwriting (and use the queues you have), actions with triggers, commands and timers come in off unless `enable` says otherwise, and overwriting makes a backup first (while **Back up before an import replaces data** is ticked, as it is at first). Send `mode: overwrite` and `enable: true` for the old behaviour; code, programs, web requests and the like, and actions with something missing or not checked also need `enable` on their own entry in `items`. `/import/preview` lists `dependencies`, and `mappings` picks other things ([REST API](../../reference/rest-api.md#post-importapply)).

Security (please read if you use overlays from files or other programs with Cuebot):

- **Overlays opened from a file** (`file://`, or **Local file** in OBS) can no longer connect by themselves, because a website could pretend to be one. If yours stopped working, let Cuebot's HTTP server serve its folder, or tick **Allow file:// pages and local overlay files** on **Connect > Servers** and give the overlay the WebSocket password. See [Overlays opened from a file](../developers/servers.md#overlays-opened-from-a-file).
- **WebSocket server passwords.** Turning on the Streamer.bot WebSocket server now makes a password. A server that was already on keeps working as before, with a warning and a **Require a password** button. If the password is gone or cannot be read, the server refuses what needs it instead of letting everyone in; a password that is gone is replaced, and the Servers page says so. Websites you allowed, and pages on other devices, need the password to run actions. See [Passwords](../developers/websocket-api.md#passwords).
- **HTTP server.** Web pages need `Content-Type: application/json` for `DoAction` and the other requests that change something, and other devices can clear the credits only with a `POST`. See [HTTP server](../developers/http-server.md#run-an-action).
- **Sign-ins on a Mac.** The key that locks your sign-ins moves into the Keychain by itself. If the Keychain (or the keyring on Linux) is locked, Cuebot keeps your sign-ins instead of dropping them, whatever you change meanwhile. Copying a profile, and moving older data into its first profile, wait until they can be read. See [Your data](../help/your-data.md#your-sign-ins-are-locked).

Fixes:

- **Imports** that fail part-way no longer leave half of the import behind.
- **Backups** never hold part of a file any more when the disk fills up, and a file with an impossible date no longer stops Cuebot from starting.
- **Restoring a backup** that fails no longer signs you out of Google Drive.
- **Throne's URL token** still protects you when it cannot be read: gifts are refused until it is back or you make a new one. See [Throne](../services/throne.md).
- **Speech** shows one state in one place, instead of "Idle" and "Playing" together. **Play** and **Pause** follow it.
- **Overlays** fit the smallest window: no widget buttons are cut off, and the page scrolls.
- **Page titles** no longer repeat, like "Settings / Settings".
- **Piper voices** no longer crash Piper (`Piper failed: exit code -1073740791` on Windows). Voices rebuilt in November 2026 for a newer Piper now speak through the voice engine. Without it, they say what to do instead of crashing.
- **Errors no longer close Cuebot mid-stream.** Most errors in the window are now caught and logged, and a notice offers to [send a report](../help/troubleshooting.md#something-went-wrong-but-cuebot-kept-running). Nothing is sent without you.
- **Running something again runs the right action.** The button on History and Queues is now **Run current action with these variables**. It tells you when the action changed since that run, and never runs another action that took a deleted one's name. The Dashboard's pinned actions follow the same rule. See [Run it again](../actions/history.md#run-it-again).
- **C# scripts:** `RunActionById`, `EnableActionById` and `DisableActionById` use exactly that action, also when another one has the same name.
- **Exports** (quotes, stream data, timer and goal history) keep the old file when making the new one fails.
- **Testing says what it does.** **Run test** in the [Test trigger window](../actions/action-editor.md#testing-run-and-test-trigger) is now **Run for real with test values**: chat messages, OBS changes and other effects really happen.

## 1.0.6

A better start and an easy way to reach us in the phone app. Update it from Google Play or the App Store.

- **Getting started.** Before you pair, the app explains what it does and offers a demo Cuebot and a link to get Cuebot.
- **Send feedback.** Settings can post a problem or an idea to Cuebot's public GitHub issues, with your app and device details. You see what is included first.
- **Rate and share.** Settings has shortcuts to rate the app and share it.
- **Accessibility.** On Android, better screen reader labels, headings and error announcements.

## 1.0.5

Fixes, safer webhooks and a signed Mac app. Update Cuebot, and update the phone app from Google Play or the App Store.

- **Signed Mac app.** The Mac download is now signed and notarized by Apple, so it opens without a security warning. macOS treats it as a new app once, so allow the microphone, Accessibility and Input Monitoring again if Cuebot asks.

Fixes:

- **Acapela speech** no longer lets chat text change how a voice speaks.
- **Discord webhooks** no longer ping people or roles through text that arrives in a variable.
- **Saving settings** that fails now keeps your changes and no longer crashes Cuebot when it closes.
- **iPhone and iPad pairing** now works with servers that use HTTPS.

## 1.0.4

New options for actions, commands and chat, plus fixes. Update Cuebot, and update the phone app from Google Play or the App Store.

- **Only while live.** Timers, commands and triggers can run only while you are live, optionally on chosen platforms.
- **Cancel running actions.** A new step stops this action or a chosen one, including queued runs.
- **Better If steps.** If, While and Switch gain *at least* and *at most*, and up to four conditions joined with AND or OR.
- **Key hold.** Keyboard press can hold keys for a set time.
- **Text reply commands.** A command can reply with text without an action, and has a description and preset arguments.
- **Richer command permissions.** Built-in groups for mods, VIPs, subscribers, sub tiers and followers, and a **Command denied** trigger.
- **Banned accounts kept out.** Banned accounts no longer reach follows, alerts, speech or credits.
- **Interface zoom.** Zoom from 80% to 200% with Ctrl+= and Ctrl+-, plus a compact layout and a separate chat text size.
- **Multi-select.** Select several actions or sub-actions to switch on or off, move, duplicate, copy or delete them together.
- **Discord webhooks.** Send embeds and link buttons from a JSON or Discohook body, post in threads, and edit or delete sent messages.
- **Twitch Shared Chat.** Chat and the chat box overlay show which channel a message came from.
- **YouTube member emotes.** Show them from your own list of codes and images.

Fixes:

- **IBM Watson speech** no longer lets chat text change how a voice speaks.
- **Renaming an action** now updates the steps, deck buttons, hotkeys and quick actions that use it.
- **Ban and timeout as the bot** now really use the bot account. Sign the bot in again to grant the ban permission.
- **YouTube quota** estimates match Google's current costs.
- **A damaged actions file** now restores the newest good backup instead of starting empty.

## 1.0.3

A fix for the Android phone app. Update it from Google Play.

- **Chat no longer crashes the phone app.** On Android, new chat messages arriving while the screen turned or the
  keyboard opened could, rarely, close the app from the Chat tab. See [Phone app](../mods/phone-app.md).

## 1.0.2

Phone app fixes for mods and tablets. Update Cuebot and the phone app from Google Play or the App Store.

- **Phone app chat on tablets.** A tablet held upright now shows the events card as a strip above chat, so chat
  gets the full width and **Send as** no longer wraps. Turning the device keeps the chat on the newest message.
  See [Events next to chat](../mods/phone-app.md#events-next-to-chat).
- **The mod portal reconnects by itself.** In the phone apps, a dropped connection no longer closes the portal: it
  shows **Reconnecting…** and carries on on the same page. See
  [For mods](../mods/phone-app.md#for-mods).
- **Test sign-in for app testers.** The phone apps and the browser mod portal accept a test server's own sign-in
  page, so testers on the Cuebot Companion test server can join as a mod without a Google, Twitch or Discord
  account. Real invites still only use Google, Twitch and Discord.
- **Mod portal touch-ups.** In the phone apps the portal's colour fills the whole screen under a short page, and
  the user card's recent messages no longer leave a wide gap after the time.

## 1.0.1

A fix for the mod portal on tablets and phones. Update Cuebot so your mods get the new portal, and update the phone app
from Google Play or the App Store.

- **The mod portal fits tablets and phones in both directions.** In the phone app, the chat list, held messages and the
  user card no longer shrink to a sliver. Turned sideways, the menu moves to the top and the chat fills what's left
  of the screen, and turning the device keeps you on the same page. The app's own bar replaces the portal's, so there's
  more room for chat. Your mods need both Cuebot 1.0.1 and phone app 1.0.1 for all of it; either one on its own
  already stops the chat from shrinking.

## 1.0.0

Cuebot's first full release. It's no longer marked **Pre-release**, so the **Stable** update channel finds it. If you
switched to **Prerelease** during testing, you can switch back (see [Updating Cuebot](updating.md)).

- **See and fix what added time.** Subathon timers and goals have a new **History** tab. It lists every change
  with who, where it came from and how much it added, for today, this week, this month or this year. Take a change
  back (a chargeback, a test that slipped in), fix its amount, add a note, or export it all as a spreadsheet. See
  [History](../services/subathon-timers.md#history-see-and-fix-what-added-time).
- **Each service's money can count differently.** Throne buys you gifts instead of paying you, and merch shops pay
  you only part of a sale. Under **Money by service**, give each service its own value for each 1 of money, or 0 so
  it doesn't count. See [Money by service](../services/subathon-timers.md#money-by-service).

## 0.1.0-rc.22

- **Fix your stream totals.** The new **Stream Data** page lists the events behind your labels, goal bars and event
  lists. Fix a wrong name or amount, mark an event as a test, or remove it, and every total is worked out again.
  Test events now count for this stream only. See [Stream data](../chat/stream-data.md).
- **Events next to chat on your phone.** The phone app's **Chat** page shows the latest follows, subs, tips and raids
  beside the chat (or in a strip above it on a phone). Pick which events it shows in **Settings**. See
  [Events next to chat](../mods/phone-app.md#events-next-to-chat).
- **A side menu in the phone app.** Tap ☰ to switch sections. On a tablet, **Keep menu open** keeps it beside the
  page. See [The menu](../mods/phone-app.md#the-menu).

## 0.1.0-rc.21

- **Moderate every platform from the Chat page.** Delete, time out, ban, unban and warn on Twitch, YouTube, Kick and
  Rumble. Each button says what it really does on that platform. See [Moderating your chat](../chat/moderation.md).
- **A mod log.** Every ban, timeout, deletion and warning is written down: who, to whom and why, also when a mod did
  it on the platform's website. See [The mod log](../chat/moderation.md#the-mod-log).
- **Write as your bot.** Pick **Broadcaster** or **Bot** next to the send box. See
  [Sending as your bot](../chat/moderation.md#sending-as-your-bot).
- **More Twitch tools.** Messages AutoMod held back (**Allow** or **Deny**), Shield Mode, unban requests, blocked
  terms and suspicious chatters, right on the Chat page. See
  [Twitch: held messages, Shield Mode and more](../chat/moderation.md#twitch-held-messages-shield-mode-and-more).
- **Rumble moderation (experimental).** An opt-in way to delete messages and mute viewers on Rumble. Read the warning
  first. See [Rumble](../chat/moderation.md#rumble).
- **Chat for your mods.** The mod portal has a **Chat** page: your mods see every platform's chat in one list and
  moderate it, from a browser or a phone. New messages show up by themselves. See [Chat for mods](../mods/chat.md).
- **Linked accounts and linked bans (off by default).** Write down that accounts on different platforms are one
  person, keep notes, and ban all of their accounts at once, with a preview and one **Undo**. See
  [Linked accounts and linked bans](../chat/identity-links.md).
- **Chat and moderation in the phone app.** Read and write chat as yourself or your bot, and moderate, from your
  phone. See [Chat on your phone](../mods/phone-app.md#chat-on-your-phone).

## 0.1.0-rc.20

- **See what the Assistant is doing.** A bar shows what it is working on and for how long. See
  [Using it](../ai/assistant.md#using-it).
- **Fewer Approve cards.** Let the Assistant do some steps (or everything in one chat) without asking. See
  [Asking less often](../ai/assistant.md#asking-less-often).
- **Errors in the log.** Assistant errors now go in Cuebot's log, so a problem report shows them.
- **Better problem reports.** **Report a problem** asks what you were doing and what you saw. See
  [Asking for help](../help/troubleshooting.md#asking-for-help).
- **Sound when your device is busy.** If another app keeps your chosen speaker to itself, Cuebot plays on your default
  device instead of staying silent. See [Troubleshooting](../help/troubleshooting.md#common-problems).
- **Flowchart editor.** Add a step anywhere with a right-click, snap boxes to a grid, drag from a **+** port to a step,
  and disconnect a wire. See [The flowchart editor](../actions/flowchart.md#add-a-step-anywhere-on-the-canvas).
- **Speech queue.** Separate **Play** and **Pause** buttons, and a label that says whether it is playing. See
  [The queue and VoiceGate](../sound/text-to-speech.md#the-queue-and-voicegate).
- **Pitch for every Windows voice.** The pitch slider now works for the newer Windows voices, Piper and OpenAI too.
  Windows voices without a name are left out of the list. See [Text-to-speech](../sound/text-to-speech.md).
