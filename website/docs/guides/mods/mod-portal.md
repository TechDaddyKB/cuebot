# The mod portal

The mod portal lets your moderators help with your stream from anywhere: from their phone or their browser, without
being at your computer. You decide what each mod may do. They might run actions, change chat commands, set up sound
alerts, or more.

![The Mod portal page: an open invite, two mods with their roles, a change waiting for approval](../../assets/screens/page-mod-portal.png)

## How it works

1. On **Chat > Mod portal**, you open the **Let your mods help from anywhere** card and tick **Open the mod portal**.
   Cuebot stays connected to the portal relay while it runs.
2. You make an **invite**: open the **Invite a mod** card, choose a **role** for it and click **Make invite link**.
3. You send the link to your mod privately.
4. The mod opens it in their browser, or pastes it under **Join with an invite** on the [phone app's](phone-app.md#for-mods)
   **Mods** tab. They sign in with Google, Twitch or Discord, and get the role you chose.
5. The link is used up. Their browser remembers them, so next time they just open
   `portal.techdaddydigital.com`. Every 30 days, or on a new device, they sign in again with the same account.

You can change a mod's role, pause them or remove them at any time. A change applies at once.

## Managing your mods

On **Chat > Mod portal**, open the **Mods** card. Each mod has a row:

- **Role** and **Their changes**: what they may do, and whether their changes need your OK (see
  [Approving and undoing changes](#approving-and-undoing-changes)).
- **Paused**: tick it and the mod can do nothing until you untick it.
- **Must stay a Twitch mod** (for mods who signed in with Twitch): if you remove them as a moderator on Twitch, their
  access here is paused too, within a few minutes. If you make them a moderator again, it comes back by itself. While
  Cuebot cannot ask Twitch (you are signed out of Twitch, for example), nothing changes. This needs Cuebot's Twitch
  permission to read your moderators.
- **Sign out** signs this mod out on every device. **Remove** takes away their access; a new invite lets them back.

![The Mods card: each mod with Role, Their changes, Paused, Sign out and Remove](../../assets/screens/card-mods.png)

**Sign everyone out** signs every mod out on every device. They keep their role and sign in again with their account.

## What your mods see

Mods open `portal.techdaddydigital.com` on their phone or computer, or use the **Mods** tab of the
[Cuebot phone app](phone-app.md#for-mods). They only see the pages their role allows:

| Page | What it does | Who (default roles) |
|---|---|---|
| **Home** | Quick buttons for the actions they may run, live activity (follows, subs, raids, tips), and **Needs a yes**: Cuebot's questions, like switching the stream category to the game you play (see [Game categories](../platforms/game-categories.md)) | Everyone; **Needs a yes** for roles that may control the stream (Lead Mod, Tech Lead) |
| **Chat** | Your Twitch, YouTube, Kick and Rumble chat in one list, with delete, timeout, ban and the mod log (see [Chat for mods](chat.md)) | Everyone; chat modes and clear chat for Lead Mod and Tech Lead |
| **Assistant** | Ask your Assistant to set things up for them, with only what their role allows (see [The Assistant for mods](#the-assistant-for-mods)) | Lead Mod, Tech Lead (new portals; see below) |
| **Actions** | Run actions, and change or add them, with the steps their level allows | Everyone runs; Lead Mod and Tech Lead change |
| **Commands** | Add and change chat commands | Everyone |
| **Rewards** | Create, change and delete Twitch and Kick channel point rewards (see [Rewards](#rewards)) | Lead Mod, Tech Lead |
| **Sounds** | Play the sounds your actions use, on stream | Everyone |
| **Overlays** | Move, restyle, show and hide overlay layers, change widget settings and alert designs (see [Overlays](#overlays)) | Lead Mod changes; Tech Lead also adds and removes layers and overlays |
| **Uploads** | Upload sounds, pictures, GIFs and videos for your actions (see [Uploads](#uploads)) | Everyone uploads sounds; Lead Mod and Tech Lead also pictures and video |
| **Audio** | Volume and mute for your OBS audio sources (sources OBS reports as having no sound are left out) | Everyone |
| **Scenes** | Switch your OBS scene | Lead Mod, Tech Lead |
| **Queues** | Pause, resume or clear action queues | Lead Mod, Tech Lead |
| **Text-to-speech** | Say something with your default voice and word filters; pause, skip or turn it off | Everyone says; Lead Mod and Tech Lead control |
| **My changes** | Their own changes, with Undo | Everyone |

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
    - **Sounds** lists the sound files your **Play sound** steps use. Mods cannot play any other file.
    - To **run** an action, a mod needs the level of its riskiest step, the same as for changing it. A Standard Mod
      can run an action that only sends chat messages, but not one that changes the title. Actions with code,
      program or file steps never run from the portal. The portal marks the actions a mod can't run. To keep an
      action away from a role altogether, put it in a group the role cannot use (**Groups** on the role).

## The Assistant for mods

Mods can ask your [Assistant](../ai/assistant.md) to set things up for them on the **Assistant** page, in their own
words: *"Make a channel point redeem called Bonk that plays this sound."* They can attach a sound, picture or video to
the message. It is uploaded the usual way (see [Uploads](#uploads)), and the Assistant uses it in the step it builds.

![The Assistant in the mod portal: a mod asks for a Bonk redeem with a sound attached; the Assistant creates the reward and the action, then asks before playing it on stream](../../assets/screens/portal-assistant.png)

The Assistant can only do what the mod's role allows:

- It works through the same requests as the portal's own pages, and Cuebot checks each one against the mod's role:
  the level, the groups, uploads only for files, and never code, programs or files on your computer. If the role
  says changes need your approval, the Assistant's changes wait for it too.
- Its tools cover actions, commands, the step and trigger list, uploads and the mod's own changes. It cannot touch
  your settings, sign-ins, overlays, scenes, or anything else.
- Before it deletes something or runs an action on stream, the mod gets **Approve** and **Deny**.
- Everything it changes is listed under the mod's name in **Recent changes by mods**, with Undo, like their other changes.

Each mod has their own conversation, separate from yours and from other mods'. It is kept until Cuebot closes, or
until an hour after they last used it.

**It runs on your AI.** The Assistant uses the AI you set up on the [Assistant page](../ai/assistant.md), so your mods'
messages count against your AI account or API key. Two mods' answers are worked on at a time, and each mod can send
**30 messages a day** by default. To change the number, open the **Let your mods help from anywhere** card on the
**Mod portal** page and set **Assistant messages per mod per day**; 0 turns the Assistant off for all mods.

!!! note "Turning it on"
    New portals give **Use the Assistant** to Lead Mod and Tech Lead. If your portal was set up before this feature,
    no role has it yet: tick **Use the Assistant (on your AI account)** on the roles you want (open the **Roles** card).

!!! tip "Channel point redeems"
    A redeem is a reward plus an action. If the mod's role can manage rewards (see [Rewards](#rewards)), the
    Assistant creates the reward too. Otherwise it attaches the action to an existing reward by its exact title.

## Rewards

Mods whose role has **Channel point rewards** get a **Rewards** page with your Twitch and Kick channel point rewards.
They can add a reward, and change or delete the ones Cuebot made. Twitch and Kick only let the app that made a reward
change it, so rewards you made on their websites are listed but read-only.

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
| Sound | MP3, WAV, Ogg (Vorbis or Opus), FLAC, AAC/M4A, or the sound of an MP4 or WebM | MP3 | 25 MB, 60 seconds |
| Picture | PNG, JPEG, WebP | PNG (up to 4096 pixels a side) | 15 MB |
| GIF | GIF | Animated WebP (up to 1280 pixels a side) | 15 MB, 30 seconds |
| Video | MP4 or MOV (H.264, HEVC), WebM (VP8, VP9; transparency is kept) | WebM (VP9, Opus sound), up to 1920×1080 and 60 frames a second | 200 MB, 2 minutes |

**Nothing a mod uploads reaches your computer as it was sent.** Cuebot looks at the file's first bytes (never its
name) and refuses anything it does not recognise: SVG, web pages, scripts, archives, programs. Then it decodes the
file completely and makes a new one from the pictures and sound alone, with no names, tags or other data from the
original. A file with something hidden in it comes out as a plain sound or picture, or not at all. The checks run
one file at a time in a separate program with time and memory limits, at low priority so your stream does not
notice.

- Uploads follow the mod's change setting. A Standard Mod's upload waits under **Waiting for your approval**: press
  **Open** to see or hear the cleaned file first, then **Approve** or **Reject**.
- In the action editor, the steps **Play sound**, **Play sound from folder**, **Set image source file** and
  **Set media source file** offer the uploads as a list. Mods cannot point these steps at any other file on your
  computer. Steps you set up keep your own files until a mod picks something else.
- Each mod can keep up to 100 uploads and 1 GB. They can remove their own; Lead Mods and Tech Leads can remove anyone's.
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
text from the portal cannot contain `< > \ { }`, a `&` straight before a letter, or a script address, and straight
quotes become curly ones (`'` → `’`). A setting the widget's code uses in a place where no text is safe (bare in its
script, or in an HTML attribute without quotes) is shown but only you can change it.

**Files are uploads.** Pictures, videos and sounds in overlays can only be uploads (or files your overlays already
use), never other files on your computer or addresses on the internet. Overlay links (with their keys) are never sent
to the portal.

## Roles

Cuebot starts with three roles. You can rename them, change them, or add your own with **+ Role**.

| | Standard Mod | Lead Mod | Tech Lead |
|---|---|---|---|
| Highest level | 1 | 3 | 4 |
| Commands | Create, change | Create, change, delete | Create, change, delete |
| Actions | Run | Create, change, delete | Create, change, delete |
| Overlays | No | Change | Change, add, delete |
| Their changes | Need your approval | Live, and you get a notice | Live |
| Assistant | No | Yes | Yes |
| Channel point rewards | No | Yes | Yes |

The **level** decides which steps a mod may add or change:

| Level | Steps |
|---|---|
| 1 Basic | Chat messages, sounds, alerts, text-to-speech, delays, If and other logic |
| 2 Stream control | Scenes and sources, audio levels, raids, ads, polls, timeouts |
| 3 Show-critical | Going live or ending the stream, bans, title and category |
| 4 Trusted tech | Variables, web requests, decks, MIDI, devices and other apps |

**Never, for anyone:** steps that run code (C# or Python), run programs, or read and write files. Mods cannot
add them, or run an action that has one. They also cannot change such an action, or a command that starts one. And whatever a mod
changes can never reach those steps, not even through a variable: such a step refuses to run with what a mod set.

A role can also be limited to some **groups** of actions and commands, like "Mod tools".

## Approving and undoing changes

![The Waiting for your approval card with Approve and Reject](../../assets/screens/card-waiting-for-your-approval.png)

- **Live**: the change applies at once.
- **Live and tell me**: it applies at once, and you get a notice.
- **Needs approval**: it waits under **Waiting for your approval**, at the top of the Mod portal page, until you approve
  or reject it. A change nobody answers expires after 7 days. If the mod changes the same thing again before you answer,
  the newer change replaces the waiting one.

While something waits, you can't miss it: a strip above every page says what it is, with a **Review** button, the Mod
portal page shows a count in the page list, and Cuebot shows a notification. With **Live and tell me** you get the
notification too.

![The strip above every page: Riley wants to add the command '!socials', with Review](../../assets/screens/banner-approval.png)

Every role has one of these. You can set a different one for a single mod under **Their changes**.

Open the **Recent changes by mods** card: **Undo** puts back what was there before. If it changed again since, Cuebot
asks you to press Undo once more to be sure.

![The Recent changes by mods card](../../assets/screens/card-recent-changes-by-mods.png)

### Approving from your phone

You don't have to be at your computer to answer. The [Cuebot phone app](phone-app.md#approving-from-your-phone),
paired with this Cuebot, lists the changes waiting for you on its **Mods** tab, under **Waiting for your OK**:

1. Open the **Mods** tab. On Android, a number on the tab shows how many changes are waiting.
2. Tap **Approve** to make a change live, or **Reject** to drop it.

## Invites

![The Invite a mod card with Role, Works for (hours) and Make invite link](../../assets/screens/card-invite-a-mod.png)

- To make one, open the **Invite a mod** card.
- An invite works **once**, for the hours you choose under **Works for (hours)** (24 by default, at most 30 days).
  The link is shown only once, so copy it with **Copy link** right away.
- Next to the link is a **QR code**. A mod sitting next to you scans it with the [phone app](phone-app.md#for-mods)
  (**Mods > Join with an invite**) or with their phone's camera, which opens the portal in the browser.
  **Get the Companion app** opens the download page.

    ![A new invite: the link, its QR code and Get the Companion app](../../assets/screens/card-invite-a-mod-qr.png)

- Never pair a mod's phone on **Apps > Servers** instead: pairing gives full control of Cuebot. An invite gives only
  what the mod's role allows.
- **Only for this account** locks it to one Twitch name, Google email or Discord user name, so a leaked link is
  useless to anyone else.
- **Withdraw** stops an open invite at once.
- A mod who lost their account: remove them and send a new invite.
- Your Cuebot has to be running with **Open the mod portal** ticked when the mod opens the link. Otherwise they see
  "The streamer's Cuebot is not online right now".

## Privacy

The connection between your mods and your Cuebot is encrypted end to end. The portal service in between only
passes it along and stores nothing about you or your mods. Your mods' details stay on your computer, in
`portal.json`.

Signing in only tells your Cuebot who the mod is: the account's permanent ID and name (and, for Google, the email
address, used only for **Only for this account**). Cuebot cancels its access to the mod's account right after
reading that. It never posts, reads messages or keeps a login for their account.
