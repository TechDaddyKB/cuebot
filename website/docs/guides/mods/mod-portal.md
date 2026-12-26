# The mod portal

The mod portal lets your moderators help with your stream from anywhere: from their phone or their browser, without
being at your computer. You decide what each mod may do. They might run actions, change chat commands, set up sound
alerts, or more. For example: your mod Riley adds a `!socials` command while you play, and you approve it with one
click.

Your mods don't need Cuebot. They need a browser (or the [phone app](phone-app.md#for-mods)) and a Google, Twitch or
Discord account.

!!! tip "Where to find it"
    **Chat** (left rail) › **Mod portal**. The cards are **Let your mods help from anywhere**, **Invite a mod**,
    **Mods**, **Recent changes by mods** and **Roles**. Or press ++ctrl+k++ and type "mod portal".

![The Mod portal page: an open invite, two mods with their roles, a change waiting for approval](../../assets/screens/page-mod-portal.png)

## How it works

1. On **Chat › Mod portal**, open the **Let your mods help from anywhere** card and switch **Mod portal** on.
   Cuebot stays connected to the portal relay while it runs.
2. Make an **invite**: open the **Invite a mod** card, choose a **Role** and click **Make invite link**.
3. Send the link to your mod privately.
4. The mod opens it and signs in with Google, Twitch or Discord, and gets the role you chose. (In a browser, or in
   the [phone app](phone-app.md#for-mods): see [Invites](#invites).)
5. The link is used up. Their browser remembers them, so next time they just open
   `portal.techdaddydigital.com`. Every 30 days, or on a new device, they sign in again with the same account.

You can change a mod's role, pause them or remove them at any time. A change applies at once.

## Every setting

**Let your mods help from anywhere** card:

| Setting | What it does | Default |
|---|---|---|
| **Mod portal** (switch) | On: Cuebot stays connected to the portal relay, so your mods can reach it. Off: nobody can use the portal. | Off |
| **Assistant messages per mod per day** | How many messages each mod may send to [the Assistant](#the-assistant-for-mods). 0 turns the Assistant off for all mods. | 30 |

The card also shows the connection status, which sign-ins this copy of Cuebot offers, and **Your portal address**
(made from a key on your computer, not from your name).

**Invite a mod** card: see [Invites](#invites). **Mods** card: see [Managing your mods](#managing-your-mods).
**Roles** card: see [Roles](#roles).

## Managing your mods

On **Chat › Mod portal**, open the **Mods** card. Each mod has a row:

- **Name**: the name you see for this mod. Change it if you like. Under it: the account they signed in with, the day
  they joined, and their devices.
- **Role** and **Their changes**: what they may do, and whether their changes need your OK (see
  [Approving and undoing changes](#approving-and-undoing-changes)). **As the role says** uses the role's setting.
- **Paused**: switch it on and the mod can do nothing until you switch it off.
- **Must stay a Twitch mod** (for mods who signed in with Twitch): if you remove them as a moderator on Twitch, their
  access here is paused too, within a few minutes. If you make them a moderator again, it comes back by itself. While
  Cuebot cannot ask Twitch (you are signed out of Twitch, for example), nothing changes. This needs Cuebot's Twitch
  permission to read your moderators.
- **Sign out** signs this mod out on every device. They keep their role and can sign in again with their account
  straight away; to keep them out, switch on **Paused** or click **Remove**.
- **Remove** takes away their access; a new invite lets them back.

![The Mods card: each mod with Role, Their changes, Paused, Sign out and Remove](../../assets/screens/card-mods.png)

**Sign everyone out** signs every mod out on every device. They keep their role and sign in again with their account.

Each mod can be signed in on up to 5 devices. Signing in on a sixth signs out the one used least recently. Your
Cuebot takes up to 20 devices at once in total.

## Roles

Open the **Roles** card. Cuebot starts with three roles. You can rename them, change them, add your own with
**+ Role**, or **Delete** one. A role that is still given to a mod or an open invite can't be deleted: change those
first.

![The Roles card: each role with its name, highest level, changes, groups and permission tick boxes](../../assets/shots/mods/card-mod-portal-roles.png)

Each role has:

- **Name**;
- **Highest level**: which steps its mods may add, change or run (see the levels below);
- **Changes**: **Live**, **Live and tell me** or **Needs approval** (see [Approving and undoing changes](#approving-and-undoing-changes));
- a groups box: the action and command groups the role may use, like "Mod tools". Empty means **All groups**;
- tick boxes for what its mods may do, like **Run actions**, **Change commands**, **Upload sounds**,
  **See logs and connection status**, **Undo other mods' changes**, **Use the Assistant (on your AI account)** or
  **Channel point rewards (Twitch, Kick)**. The chat tick boxes are explained in [Chat for mods](chat.md#who-may-do-what).

The three roles you start with:

| | Standard Mod | Lead Mod | Tech Lead |
|---|---|---|---|
| Highest level | 1 | 3 | 4 |
| Commands | Create, change | Create, change, delete | Create, change, delete |
| Actions | Run | Create, change, delete | Create, change, delete |
| Overlays | No | Change | Change, add, delete |
| Changes | Need your approval | Live, and you get a notice | Live |
| Assistant | No | Yes | Yes |
| Channel point rewards | No | Yes | Yes |
| Logs and connection status | No | No | Yes |

The **level** decides which steps a mod may add or change (and which actions they may run):

| Level | Steps |
|---|---|
| 1 Basic | Chat messages, sounds, alerts, text-to-speech messages, delays, If and other logic |
| 2 Stream control | Scenes and sources, audio levels, raids, ads, polls, timeouts; also points, giveaways, media requests, Spotify and quotes |
| 3 Show-critical | Going live or ending the stream, bans, title and category; also turning actions, triggers or steps on and off, chat commands and timers, action queues, creating or deleting rewards, adding mods or VIPs, Shield Mode, clearing chat, input dialogs, and turning text-to-speech on and off |
| 4 Trusted tech | Variables, web requests, decks, MIDI, devices and other apps; also running another action, custom events and signals |

Triggers have levels too: a mod can only add or remove the kinds of triggers their level allows. Hotkeys, MIDI,
Stream Deck, webhooks, variables and device triggers are level 4.

**Never, for anyone:** steps that run code (C# or Python), run programs, read or write files, use the clipboard or
press keys and move the mouse, switch profiles or watchers, or send raw requests to OBS, Streamlabs Desktop, Meld and
VTube Studio (and OBS screenshots and stream or output settings). The same goes for file and clipboard triggers, and
for any step Cuebot has no rule for. Mods cannot add them, or run an action that has one. They also cannot change such
an action, or a command that starts one. And whatever a mod changes can never reach those steps, not even through a
variable: such a step refuses to run with what a mod set.

## What your mods see

Mods open `portal.techdaddydigital.com` on their phone or computer, or use the **Mods** section of the
[Cuebot phone app](phone-app.md#for-mods). They only see the pages their role allows:

| Page | What it does | Who (default roles) |
|---|---|---|
| **Home** | Quick buttons for the actions they may run, live activity (follows, subs, raids, tips), **Needs a yes** (Cuebot's questions, like switching the stream category to the game you play; see [Game categories](../platforms/game-categories.md)), and **Connections** (what is connected) | Everyone; **Needs a yes** for roles that may control the stream (Lead Mod, Tech Lead); **Connections** for roles with **See logs and connection status** (Tech Lead) |
| **Chat** | Your Twitch, YouTube, Kick and Rumble chat in one list, with delete, timeout, ban and the mod log (see [Chat for mods](chat.md)) | Everyone; chat modes and clear chat for Lead Mod and Tech Lead |
| **Assistant** | Ask your Assistant to set things up for them, with only what their role allows (see [The Assistant for mods](#the-assistant-for-mods)) | Lead Mod, Tech Lead (new portals; see below) |
| **Actions** | Run actions, and change or add them, with the steps their level allows. Actions are listed by group, and the step picker by category, both in alphabetical order | Everyone runs; Lead Mod and Tech Lead change |
| **Commands** | Add and change chat commands | Everyone |
| **Rewards** | Create, change and delete Twitch and Kick channel point rewards (see [Rewards](#rewards)) | Lead Mod, Tech Lead |
| **Sounds** | Play the sounds your actions use, on stream | Everyone |
| **Overlays** | Move, restyle, show and hide overlay layers, change widget settings and alert designs (see [Overlays](#overlays)) | Lead Mod changes; Tech Lead also adds and removes layers and overlays |
| **Uploads** | Upload sounds, pictures, GIFs and videos for your actions (see [Uploads](#uploads)) | Everyone uploads sounds; Lead Mod and Tech Lead also pictures and video |
| **Audio** | Volume and mute for your OBS audio sources (sources OBS reports as having no sound are left out) | Everyone |
| **Scenes** | Switch your OBS scene | Lead Mod, Tech Lead |
| **Queues** | Pause, resume or clear action queues. Needs **Scenes, raids, queues, TTS settings** and level 3 | Lead Mod, Tech Lead |
| **Text-to-speech** | Say something with your default voice and word filters; pause, skip or turn it off | Everyone says; Lead Mod and Tech Lead control |
| **My changes** | Their own changes, with Undo | Everyone |

On **Home**, a question under **Needs a yes** has two buttons: **Allow** (or the question's own word, like **Switch**)
and **Ignore**. **Always for this game** is only on your own strip in Cuebot. The portal also has a **Sign out** link.

![The mod portal's home page: a question that needs a yes, quick actions and live activity](../../assets/screens/portal-home.png)

In the action editor, steps above the mod's level are shown but locked, and the step list only offers the steps they
may add. Before running an action that can change the stream itself (end it, ban someone, change the title), the
portal asks the mod to confirm.

![Editing an action in the mod portal](../../assets/screens/portal-action-editor.png)

<div class="grid" markdown>

![The action list in the mod portal](../../assets/screens/portal-actions.png)

![The mod portal on a phone](../../assets/screens/portal-phone.png)

</div>

Everything a mod does is written to Cuebot's log with their name: scene switches, volume changes, sounds played,
text-to-speech. Each mod can press at most 30 such controls a minute.

!!! note "Good to know"
    - Scenes and audio work with OBS (not yet with Streamlabs Desktop or Meld Studio).
    - **Sounds** lists the sound files your **Play sound** steps use, in the groups the role may use. Files whose name
      is a `%variable%`, or that no longer exist, are left out. Mods cannot play any other file.
    - To **run** an action, a mod needs the level of its riskiest step, the same as for changing it. A Standard Mod
      can run an action that only sends chat messages, but not one that changes the title. Actions with code,
      program or file steps never run from the portal. The portal marks the actions a mod can't run. To keep an
      action away from a role altogether, put it in a group the role cannot use (the groups box on the role).

## The Assistant for mods

Mods can ask your [Assistant](../ai/assistant.md) to set things up for them on the **Assistant** page, in their own
words: *"Make a channel point redeem called Bonk that plays this sound."* They can attach a sound, picture or video to
the message. It is uploaded the usual way (see [Uploads](#uploads)), and the Assistant uses it in the step it builds.

![The Assistant in the mod portal: a mod asks for a Bonk redeem with a sound attached; the Assistant creates the reward and the action, then asks before playing it on stream](../../assets/screens/portal-assistant.png)

The Assistant can only do what the mod's role allows:

- It works through the same requests as the portal's own pages, and Cuebot checks each one against the mod's role:
  the level, the groups, uploads only for files, and never code, programs or files on your computer. If the role
  says changes need your approval, the Assistant's changes wait for it too.
- Its tools cover actions, commands, channel point rewards (if the role has them), the step and trigger list,
  uploads, the mod's own role, and their own changes. It cannot touch your settings, sign-ins, overlays, scenes, or
  anything else.
- Before it deletes something or runs an action on stream, the mod gets **Approve** and **Deny**.
- Everything it changes is listed under the mod's name in **Recent changes by mods**, with Undo, like their other changes.

Each mod has their own conversation, separate from yours and from other mods'. It is kept until Cuebot closes, or
until an hour after they last used it.

**It runs on your AI.** The Assistant uses the AI you set up on the [Assistant page](../ai/assistant.md), so your mods'
messages count against your AI account or API key. Two mods' answers are worked on at a time, and each mod can send
**30 messages a day** by default. The count starts again at midnight UTC, and it is kept when Cuebot restarts. To
change the number, open the **Let your mods help from anywhere** card and set **Assistant messages per mod per day**;
0 turns the Assistant off for all mods.

!!! note "Turning it on"
    New portals give **Use the Assistant (on your AI account)** to Lead Mod and Tech Lead. If your portal was set up
    before this feature, no role has it yet: tick it on the roles you want (open the **Roles** card).

!!! tip "Channel point redeems"
    A redeem is a reward plus an action. If the mod's role can manage rewards (see [Rewards](#rewards)), the
    Assistant creates the reward too. Otherwise it attaches the action to an existing reward by its exact title.

## Rewards

Mods whose role has **Channel point rewards (Twitch, Kick)** get a **Rewards** page with your Twitch and Kick channel
point rewards. They can add a reward, and change or delete the ones Cuebot made. Twitch and Kick only let the app that
made a reward change it, so rewards you made on their websites are listed but read-only.

<div class="grid" markdown>

![The Rewards page in the mod portal: Kick and Twitch rewards with how many of 50 are used](../../assets/screens/portal-rewards.png)

![Changing a Twitch reward in the mod portal: title, prompt, cost, colour, limits and cooldown](../../assets/screens/portal-reward-editor.png)

</div>

- Each platform shows how many rewards are used out of its limit: **50 per channel** on both Twitch and Kick, enabled
  and disabled together. At 50, mods cannot add more until one is deleted.
- Twitch rewards also have a cooldown and per-stream limits; Kick rewards do not.
- Reward changes follow the mod's role like everything else: live, live with a notice, or waiting for your approval.
  They are listed in **Recent changes by mods** with Undo. Undoing a new reward deletes it; undoing a delete makes the
  reward again (with a new id, so Cuebot keeps its counters apart).
- Custom Power-ups (bits) are not in the portal: Twitch does not let apps change them.

New portals give this permission to Lead Mod and Tech Lead. If your portal was set up before, tick **Channel point
rewards (Twitch, Kick)** on the roles you want (open the **Roles** card).

## Uploads

Mods can upload files for your alerts and actions on the **Uploads** page, and then pick them in a step.

![Uploading a sound in the mod portal](../../assets/screens/portal-uploads.png)

| Kind | Mods can send | Cuebot keeps | Limits |
|---|---|---|---|
| Sound | MP3, WAV, Ogg (Vorbis or Opus), FLAC, AAC/M4A, or the sound of an MP4 or WebM | MP3 (192 kbit/s, stereo) | 25 MB, 60 seconds |
| Picture | PNG, JPEG, WebP (up to 8192 × 8192 pixels) | PNG (up to 4096 pixels a side); an animated WebP stays an animated WebP | 15 MB |
| GIF | GIF | Animated WebP (up to 1280 pixels a side); a GIF with one picture becomes PNG | 15 MB, 30 seconds, 1500 frames |
| Video | MP4 or MOV, WebM or Matroska, with H.264, HEVC, VP8 or VP9 (transparency is kept), up to 4096 × 2304 | WebM (VP9, Opus sound), up to 1920×1080 and 60 frames a second | 200 MB, 2 minutes |

**Nothing a mod uploads reaches your computer as it was sent.** Cuebot looks at the file's first bytes (never its
name) and refuses anything it does not recognise: SVG, web pages, scripts, archives, programs. Then it decodes the
file completely and makes a new one from the pictures and sound alone, with no names, tags or other data from the
original. A file with something hidden in it comes out as a plain sound or picture, or not at all. The checks run
one file at a time in a separate program with time and memory limits, at low priority so your stream does not
notice.

- Uploads follow the mod's change setting. A Standard Mod's upload waits under **Waiting for your approval**: press
  **Open** to see or hear the cleaned file first, then **Approve** or **Reject**.
- In the action editor, **Play sound** offers the uploaded sounds as a list, and **Play sound from folder** offers one
  choice, **All uploaded sounds**. **Set image source file** and **Set media source file** (OBS steps, level 2) offer
  the uploaded pictures and videos. Mods cannot point these steps at any other file on your computer. Steps you set up
  keep your own files until a mod picks something else.
- Each mod can keep up to 100 uploads and 1 GB. They can remove their own. Roles with **Undo other mods' changes**
  (Lead Mod and Tech Lead at the start) can also remove other mods' uploads of the kinds they may upload.
- Uploads are stored in the `portal-media` folder of Cuebot's data folder, with random file names.

!!! note "Where uploads work"
    Cuebot checks uploads with its own small build of [FFmpeg](https://ffmpeg.org) that comes with the Windows, macOS
    and Linux downloads (see [Third-party notices](https://github.com/TechDaddyKB/cuebot/blob/main/THIRD-PARTY-NOTICES.md)).
    The AUR package `cuebot` uses your system's `ffmpeg` (an optional dependency). The Flatpak has no FFmpeg yet, so
    uploads are off there; the portal says so.

## Overlays

On the **Overlays** page, mods see your overlays drawn to scale. They tap a layer to change it, or drag it to move it.
What they save shows in OBS straight away (or after your approval, by their change setting), and **Undo** puts it back.

![Editing an overlay in the mod portal](../../assets/screens/portal-overlays.png)

- **Layers:** name, position, size, opacity, rotation, shown or hidden, the order of the layers, and the animations
  they come in and go out with.
- **Text, image, video and slideshow layers:** the text and its look; pictures and videos are picked from the uploads.
- **Widgets:** the settings in the widget's own settings form (the same ones the widget editor shows). A widget used
  on several overlays changes on all of them; the portal says so.
- **Alert box:** each alert's text, picture or video, sound, look and text-to-speech, and turning alerts and their
  variations on or off. Adding or removing variations, and when one is used, stay with you.
- With **Create and delete overlays** (Tech Lead), mods can also add layers (text, image, video, slideshow, Cuebot's widgets and
  widgets already in your library), remove layers, change an overlay's size, and create and delete overlays.

**Widget code stays yours.** Mods never see or change a widget's HTML, CSS or JavaScript, your CSS overrides or its
hidden settings, and they cannot add widgets from code or a zip. Because widgets paste their settings into their code,
text from the portal:

- can't contain `< > \ { }`, a `&` straight before a letter or `#`, or a script address;
- can be at most 500 characters, without control characters;
- gets curly quotes instead of straight ones and backticks (`'` and `` ` `` become `’`, `"` becomes `“ ”`).

A setting the widget's code uses where no text is safe is shown, but only you can change it. That is a setting bare in
its script, in an HTML attribute without quotes, or in an `on…` attribute (like `onclick`), even inside quotes.

**Files are uploads.** Pictures, videos and sounds in overlays can only be uploads (or files your overlays already
use), never other files on your computer or addresses on the internet. Overlay links (with their keys) are never sent
to the portal.

## Approving and undoing changes

Every role has one of these settings (**Changes** on the **Roles** card). You can set a different one for a single mod
under **Their changes** on the **Mods** card; **As the role says** uses the role's.

- **Live**: the change applies at once.
- **Live and tell me**: it applies at once, and you get a notice.
- **Needs approval**: it waits under **Waiting for your approval**, at the top of the Mod portal page, until you approve
  or reject it. A change nobody answers expires after 7 days. If the mod changes the same thing again before you answer,
  the newer change replaces the waiting one.

![The Waiting for your approval card with Approve and Reject](../../assets/screens/card-waiting-for-your-approval.png)

While something waits, you can't miss it: a strip above every page says what it is, with a **Review** button, the Mod
portal page shows a count in the page list, and Cuebot shows a notification. With **Live and tell me** you get the
notification too.

![The strip above every page: Riley wants to add the command '!socials', with Review](../../assets/screens/banner-approval.png)

If you changed the same thing yourself since the mod asked, **Approve** says so first; press **Approve** again to use
the mod's version.

Open the **Recent changes by mods** card: **Undo** puts back what was there before. If it changed again since, Cuebot
asks you to press Undo once more to be sure.

![The Recent changes by mods card](../../assets/screens/card-recent-changes-by-mods.png)

### Approving from your phone

You don't have to be at your computer to answer. The [Cuebot phone app](phone-app.md#approving-from-your-phone),
paired with this Cuebot, lists the changes waiting for you in its **Mods** section, under **Waiting for your OK**:

1. Open **Mods** from the app's side menu. A number next to **Mods** in the menu shows how many changes are waiting,
   and a new one also shows as a notification.
2. Tap **Approve** to make a change live, or **Reject** to drop it.

## Invites

![The Invite a mod card with Role, Works for (hours) and Make invite link](../../assets/screens/card-invite-a-mod.png)

1. Open the **Invite a mod** card.
2. Pick the **Role**.
3. Optional: type a **Note for yourself** (only you see it, for example "For Riley").
4. Set **Works for (hours)**: 24 at the start, at most 720 (30 days).
5. Optional, under **Only for this account (optional)**: pick **Twitch**, **Google** or **Discord** instead of
   **No lock**, and type the Twitch name, Google email or Discord user name. Then only that account can use the link,
   so a leaked link is useless to anyone else.
6. Click **Make invite link**. The link and a QR code appear. The link is shown only once: click **Copy link** right
   away, then **Done**.

![A new invite: the link, its QR code and Get the Companion app](../../assets/screens/card-invite-a-mod-qr.png)

- An invite works **once**, for one account.
- A mod sitting next to you scans the QR code with the [phone app](phone-app.md#for-mods)
  (**Mods › Join with an invite**) or with their phone's camera, which opens the portal in the browser.
  **Get the Companion app** opens [Get the app](phone-app.md#get-the-app), which says where to get it for iPhone, iPad
  and Android.
- Never pair a mod's phone on **Connect › Servers** instead: pairing gives full control of Cuebot. An invite gives only
  what the mod's role allows.
- **Withdraw**, next to an open invite, stops it at once.
- A mod who lost their account: remove them and send a new invite.
- Your Cuebot has to be running with the **Mod portal** switch on when the mod opens the link. Otherwise they see
  "The streamer's Cuebot is not online right now".

| Setting | What it does | Default |
|---|---|---|
| **Role** | What the new mod may do. | Standard Mod |
| **Note for yourself** | A reminder of who the invite is for. Only you see it. | empty |
| **Works for (hours)** | How long the link can be used. | 24 (at most 720) |
| **Only for this account (optional)** | Locks the link to one Twitch name, Google email or Discord user name. | No lock |

## Privacy

The connection between your mods and your Cuebot is encrypted end to end. The portal service in between only
passes it along and stores nothing about you or your mods. (Cloudflare, which runs it, still sees connection
addresses.) Your mods' details stay on your computer, in `portal.json`.

Signing in only tells your Cuebot who the mod is: the account's permanent ID and name (and, for Google, the email
address, used only for **Only for this account**). Depending on how this copy of Cuebot was built, Cuebot either gets
no access to the mod's account at all, or asks the provider to cancel that access right after reading who signed in.
If the provider can't be reached or refuses, the access runs out by itself. Cuebot never posts, reads messages or
keeps a login for their account.

## Something wrong?

- **The mod sees "The streamer's Cuebot is not online right now".** Start Cuebot and switch **Mod portal** on in the
  **Let your mods help from anywhere** card.
- **The card says the sign-in apps are missing.** This copy of Cuebot was built without the sign-in apps, so mods
  can't sign in. The release downloads have them.
- **A Twitch-locked invite doesn't let the mod in.** When the Twitch display name has letters outside plain A-Z (like
  accents), Cuebot can't always read the login name. The mod is told to ask for a new invite without the lock; the
  first one is not used up.
- **A mod can't run an action.** One of its steps is above their level, or it is in a group their role can't use.
  The portal marks such actions.
- **A role can't be deleted.** It is still given to a mod or an open invite. Change those first.
- **A mod still gets in after Sign out.** Sign out only ends their sessions. Switch on **Paused**, or **Remove** them.
