# Live testing

There are two kinds of live testing:

1. The **[on-stream checklist](#on-stream-checklist)**: things to try by hand while you stream, in the order a stream
   goes. These are the parts nobody has tried with real viewers, a real shop or real mods yet.
2. The **[automated live tests](#automated-live-tests)**: opt-in tests that drive the real services through Cuebot's
   own modules. Run the ones you need *before* the stream; they need no viewers.

## On-stream checklist

Work down the list from top to bottom. Each part stays on one page of the app as long as it can, so you are not
jumping around. Note anything odd as you go (what you did, what you expected, what happened); the time it happened
helps find it in the log.

### 1. Before going live (nothing is public yet)

**App and connections**

- [ ] The title bar shows **Cuebot 1.1.1**.
- [ ] Every platform and service you use shows as connected in the top bar. With more than four, they are small
      badges; hovering one shows its name and status. Nothing covers the search box, title or profile switcher.
- [ ] Optional: run the automated tests for what you will use on stream (see [Running](#running)), for example
      `tools/run-live-tests.sh Kick`. Leave `CUEBOT_LIVE_STREAM` unset so nothing goes live.

**The new menu** (new in the version after 1.1.1)

- [ ] After the update, with your own settings: every page is still there and **Show everything** is ticked. Untick it:
      each section shows its main pages and **Show … more**. Tick it again.
- [ ] Type an old page name in the box at the top (Ctrl+K), such as "Live readiness": it finds the page.
- [ ] The tray menu lists no apps or services. Tick both boxes on **Settings > Settings > General**, card **Window and
      tray**: it lists what is connected, and of what is not connected only what you set up.
- [ ] **On stream > Top Spenders**: pick **Since date** and **Date range**. The totals match what you know of those days,
      also in the phone app.

**Twitch rewards** (Connect > Twitch)

- [ ] **Rewards** tab: **Load from Twitch** lists your rewards, and "N of 50 rewards used" matches your Twitch
      dashboard. Rewards made on the Twitch website show as read-only.
- [ ] **+ Reward**: make "Cuebot test" (cost 1, enabled), **Save to Twitch**. It appears on your Twitch dashboard and
      the count goes up by one.
- [ ] Change its cost and colour, save, and check the dashboard again.
- [ ] **Power-ups** tab: **Load from Twitch** lists your custom Power-ups with their bits price, and "N of 50" matches
      your dashboard. They are read-only by design: Twitch does not let apps change them.

**Kick rewards** (Connect > Kick, **Channel rewards** card)

- [ ] **Load from Kick** lists your rewards, and "N of 50 rewards used" matches kick.com.
- [ ] **+ Reward**: make "Cuebot test" (cost 1, enabled), **Save to Kick**. It shows on kick.com. Change it, save,
      check again.
- [ ] Rewards you made on kick.com are read-only in Cuebot.

**Actions for the test rewards** (Actions)

- [ ] Make an action "Reward test" that sends a chat message, for example `Reward test: %user% redeemed %rewardTitle%`.
- [ ] Give it the Twitch **Channel point reward** trigger. The reward title list offers your rewards; pick "Cuebot test".
- [ ] Give it the Kick **Reward redemption** trigger. The list offers your Kick rewards; pick "Cuebot test".
- [ ] Optional: a second action with the Twitch **Custom power-up redemption** trigger, if you have a custom Power-up
      someone may buy.

**Fourthwall** (Connect > Webhooks; skip this part if you do not use Fourthwall)

- [ ] **Relay** tab: copy the Fourthwall address. **Services** tab: the shop's webhook secret is in the **Fourthwall**
      card and **Enabled** is ticked.
- [ ] **Fourthwall extras**: paste the Open API user name and password, click **Connect**. The shop, tiers, member count
      and products show. (This is the first real check that Fourthwall accepts the sign-in for members and the event
      list.)
- [ ] Click **Set up webhook**, then in Fourthwall's admin click **Send test notification**. The card shows the last
      delivery, marked as a test.
- [ ] Gift draws: while the shop is not live, click **Let Cuebot run gift draws** and confirm. The card then says that
      Open API (Cuebot) runs them. Tick **Run gift draws from Twitch chat with** (`!enter`) and **Tell Fourthwall when I
      am live on Twitch**. End the stream: Fourthwall no longer shows the shop as live.
- [ ] Give an action the **Gift Draw Started** trigger that posts `%fw.entryCommand%` in Twitch chat, and one with
      **Gift Draw Ended** that posts `%fw.winners%` and `%fw.gifts[0].redeemUri%`. Enter with more people than gifts:
      only as many win as there are gifts.

**Assistant, OBS and VTube Studio** (Home > Assistant; skip the VTube Studio checks if you do not use it)

- [ ] **Attach…** a logo (or drop it on the message box) and ask *"Make this a VTube Studio throwable."* A trimmed,
      square, see-through PNG named `…-edited.png` appears next to the original; the original is unchanged.
- [ ] Optional: attach a short clip and ask for *"the first 3 seconds as a WebM"*. A `…-edited.webm` appears.
- [ ] Ask *"Set up OBS so it hears the text-to-speech."* The Assistant adds an audio capture source to the scene on air
      (it says what it will add first). Ask it to say a test line: the new source's bar moves in OBS's mixer.
- [ ] VTube Studio: in a **Throw items at the model** step, try **From** set to **Top**, **Random: any direction** and
      **Front**, running the action each time. The items come from there, and the model flinches away from the hit.
- [ ] Ask the Assistant for something Cuebot cannot do. It says so and offers a feature request. If you say yes, it
      shows the whole text with **Approve**/**Deny**: **Deny** files nothing; **Approve** files a public GitHub issue
      labelled `enhancement` and the Assistant gives you the link.
- [ ] Ask something that takes a while (*"List my actions and explain each one"*): a bar above the message box says
      what it is doing (**Thinking...**, **Using list actions...**) and for how long, and **Assistant** in the sidebar
      shows **…** while you look at another page.
- [ ] Set **Approvals** to **Allow everything in this chat** and ask for a delete: no Approve card, a line **Allowed
      without asking: ...** instead. **New chat** sets it back to **Ask every time**. A feature request still asks.

**Speech and the flowchart** (Audio > Text to Speech; Actions > Flowchart)

- [ ] **Pause** then **Play** on the speech queue: the label switches between **Paused** and **Playing**, and the
      button for the current state is greyed out.
- [ ] On Windows: a voice alias with a Windows voice (such as Microsoft Ana Online) at **Pitch** -5 and +5 sounds
      deeper and higher at the same speed.
- [ ] Flowchart: right-click empty space > **Add step here…**; drag from a **+** port onto a step; right-click a line >
      **Disconnect** (the steps move into a turned-off "Disconnected steps" group), then Ctrl+Z.

**Decks and the phone app** (Buttons > Phone & Web Decks; Cuebot Companion on a phone or tablet)

- [ ] Ask the Assistant to make a deck of a few actions. It appears on the **Decks** page straight away (no restart),
      and each button's **Action** dropdown shows the action's name.
- [ ] On a button, pick an action from the dropdown, a colour from a swatch dropdown and an icon from the **Icon**
      list. Type `#12345` in a colour box: it gets a red edge. Choose **Default (no colour)** to clear it.
- [ ] Phone app: **Settings > Pair a Cuebot** opens the camera (no crash) and pairs with the code from **Servers >
      REST API > Pair a phone**. The REST API and the HTTP server listen on `0.0.0.0`, and the computer's firewall lets
      in 7475 and 7474 (see the phone app guide).
- [ ] The **Deck** tab shows the deck within 15 seconds; pressing a harmless button runs its action (Cuebot's log has
      no "which does not exist" line).
- [ ] Click **New deck token** on the Servers page: the Deck tab says the deck token was not accepted and offers
      **Pair again** (it does not spin on "Loading the deck…"). Pair again and the deck comes back.

**Points, games and linked accounts** (Community > Points and Chat > Games & Commands; a second account on another
platform helps)

- [ ] Start Cuebot after you are already live: within a minute the **Earning** card on **Points** says
      **Live on** your platforms (no stream-online event needed), and chatting earns points.
- [ ] `!points`, `!top` and `!toptwitch` (or your platform) answer in the chat you typed them in. Make a command
      called `!points` on **Chat > Chat Commands**: Cuebot's own `!points` goes quiet; delete it again.
- [ ] `!give` someone a few points, then `!gamble 10`, `!slots 10` and `!duel name 10` + `!accept`: each answers,
      balances change, and a second `!gamble` straight away is ignored (30-second per-viewer wait).
- [ ] Link two accounts: on one platform `!linkkick yourKickName`, then on Kick `!linktwitch yourTwitchName`. Both
      chats say **Linked!**, `!points` shows the total with each platform's share, and the pair shows on **Games &
      Commands > Linked accounts**. `!unlink kick` separates them.
- [ ] Optional: turn on `!support` and `!topsupporters`; they answer with money totals from **Top Spenders**.
- [ ] `!top` leaves out your own accounts, Cuebot's bot and bots like StreamElements or Nightbot; `!points` from your
      broadcaster account says **rank #–**. Untick **Hide the broadcaster from leaderboards** on **Points** and you show
      up; tick it again.
- [ ] Settings > Backups > **Back up now**: the new zip is small (no `piper`, `models` or `cache` folder inside), even
      with Piper voices downloaded.

**Game categories** (On stream > Game categories)

- [ ] Start VTube Studio (or another Steam tool) from Steam: the page still says **No game running**. Start a Steam
      game: within a few seconds it says **Playing now:** with the game's name.
- [ ] A strip at the top of Cuebot asks to switch the category, with the Twitch and Kick categories, and a notification
      shows. The paired tablet lists it under **Waiting for your OK** (with a notification); a Lead Mod sees it under
      **Needs a yes** on the portal's Home page.
- [ ] Answer **Ignore** in one place: it disappears everywhere and nothing changes. Restart the game and answer
      **Switch** from the tablet or the portal: the category changes on Twitch and Kick, and the log says who answered.
- [ ] Optional: **Try it** with a game's name, then close the game with **switch back to** set to Just Chatting.

**Mod portal** (Chat > Mod portal; you need a mod who can join from their own device)

- [ ] **Assistant messages per mod per day** is set (30 by default; 0 turns it off).
- [ ] Under **Roles**, the mod's role has **Use the Assistant (on your AI account)** and **Channel point rewards
      (Twitch, Kick)**. Portals set up before these features have them unticked.
- [ ] The **Assistant** page works for you first (Home > Assistant), so a problem there is not mistaken for a portal
      problem.

### 2. Going live

Tell chat it is a test stream. Going live sends your followers a notification.

- [ ] Start the stream. Each platform's **stream online** trigger runs, and the top bar badges stay connected.
- [ ] A chat message from each platform (Twitch, Kick, YouTube, Rumble) shows in Cuebot's chat.
- [ ] Rumble: an action that sends a Rumble chat message posts it. Sending to Rumble chat is not confirmed yet.
- [ ] Fourthwall: the shop shows you as live (the streaming status Cuebot sets).

### 3. While live: rewards

Use a second account (a mod or an alt), because these are viewers' actions.

- [ ] Twitch: redeem "Cuebot test". The "Reward test" action runs and its message appears in chat. The reward's counter
      goes up.
- [ ] Kick: redeem "Cuebot test". The action runs.
- [ ] Optional: someone buys a custom Power-up. The **Custom power-up redemption** trigger runs.

### 4. While live: mod portal

The mod does these on their own device; you watch Cuebot.

- [ ] **Rewards** page: Twitch and Kick are listed with "N of 50 used", the same counts as in the app. Rewards made on
      the websites are read-only.
- [ ] The mod adds a Twitch reward and a Kick reward, changes one, then deletes one. Each shows on the platform, and
      under **Recent changes by mods** on your Mod portal page.
- [ ] **Undo** one of them from **Recent changes by mods**: undoing a new reward deletes it; undoing a delete makes it
      again.
- [ ] If the role needs your approval, the change waits for it and only reaches the platform after you approve.
      While it waits you get a notification, a strip above every page says what it is (with **Review**), and **Mod
      portal** shows a count in the page list. If the mod saves the same thing again first, the older request shows
      as **Replaced** and only the newer one waits.
- [ ] The mod opens **Audio**: the OBS sources with sound are listed, they stay signed in, and the other sections
      still work afterwards (a source without sound, like a browser source, is simply not listed).
- [ ] **Assistant** page: the mod attaches a short sound and asks *"Make a channel point redeem called Bonk that plays
      this sound."* The Assistant uploads the sound, makes the reward and the action, and asks before playing anything
      on stream. Redeem Bonk from a viewer account: the sound plays.
- [ ] The mod's message count goes down by one per message, and the Assistant cannot do anything the role does not
      allow (ask it for something outside the role, such as changing a setting it has no permission for).

### 4b. While live: chat moderation (phases 0 and 1 of docs/design/UNIFIED_MOD_CHAT_PLAN.md)

Use your own test accounts as the targets, never a real viewer. Nothing below was confirmed against a live channel yet.

- [ ] **YouTube timeout limits**: time out a test account for 10 seconds, 1 hour and 2 days from the Chat page. Note
      what YouTube accepts and what the test account sees (`banDurationSeconds` limits are not documented).
- [ ] **YouTube, two broadcasts**: with two monitored broadcasts, time out a test account from a message in the older
      one. The timeout applies in that chat, not the newest one.
- [ ] **YouTube unban after a restart**: ban a test account, restart Cuebot, click **Unban** on its message. It works
      (the ban id comes from the mod log).
- [ ] **YouTube moderator token**: note whether a moderator's own Google account can ban through the API (plan section
      3.4); Cuebot itself still uses your account.
- [ ] **Kick**: time out for 90 seconds; Kick shows 2 minutes and the mod log says 2 min. Read the Kick developer terms
      on the app setup page and note anything about moderation.
- [ ] **Warn**: Twitch shows the warning to the test account; on YouTube and Kick a chat message @-mentions it.
- [ ] **Chat modes**: on Twitch, slow mode and emote-only switch on and off from the buttons above the chat.
- [ ] **Outside actions**: a mod deletes a message and bans a test account on each platform's website. The message is
      crossed out in Cuebot, the name card says banned, and the **Mod log** tab shows the mod's name (YouTube and
      Twitch report it; Kick and Rumble may not).
- [ ] **Send as**: with a bot account signed in, **Bot** in the send box posts as the bot; **Broadcaster** as you.
- [ ] **Rumble (opt-in only)**: with **Rumble moderation through unofficial endpoints** ticked and the chat sign-in
      done, delete a message and give a test account a 5-minute mute. Confirm the cookie works on `web7.rumble.com`
      for deletes. Untick it afterwards if you do not want it.
- [ ] **Portal, must stay a Twitch mod**: tick it for a test mod, remove them as moderator on Twitch. Within five
      minutes their portal pages say access is paused; mod them again and it comes back.

### 4c. While live: Twitch moderation depth (phase 3 of docs/design/UNIFIED_MOD_CHAT_PLAN.md)

Use the test channel and test accounts only. Nothing below was confirmed against a live channel yet.

- [ ] **Held lane**: from a test account, write something AutoMod holds (or a blocked term). It appears on the Chat
      page's **Held** tab within a few seconds with the reason. **Allow** one: it appears in chat. **Deny** another:
      it never does. The mod log shows both. Allow one on twitch.tv instead: the line says "Allowed by" the mod.
- [ ] **Shield Mode**: turn it on and off from **Mod tools**. Twitch's mod view agrees, and turning it on on twitch.tv
      updates the tab and the mod log with the mod's name.
- [ ] **Suspicious users**: **Restrict** a test account from the Chatter tab. Its messages show **[suspicious]**, and
      only mods see them on twitch.tv. **Not suspicious** clears it.
- [ ] **Unban requests**: ban a test account, send an unban request from it, **Load** it on **Mod tools**, deny it with
      an answer; the test account sees the answer. Send another, approve it: the ban is lifted and the ban's row in the
      mod log says lifted.
- [ ] **Blocked terms**: block `cuebottest*` from **Mod tools**; it shows on twitch.tv. Remove it.
- [ ] **channel.moderate in the log**: from twitch.tv, as a second mod, do each of: ban, timeout, unban, delete,
      clear, slow mode on and off, followers-only, emote-only, unique chat, warn, VIP and unVIP, add a blocked term. Each
      appears once in the **Mod log** tab with that mod's name. Then ban a test account from Cuebot: one row only (not
      a second "on Twitch" row).
- [ ] **Shared chat**: in a shared chat session, a mod of the other channel bans someone there; the log shows
      "shared-ban" with "in <channel>'s chat".
- [ ] **Missing permission**: untick **Shield mode** on the Twitch Settings tab and sign in again. The Shield Mode
      button is greyed out and says to sign in again and allow it. Tick it, sign in again, and it works.

### 4d. While live: identity links and linked bans (phases 4 and 5 of docs/design/UNIFIED_MOD_CHAT_PLAN.md)

Identity links are off by default and wait for the legal and privacy review (plan decision 12). Run this only on the
test channel, with your own test accounts on at least two platforms. Never link or ban a real viewer. Nothing below
was confirmed against a live channel yet. Turn **Identity links** on in the Chat page's **Options** first, and off
again afterwards.

- [ ] **Off means off**: with the switch off, a test account typing `!link ABC234` gets no answer, the Chatter tab has
      no Linked accounts or Notes, and Ban acts on the one account only.
- [ ] **!link**: on the Twitch test account's Chatter tab click **Verify with !link**, whisper the code to it, then type
      `!link CODE` from the YouTube test account. Chat answers "thanks, that's confirmed", both cards show
      **verified**, the mod log has two `link-verify` rows. The same code a second time gets no answer; a code typed
      11 minutes later gets none either.
- [ ] **Suggest and confirm**: as a portal test mod, suggest Twitch test account = Kick test account. The mod cannot
      confirm it; you can (and it says "confirmed by").
- [ ] **Protected**: suggesting a link to your own channel, a VIP, a moderator or the bot account is refused.
- [ ] **Linked ban preview**: ban the Twitch test account. The window lists Twitch (clicked), YouTube (verified), Kick
      (confirmed), Rumble (by hand) with the YouTube quota cost. The second confirmation says "Ban 3 accounts on 3
      platforms?". All three platforms show the ban; Rumble's **Open website** opens the popout and **I did it** records
      it. You get a notification when a portal mod does this.
- [ ] **Partial failure**: sign Kick out first, ban again: Twitch and YouTube are done, Kick shows the failure and
      **Retry** works after signing in again.
- [ ] **Undo incident**: from the mod log, **Undo incident** lifts the bans on Twitch, YouTube (with the stored ban id,
      200 quota units) and Kick; the dialog says deleted messages cannot be restored.
- [ ] **Later arrival**: with the Twitch test account banned, verify a new Kick test account to it: the chat page shows
      "Apply here too?" and a notification. **Apply here too** bans it on Kick.
- [ ] **Automatic mirroring**: turn it on, ban the Twitch test account on twitch.tv itself. Within seconds the linked
      YouTube and Kick accounts are banned, the mod log shows "Automatic mirroring", and you get a notification. A
      suggested link is not banned. Turn it off.
- [ ] **Unlink, marked wrong**: unlink the Kick test account with **This link was wrong**: its ban made through the
      link is offered ticked for reversal and is lifted on Kick.
- [ ] **Forget viewer**: on Users & Groups, **Export data** for the Twitch test account writes a JSON file listing the
      linked accounts, notes and mod log rows. **Forget viewer…** then removes the links and notes; a still-active ban
      keeps its mod log row (name blank, user id kept) and still works on the platform.
- [ ] **YouTube 30-day refresh**: not practical live; covered by tests (`YouTubeViewerKeeperTests`, `ChannelLookupTests`,
      `IdentityLinksTests`). With a YouTube test account linked, check the log after a day for no
      "could not refresh" warnings while signed in.

### 4e. While live: stream data and the companion app (#44, #45)

- [ ] **Test events stay out of lasting totals**: before going live, send a StreamElements or Streamlabs test tip and an
      Emulate (everything) cheer. **On stream > Totals & Corrections** lists both as "Test · This stream only"; a stats
      label shows them as latest, but the all-time top donation does not change.
- [ ] **Going live clears them**: go live after being offline for more than 15 minutes. The test entries are gone from
      the latest labels and recent lists.
- [ ] **Fix a real event**: pick a real follow or tip on Stream Data, change the name, **Save**: the label and event
      list on the overlay update. **Remove this event**: the totals go down by it.
- [ ] **Reset mode**: set **Only by hand**, stop and start the stream after 15 minutes: this stream's totals are kept.
      Set it back.
- [ ] **Companion events card**: on the phone or tablet, open Chat. Follows, subs, tips and raids from every platform
      show in the events card (beside chat on the tablet, a strip on the phone), newest first.
- [ ] **Companion side menu**: the hamburger opens the menu; picking a section closes it. On the tablet, **Keep menu
      open** keeps it beside the page.

### 5. While live: Fourthwall

These can only be confirmed with a real shop. Small real amounts are enough.

- [ ] **Donation** with a name: it shows in the feed and alert, and counts in top spenders.
- [ ] **Donation with the name left blank**: it shows as "Anonymous". Note whether `%isAnonymous%` is true.
- [ ] **Unpaid donation**: start a donation and leave at checkout. Nothing shows in the feed or alerts. Note whether
      Fourthwall sent anything at all (the card's last delivery).
- [ ] **Order**: buy something cheap. The **Order Placed** trigger runs and it shows as a merch alert.
- [ ] **Gift purchase and draw**: buy a stream gift. **Gift Purchase** runs. When the draw starts, the action posts the
      entry command; type `!enter` from a viewer account. When it ends, **Gift Draw Ended** posts the winners.
- [ ] **Claimed gift**: the winner claims it. It shows as "redeemed a gift" and does not count as money a second time.
      Note the order kind in the trigger's variables.
- [ ] **Product update**: edit a product's description in Fourthwall. **Product Updated** runs, and the Products
      widget shows the change.
- [ ] Optional: a samples order. It is not counted as money; note the order kind.
- [ ] **Catch-up**: wait one catch-up interval (10 minutes by default) after the last event. No event runs a second
      time, so Fourthwall's event list and its webhooks use the same ids.

### 6. Ending the stream

- [ ] Before stopping, check **Credits** and the Shopify merch counter still hold this stream's entries, even if a
      platform dropped out and came back during the stream.
- [ ] Stop the stream. Each platform's **stream offline** trigger runs.
- [ ] Fourthwall no longer shows you as live.

### 7. Afterwards

- [ ] Delete the "Cuebot test" and "Bonk" rewards on Twitch and Kick (from Cuebot, so it is also a delete test), and
      any rewards the mod made.
- [ ] Turn off or delete the test actions so a later redeem does not post test messages.
- [ ] Write down what failed or looked odd, with the time. Leave out stream keys, tokens and emails.

## Automated live tests

The normal test suite never touches the network. A separate set of **opt-in** tests drives the real
services end to end through Cuebot's own modules and action engine, exactly as the app does. They are listed in the
same order as their setup sections below: platforms first, then OBS and services, then other apps, then devices,
and last Python and the community gallery.

| Suite | What it checks | Needs |
| --- | --- | --- |
| `Cuebot.LiveTests` › Twitch chat | Sign-in (device code), EventSub connects, a Helix chat message comes back as a `channel.chat.message` event, `!cuebottest` → command trigger → action → chat reply | Twitch client ID |
| `Cuebot.LiveTests` › Twitch going live | Cuebot starts the stream in OBS → `obs.streamStarted`, Twitch `stream.online` and the online trigger's chat message, healthy output for the configured duration, stop → `obs.streamStopped` and Twitch `stream.offline` | Twitch client ID + stream key, OBS, streaming enabled |
| `Cuebot.LiveTests` › YouTube API | Device-code sign-in (approved once), connection and channel info; the chat stream reaches YouTube (a made-up chat id, 5 units); with `CUEBOT_LIVE_YOUTUBE_CHAT=1` while live: a sent message comes back through the chat stream | Google OAuth client ID + secret; for chat a live broadcast |
| `Cuebot.LiveTests` › Kick API | OAuth sign-in (browser, once), the official API reads the channel, a chat message sent through the API comes back through the real-time (Centrifugo) chat as `kick.chatMessage` | Kick app Client ID + Client Secret |
| `Cuebot.LiveTests` › YouTube / Kick | The platform's ingest accepts a stream Cuebot starts and stops: live, data flowing, no reconnects, no dropped frames | Stream key (and Kick ingest URL), OBS, streaming enabled |
| `Cuebot.LiveTests` › Rumble | The Live Stream API URL works (channel name, follower count); when streaming is enabled: Cuebot goes live on Rumble via OBS → `rumble.streamOnline` from the API, the live chat attaches, stop → `rumble.streamOffline` | Rumble API URL; for going live also the Rumble ingest URL + stream key, OBS, streaming enabled |
| `Cuebot.Obs.Tests` › `LiveObsTests` | Scenes, sources, text, events and a trigger → action → OBS round trip against a running OBS (creates and removes "Cuebot Test" scenes) | OBS |
| `Cuebot.LiveTests` › Webhook relay | A custom webhook posted to the relay's public address fires its trigger; a wrong hook token is rejected | A deployed relay |
| `Cuebot.LiveTests` › Services | Streamlabs, StreamElements, VTube Studio and Voicemod connect and answer; nothing reaches viewers | Each service's token or key; VTube Studio and Voicemod running |
| `Cuebot.LiveTests` › Donations | TipeeeStream, DonorDrive, TreatStream and Pally.gg connect and answer | Each service's key or id |
| `Cuebot.LiveTests` › StreamLoots / Crowd Control | Read-only connections stay open; nothing is sent | Alert widget URL; overlay URL |
| `Cuebot.LiveTests` › Streamlabs Desktop | Scenes, sources, filters, groups, transforms, mutes, studio mode on a scratch scene | Streamlabs Desktop with its API token |
| `Cuebot.LiveTests` › Imported Streamer.bot setup | A real Streamer.bot export imported and run against OBS and Streamlabs Desktop | OBS and Streamlabs Desktop |
| `Cuebot.LiveTests` › Meld Studio / PolyPop | Meld: WebChannel handshake, scene list, re-show the current scene, optionally toggle a named layer and restore it (the session update must come back). PolyPop: the WebSocket plugin connects to Cuebot and a test alert is delivered | Meld Studio with remote connections on; PolyPop with the WebSocket plugin |
| `Cuebot.LiveTests` › Elgato | Lights (brightness step and back), Camera Hub / Facecam controls, Elgato Studio detected | A light's address, a webcam or the Elgato apps |
| `Cuebot.LiveTests` › Wave Link | Version and port detection, channels and mixes, a request round trip, optionally a channel mute toggled and restored | Elgato Wave Link 3.x or 1.x/2.x on the same PC |
| `Cuebot.LiveTests` › GoXLR | Status load, faders and volumes, a ping, optionally a fader mute toggled and restored through the utility's patches | The GoXLR Utility with a GoXLR or GoXLR Mini |
| `Cuebot.LiveTests` › MIDI | Port listing (WinMM / ALSA sequencer); optionally notes, a controller and SysEx sent to an output, a loopback round trip through the MIDI Message trigger variables, and learning a control you press | Nothing for the listing; a MIDI output, a loopback cable (loopMIDI, Midi Through) or a controller for the rest |
| `Cuebot.LiveTests` › Stream Deck over USB | Direct HID (no Elgato software): serial and firmware read, brightness changed, a test image drawn on every key, then the direct USB service: Connected/Info events, Set Title / Set Background / Show Ok by default button id through the hub, turning it off fires Disconnected; the deck is left reset at 60 % brightness. Optionally waits for a key press | Linux with a Stream Deck (tested on an XL) that no other program holds |
| `Cuebot.LiveTests` › Game controllers | SDL3 loads and starts on its own thread, connected controllers are listed, optionally the first input arrives as a controller event | Optional: any game controller (works with none connected) |
| `Cuebot.LiveTests` › Voice control | Text-to-speech says "start the countdown", the audio is fed to voice control as a microphone, and Whisper (and on Windows also Windows Speech Recognition) must fire the Voice Control Command and Dictation triggers. Downloads a Whisper model on the first run | A local TTS voice (Windows SAPI or espeak-ng); about 32 MB download |
| `Cuebot.LiveTests` › Assistant AI CLIs | Each installed AI app finds an action through Cuebot's tool and cannot read a secret file | Codex, Claude Code, Grok CLI or Antigravity CLI, signed in |
| `Cuebot.Scripting.Tests` › Python | The real Python worker: arguments, host calls, `print` capture, tracebacks, timeouts | A Python interpreter |
| `Cuebot.LiveTests` › Community gallery | With `CUEBOT_LIVE_GALLERY=1`: lists github.com/TechDaddyKB/cuebot-gallery, downloads every item and its preview (size and SHA-256 checked against the index) and imports each into throwaway stores | Nothing (public, read only) |

Every test **skips** unless its settings are present, so CI and normal `dotnet test` runs are unaffected. The
`Cuebot.LiveTests` suite additionally runs only when `CUEBOT_LIVE_TESTS=1` is set by the caller (the runner scripts
do this; it is never read from `live.env`), so having a filled-in `live.env` can't make an ordinary `dotnet test`
of the solution go live. To run that suite directly, set `CUEBOT_LIVE_TESTS=1` yourself.

## Setup

1. Copy [`tests/Cuebot.LiveTests/live.env.example`](../tests/Cuebot.LiveTests/live.env.example) to `~/.cuebot/live.env` (on Windows
   `%USERPROFILE%\.cuebot\live.env`) and fill in what you want tested. The file stays outside the repository;
   `live.env` is also git-ignored. Stream keys are only ever handed to OBS and are never logged.
2. **Twitch app**: register one at <https://dev.twitch.tv/console> with category *Chat Bot*, client type
   **Public**, redirect `http://localhost`, and put its Client ID in `CUEBOT_LIVE_TWITCH_CLIENT_ID`.
3. **OBS**: enable the websocket server (Tools → WebSocket Server Settings) and create a scene for test
   streams, e.g. "Cuebot Dev Testing" showing a card that says it is an automated test. Name it in
   `CUEBOT_LIVE_OBS_SCENE`. Turn **Enhanced Broadcasting** (Settings → Stream → multitrack video) off in the profile
   the tests use: the tests stream to a custom RTMP server, and with it on OBS 31+ stops at a "Missing config. Do you
   want to continue streaming without Multitrack Video?" prompt, so `obs.streamStarted` never arrives. OBS reads the
   setting when it starts, so changing it through obs-websocket or switching profiles is not enough; use a profile
   with it off (e.g. a separate "Cuebot Dev Testing" profile) and restart OBS. The tests switch back to the scene OBS
   was showing and restore its stream settings afterwards.
4. **Platforms**: set each stream's title to something like "dev testing" beforehand; the tests stream
   whatever title the platform has. For YouTube use a reusable **stream key**, not OBS's "Connect Account"
   (that needs the Manage Broadcast dialog), and consider making it Unlisted.
5. Going live is public, so nothing streams until you set `CUEBOT_LIVE_STREAM=1`.

### YouTube API

Create an OAuth client of type **TVs and Limited Input devices** in your own Google Cloud project (YouTube Data
API v3 enabled; steps in `src/Cuebot.YouTube/YOUTUBE.md`) and put its ID and secret in
`CUEBOT_LIVE_YOUTUBE_CLIENT_ID` / `CUEBOT_LIVE_YOUTUBE_CLIENT_SECRET`. The first run prints a device code (also in
`<data folder>/youtube/sign-in.txt`) and waits up to five minutes for approval; the sign-in is kept for later runs.
The read-only test costs a few quota units. The chat round trip (`CUEBOT_LIVE_YOUTUBE_CHAT=1`) needs a broadcast
that is live (started by you, or by the YouTube going-live test) and posts one visible "dev testing" message
(50 units).

### Kick

Create a Kick app (kick.com → Settings → Developer), register the redirect URL `http://localhost:47582/callback`
(or set `CUEBOT_LIVE_KICK_REDIRECT_PORT` and register that port instead), and put its Client ID and Client Secret
in `CUEBOT_LIVE_KICK_CLIENT_ID` / `CUEBOT_LIVE_KICK_CLIENT_SECRET`. The first run opens the browser for the OAuth
sign-in; the tokens are kept in `CUEBOT_LIVE_DATA/kick/kick.json` for later runs. The real-time chat uses Kick's
unofficial website websocket (see `src/Cuebot.Kick/PROTOCOL.md`); if kick.com blocks the automatic channel-id
lookup, set `CUEBOT_LIVE_KICK_CHANNEL_ID` and `CUEBOT_LIVE_KICK_CHATROOM_ID`. The lookup goes through Cloudflare
and is often blocked; open `https://kick.com/api/v2/channels/<your slug>` in a browser and copy `id` and
`chatroom.id`. The sign-in URL is also printed, in case the browser that opens is not the one you are signed in to.

### Rumble

Put your Live Stream API URL (rumble.com → Account → Live Stream API; it contains a private key) in
`CUEBOT_LIVE_RUMBLE_API_URL`. That alone runs the read-only test. For the going-live test also set
`CUEBOT_LIVE_RUMBLE_RTMP_URL` and `CUEBOT_LIVE_RUMBLE_STREAM_KEY` from Rumble's stream setup page. Rumble's API
reports a stream going live or ending with a delay, so that test allows up to five minutes for each.

**The stream and the API key must belong to the same owner.** Rumble API keys are scoped to either your user
profile or one of your channels (the API response's `type` field says which). In the stream setup (Live Streams →
Edit → Settings → *Channel*) pick that same profile or channel, and set Visibility to Public. Otherwise Rumble
accepts the stream (the dashboard shows it LIVE) but the Live Stream API never lists it, so no
`rumble.streamOnline` event or chat arrives. With a **static stream key**, Rumble starts every session as a new stream
built from the key's template (Live Streams → Templates / Static Stream Keys), so set the channel and visibility on the
template itself: editing one stream only fixes that session. The live
chat endpoints Cuebot uses are unofficial (see `src/Cuebot.Rumble/PROTOCOL.md`); if the API works but the chat
never attaches, Rumble has probably changed them.

### Webhook relay

Deploy the relay once (`services/relay/setup.ps1` or `services/relay/setup.sh`, see `services/relay/README.md`) and put the three values it prints in
`CUEBOT_LIVE_RELAY_URL`, `CUEBOT_LIVE_RELAY_CONNECT_TOKEN` and `CUEBOT_LIVE_RELAY_ROUTE_SECRET`. `RelayLiveTests` connects to it,
posts a custom webhook to the public URL with a throw-away hook, checks the trigger fires with the posted fields, and
checks that a wrong hook token is rejected in Cuebot. Nothing reaches viewers.

### Streamlabs, StreamElements, VTube Studio, Voicemod

`ServicesLiveTests` connects to each service whose setting is filled in, checks it answers, and disconnects;
nothing reaches viewers. Streamlabs needs `CUEBOT_LIVE_STREAMLABS_SOCKET_TOKEN` (socket) and, for the read-only REST
test, `CUEBOT_LIVE_STREAMLABS_ACCESS_TOKEN` (from "Connect with Streamlabs" with your own app; optional
`CUEBOT_LIVE_STREAMLABS_POINTS_USER` / `_POINTS_CHANNEL`). A wrong socket token shows what the server does on refusal
(CONNECT_ERROR, close or silence), and the status says which Socket.IO version connected. StreamElements
`CUEBOT_LIVE_STREAMELEMENTS_JWT`, Voicemod (running) `CUEBOT_LIVE_VOICEMOD_API_KEY`. VTube Studio runs with
`CUEBOT_LIVE_VTS=1` and the API turned on (Settings → "Start API"); the first run waits up to two minutes for you to
click **Allow** on VTube Studio's plugin popup, and the plugin token is kept for later runs.

### TipeeeStream, DonorDrive, TreatStream, Pally.gg

`CharityLiveTests` connects to each of these whose variable is set, checks it answers and disconnects; nothing reaches
viewers. TipeeeStream needs `CUEBOT_LIVE_TIPEEESTREAM_API_KEY` (optional `CUEBOT_LIVE_TIPEEESTREAM_USERNAME`).
DonorDrive needs only a public `CUEBOT_LIVE_DONORDRIVE_PARTICIPANT_ID` (Extra Life by default; `CUEBOT_LIVE_DONORDRIVE_TEAM=1`
for a team id, `CUEBOT_LIVE_DONORDRIVE_BASE_URL` for another DonorDrive charity) and makes two or three requests.
TreatStream needs `CUEBOT_LIVE_TREATSTREAM_TOKEN` (an access token from signing in on the Donations page) and
`CUEBOT_LIVE_TREATSTREAM_CLIENT_ID` (your TreatStream app). Pally.gg needs `CUEBOT_LIVE_PALLY_API_KEY`; the test also asks
Pally's server to echo a sample tip and checks it arrives as a test campaign tip. Last run: 2026-12-28, TipeeeStream and
Pally.gg pass.

### Cloud voices, heart rate, Discord

`AccountServicesLiveTests` runs each service whose variables in `live.env.example` are set. A voice test lists the voices
and speaks one short sentence, which uses a few dozen characters of the account. Pulsoid and HypeRate wait a minute for
one reading, so the monitor (or the app's simulation) has to run. The Discord webhook test posts one message, edits it
and deletes it: use a private channel. The Discord bot test only connects and reads the bot's servers.
Last run: 2026-12-28, the Discord webhook and TTS Monster pass. The others had no account yet.

### StreamLoots, Crowd Control

`InteractiveLiveTests` connects read-only and disconnects; nothing is sent. StreamLoots needs
`CUEBOT_LIVE_STREAMLOOTS_ALERT_URL` (your Alerts widget URL); the test keeps the alerts stream open through one 30 s
keep-alive. StreamLoots opens the stream for any id, so the test proves the endpoint, not your id: click **Test** on
the StreamLoots alerts page while Cuebot is connected to see a real alert arrive. Crowd Control needs
`CUEBOT_LIVE_CROWDCONTROL_OVERLAY_URL` (Overlays & Assets in the Crowd Control app); it passes only when Crowd Control
accepts the overlay key for the private topic.

### Streamlabs Desktop

`StreamlabsDesktopLiveTests` (nothing goes live) run with `CUEBOT_LIVE_SLOBS_TOKEN` = the API token from Streamlabs
Desktop's Settings → Remote Control → Show details (`CUEBOT_LIVE_SLOBS_HOST` / `_PORT` for another PC; default
127.0.0.1:59650). One test adds a temporary scene, switches to it and back (checking the scene changed events), toggles
a source twice and removes the scene; `CUEBOT_LIVE_SLOBS_RECORD=1` also records for 3 s. The other builds a scratch
scene (colour sources, a filter, a folder) and runs every visibility, filter, group, transform, settings and mute
command on it, then removes it. A third (added 2026-11-11, not run live yet) reads stream health and scene
collections, toggles studio mode and puts it back, shows a notification, and checks the studioModeChanged event.
Last run: Streamlabs Desktop 1.22.2, 2026-10-28, the first two pass. Streamlabs Desktop limits
how often `ScenesService.getScenes` may be called, so Cuebot reloads only the scene a command or event touches.

### Imported Streamer.bot setup

`StreamerBotSetupLiveTests` imports the real Streamer.bot setup used by Cuebot.UiTests' `StreamerBotSetupBehaviourTests`
(`tests/Cuebot.UiTests/TestData/streamerbot-exported-setup.sb`) through the Import page's path and runs its OBS and
Streamlabs Desktop parts against the real apps: "E2E Follow alert" shows "Follow Alert" in the OBS scene "Alerts", waits
3 s and hides it (the test watches the item and checks the timing); "E2E Stream online" switches OBS and Streamlabs
Desktop to "Starting Soon" and appends a line to a file in the test's data folder. It needs `CUEBOT_LIVE_E2E=1`,
`CUEBOT_OBS_PASSWORD` (OBS) and `CUEBOT_LIVE_SLOBS_TOKEN` (Streamlabs Desktop), with both apps running. Missing scenes
and the source (a small colour source) are created and removed afterwards, an existing "Follow Alert" gets its
visibility back, and both apps return to the scene they were on. Nothing streams or records; chat steps are captured,
not sent. Run it with `CUEBOT_LIVE_E2E=1 bash tools/run-live-tests.sh StreamerBotSetupLiveTests`. Last run: OBS 33 and
Streamlabs Desktop 1.22.2, 2026-10-28, passes.

By hand with OBS 33.0.3 on Windows 11, 2026-12-28: 95 of 99 OBS steps worked and 49 triggers fired. Starting a stream was
left out on purpose; the caption, plugin request and source list steps only showed their error.

Monitoring, measured with OBS 33.0.3 and obs-websocket 5.7.6 on 2026-12-28 by listening to a recording: a request for
`MONITOR_ONLY` gives `MONITOR_AND_OUTPUT`, and the sound is in the recording at full level. With all six audio tracks off
and monitoring on, the recording is silent and the sound still goes to the monitoring device. OBS keeps both across a
restart. `InputAudioMonitorTypeChanged` never says `MONITOR_ONLY` there. Not measured: a real stream, and other kinds of
sources. Cuebot's **MonitorOnly** on OBS 33 is built on this, but the finished step has not run against a real OBS yet.

### Meld Studio, PolyPop

`StreamAppsLiveTests` (nothing goes live). **Meld Studio** runs with `CUEBOT_LIVE_MELD=1`: turn on Settings →
Advanced → WebChannel Server → "Allow remote connections" (Meld listens on 13376; `CUEBOT_LIVE_MELD_HOST` for another PC). The test
connects, checks the scene list and re-shows the current scene; with `CUEBOT_LIVE_MELD_LAYER=<layer name>` it also
toggles that layer, waits for Meld's session update and restores it. **PolyPop** runs with `CUEBOT_LIVE_POLYPOP=1`:
install the community WebSocket plugin, add a WebSocket source with its default Port 38031 (or `CUEBOT_LIVE_POLYPOP_PORT`) and a
WebSocket Alert named `Cuebot Test` (or `CUEBOT_LIVE_POLYPOP_ALERT`). Cuebot listens and waits up to 90 s for the
plugin (it retries every 5 s), then sends the alert with `<message>` = "dev testing".

### Elgato lights, Camera Hub, Elgato Studio

`ElgatoLiveTests` (nothing goes live). **Lights** run with `CUEBOT_LIVE_ELGATO_LIGHT_IP=<ip>` (Key Light, Key Light
Air/Mini, Ring Light or Light Strip on the same network; Control Center does not need to run): the test adds the light
by address, checks accessory info and state, polls, moves brightness one step and back (checking the Brightness Changed
event), then sends one mDNS query and only reports what it finds (multicast is often blocked). **Camera Hub** runs with
`CUEBOT_LIVE_CAMERAHUB=1`: on Linux plug in a Facecam (or any UVC webcam; the user must be in the `video` group) and
the test reads its controls and writes the brightness back unchanged; on Windows/macOS start Camera Hub and the test
only checks that Cuebot detects the app. **Elgato Studio** runs with `CUEBOT_LIVE_ELGATO_STUDIO=1`: start the app; the
test checks that Cuebot detects it. Camera Hub and Studio have no public control API (see `src/Cuebot.Elgato/PROTOCOL.md`).

### Elgato Wave Link

`WaveLinkLiveTests` runs with `CUEBOT_LIVE_WAVELINK=1` while Wave Link 3.x or 1.x/2.x runs on the same PC (Windows or
macOS; on Linux the service reports "Wave Link is not available on Linux" and the test fails on purpose). Cuebot finds
the port itself (Wave Link 3: `ws-info.json`, then 1884-1893; 1.x/2.x: 1824-1834); `CUEBOT_LIVE_WAVELINK_PORT` pins
one. The test checks the detected API, the channel and mix lists and a request round trip; with
`CUEBOT_LIVE_WAVELINK_CHANNEL=<channel name>` it also mutes that channel, waits for the state to change and restores it.
Level meters are not exercised.

### GoXLR

`GoXlrLiveTests` runs with `CUEBOT_LIVE_GOXLR=1` while the GoXLR Utility runs (Linux, Windows or macOS) with a GoXLR or
GoXLR Mini plugged in. It connects to `localhost:14564` (`CUEBOT_LIVE_GOXLR_HOST` / `CUEBOT_LIVE_GOXLR_PORT` override
that), loads the status, checks the four faders and pings; with `CUEBOT_LIVE_GOXLR_FADER=<A-D or a channel name>` it
also toggles that fader's mute, waits for the utility's status patch and restores it.

### MIDI

`MidiLiveTests` (nothing goes live). `CUEBOT_LIVE_MIDI=1` lists the MIDI In and Out ports the real backend sees (WinMM on
Windows, the ALSA sequencer on Linux) or prints why MIDI is unavailable. `CUEBOT_LIVE_MIDI_OUT=<output name>` opens that
output and sends a quiet Note On/Off (velocity 1), All Notes Off and a SysEx Identity Request (on Windows "Microsoft GS
Wavetable Synth" always exists; opening it can take seconds). `CUEBOT_LIVE_MIDI_LOOPBACK_IN=<input name>` (with
`CUEBOT_LIVE_MIDI_LOOPBACK_OUT=<output name>`, default the same name) needs a loopback: on Windows a loopMIDI port, on
Linux `Midi Through Port-0` (snd-seq-dummy) for both; it sends a Control Change and a SysEx and checks the MIDI Message
variables and event matching. `CUEBOT_LIVE_MIDI_IN=<input name>` opens a real controller and waits 30 s for you to
press a key, pad or knob (learn mode). Port names are printed by the listing test.

### Stream Deck over USB

`StreamDeckHidLiveTests` runs with `CUEBOT_LIVE_STREAMDECK_HID=1` on Linux with a Stream Deck plugged in (direct USB
mode, no Elgato software; tested on an XL). It finds the deck through sysfs, opens its `/dev/hidrawN`, reads the serial
(feature report 0x06, compared with sysfs) and firmware (0x05), sets the brightness to 20, 100 and 70 %, draws a
numbered, coloured test image on every key (white corner top-left: check the orientation) and then runs the direct USB
service end to end (Connected and Info events, Set Title / Set Background / Show Ok on the default button ids through
the hub, 0 keys for an unknown id, turning the mode off fires Disconnected). The deck is always left reset (boot screen)
at 60 % brightness. Nobody has to press anything; `CUEBOT_LIVE_STREAMDECK_HID_PRESS=1` also waits 30 s for a key press.
Close StreamController or OpenDeck first: they detach the kernel HID driver, and the test then fails with "No usable
Stream Deck". Without seat access to `/dev/hidraw*` install `packaging/linux/70-cuebot-streamdeck.rules`.

### Game controllers

`ControllerLiveTests` runs with `CUEBOT_LIVE_CONTROLLER=1` (Windows or Linux; nothing goes live, nothing rumbles or
changes colour). It loads the real SDL3 library, starts it on its own thread and lists every connected controller (name,
type, GUID, USB ids, rumble/LED capability, battery) in the test output; with no controller plugged in it still checks
that SDL starts and reports "No controllers connected". With `CUEBOT_LIVE_CONTROLLER_WAIT_SECONDS=<n>` it also waits up
to n seconds for any button press, stick movement past half way or D-pad/hat direction and checks that it arrived as a
controller event; nothing is asked on screen, so press something on the controller once the test starts. On Linux,
PlayStation/Switch lights and rumble need hidraw access (`steam-devices` / `game-devices-udev` udev rules); see
`src/Cuebot.Controllers/PROTOCOL.md`.

### Voice control

`VoiceControlLiveTests` runs with `CUEBOT_LIVE_VOICE=1`. No microphone is used: the speech module's own TTS (Windows
SAPI voices, or espeak-ng on Linux) speaks "start the countdown", and the clip is played into voice control in 20 ms
blocks at real-time speed, like a microphone. The Whisper test downloads its model once (default Tiny English,
32 MB; pick another with `CUEBOT_LIVE_VOICE_MODEL=base.en-q5_1` etc.) into `CUEBOT_LIVE_DATA/voicecontrol-whisper/models`
and checks the SHA-256. The Windows Speech Recognition test only runs on Windows with an installed recogniser
language. On Linux this is also the check that the bundled whisper.cpp libraries load (glibc 2.34+, libgomp).

`Whisper_hears_the_wake_word_and_the_request` says "Hey Cuebot, …" the same way (default model Base English, 60 MB) and
checks that a built-in function answered. Set `CUEBOT_LIVE_VOICE_CLIPS` to a folder of WAV recordings of the wake word with a
request, such as "Hey Cuebot, what time is it?", to try real voices. `Claude_Code_answers_a_spoken_question`
(`CUEBOT_LIVE_AI_CLI=1`) asks the installed Claude Code questions the way the wake word does.

### Assistant AI CLIs

`AssistantCliLiveTests` runs with `CUEBOT_LIVE_AI_CLI=1` against the AI apps installed on this computer, with their own
sign-ins (each run uses a little of that subscription): Codex (`codex login`, Sign in with ChatGPT), Claude Code
(`claude`, signed in), Grok CLI (`grok`, signed in) and Antigravity CLI (`agy`, signed in; its tool gate runs the Cuebot app
built in this repository, so build `src/Cuebot.App` first). `CUEBOT_LIVE_OPENAI_API_KEY` runs the OpenAI API-key provider:
it lists the actions, and a delete request must come through Cuebot's Approve step before the action is gone. A real Cuebot MCP server starts on a random port with one action. Per app: the AI must find that
action through Cuebot's tool, and it must not be able to read a file with a random secret in its working folder (only
a file or shell tool could produce the secret). An app that is installed but not signed in is skipped with a note.

## Running

```powershell
./tools/run-live-tests.ps1
```

```bash
tools/run-live-tests.sh
```

Pass a name fragment to run a subset, e.g. `./tools/run-live-tests.ps1 -Filter Kick`. Reports (`.trx` and
console logs) go to `artifacts/live-tests/`.

**First run:** the Twitch tests open the device-activation page in your browser and wait up to five minutes
for you to approve "Cuebot" (the code is also written to `<data folder>/sign-in.txt`). The sign-in is kept in
`CUEBOT_LIVE_DATA` (default: `<temp>/cuebot-live-tests`), so later runs, including unattended ones, need no
approval. To revoke it, delete that folder and disconnect the app on <https://www.twitch.tv/settings/connections>.

## Unattended runs

With the env file filled in and the Twitch sign-in approved once, the runner needs no interaction, so it
can run from Task Scheduler / cron. Keep in mind:

- Every Twitch go-live sends your followers a notification. Schedule sparingly.
- Each test stream lasts `CUEBOT_LIVE_STREAM_SECONDS` (default 60) and each platform is streamed once per run.
- The tests point OBS at each platform with a custom RTMP server and restore your previous OBS stream
  settings afterwards. If a run is killed mid-stream, check OBS's Settings → Stream.
- OBS must be running with the websocket enabled; the scene named in `CUEBOT_LIVE_OBS_SCENE` must exist.
