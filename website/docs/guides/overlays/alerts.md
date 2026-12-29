# Alerts

An **alert** is the pop-up on stream when someone follows, subs, cheers, raids or tips: a line of text, maybe a
picture or video, a sound, and if you like a voice reading it out. In Cuebot, alerts come from the **Alert box**
widget on one of your [overlays](overlays.md). You design them in the **alert designer**.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › the alert box's row under its overlay › **Edit…** opens the
    alert designer in your web browser. Pause, skip and mute are in the card **Alerts** on the same page (press
    ++ctrl+k++ and type "alerts").

![An alert on the live overlay: "NewKickFollower followed!" in the middle](../../assets/screens/overlay-live.png)

## The Alert box

The **Alert box** widget shows alerts by itself. You do not need an action for that. Add it to an overlay with
**Add Cuebot widget > Alert box** on **On stream > Overlays & Widgets** (see [Add widgets](overlays.md#add-widgets)), or
with **+ Add > Alert box** in the [designer](overlay-designer.md). It lands at the top in the middle of the canvas,
60% as wide as the canvas and half as tall. Move and resize it like any layer.

Alerts come from every platform and service Cuebot is connected to: Twitch, Kick, Rumble, YouTube, StreamElements,
Streamlabs and the other donation services, Ko-fi (tips, memberships, shop orders, commissions), Patreon, Fourthwall
(donations, orders, stream gifts), Shopify (paid orders) and Buy Me a Coffee (donations, orders, commissions, new
memberships). [Which events become which alert](#which-events-become-which-alert)
lists them all.

!!! note "Alert boxes added with an older Cuebot"
    When you add an alert box, Cuebot copies its code into your overlay. A newer Cuebot does not change that copy, so
    an alert box you added with an older Cuebot keeps its old behaviour. The alert designer then says "This alert box was
    added with an older Cuebot, so it has no …" and hides the choices it cannot use: **StreamElements** as a
    platform, **Part of a community gift**, the **Skip the alert for each receiver…** option and `{tierName}`. Its
    **Mute alerts** also does not silence a video alert that is already playing, and a spoken alert can be read out
    once for every open copy of the overlay. To get the new things, add a new alert box (**Add Cuebot widget > Alert
    box**), design it, and remove the old one.

## Open the alert designer

On the Overlays page, click **Edit…** on the alert box's row. (In the designer: select the alert box and click **Edit
widget…**.) The **alert designer** opens in your web browser.

![The alert designer: alert types, designs and the design form on the left, the preview on the right](../../assets/screens/alert-designer.png)

It has two halves:

- **Left**: the list of alert types, the designs of the type you picked, and the form for the design you picked.
- **Right**: **Test this design**, the **Emulate** buttons, **Mute preview**, and a preview the size of the alert box.

At the top right are **Code editor** and **Save**.

## Alert types

![The left side of the alert designer: options, the twelve alert types and the Follow design](../../assets/screens/alert-designer-side.png)

The alert designer lists twelve alert types:

| Type | Shown for |
| --- | --- |
| **Follow** | A new follower on any platform, and a free Patreon member |
| **Subscriber** | Subs, resubs and gifted subs; also paid memberships such as a new Patreon pledge |
| **Tip / donation** | Tips and donations from any donation service |
| **Cheer (bits)** | Twitch bits |
| **Raid** | A raid, with the number of viewers |
| **Super Chat** | YouTube Super Chats |
| **Kicks** | Kick's Kicks |
| **Channel points** | Channel point reward redemptions. **Off** at first, because many rewards would flood the screen. |
| **YouTube Jewels** | YouTube Jewels gifts |
| **Charity donation** | Donations to a charity campaign |
| **Merch** | Merch and shop orders |
| **Custom (actions)** | Alerts your own actions send with the [Show alert](#alerts-from-your-own-actions) sub-action |

### Which events become which alert

Many events share a type. This is where each one lands:

| Type | Also covers |
| --- | --- |
| **Follow** | YouTube channel subscribers (a "subscribe" on YouTube is a follow), and a free Patreon member joining |
| **Subscriber** | Twitch Prime-to-paid and gift-to-paid upgrades (amount 1), YouTube members, Ko-fi memberships (amount = payments seen, so a resub is 2 or more), a new or upgraded Patreon pledge (a downgrade is no alert), a new Buy Me a Coffee membership or monthly support |
| **Tip / donation** | Rumble Rants, Ko-fi donations, Fourthwall donations, Buy Me a Coffee donations and wishlist payments, StreamElements, Streamlabs, TipeeeStream, TreatStream and Pally.gg tips |
| **Super Chat** | YouTube Super Chats and Super Stickers |
| **Raid** | Kick hosts too |
| **Channel points** | Twitch and Kick reward redemptions, and items bought in Cuebot's own [points store](../chat/points.md) |
| **Merch** | Shop orders, Ko-fi and Buy Me a Coffee commissions and Fourthwall stream gifts |
| **Charity donation** | Twitch charity donations, Streamlabs and StreamElements charity donations, and DonorDrive |

Only Twitch has real sub tiers. Kick, Rumble, YouTube, Ko-fi, Patreon and Buy Me a Coffee always send Tier 1. For Patreon, `{tier}`
always says Tier 1 and **Amount** is always 1; `{formattedAmount}` shows the monthly price, and `{tierName}` (in new
alert boxes) shows the own name of a Patreon, Ko-fi or Buy Me a Coffee tier.

!!! warning "Community gifts play many alerts"
    When someone gifts 50 subs at once on Twitch, Kick or YouTube, the alert box gets one **Community gift** alert
    for the whole gift **plus** one **Gifted sub** alert for each of the 50 viewers who got one. At 8 seconds each,
    that is about 7 minutes of alerts. To stop that, tick **Skip the alert for each receiver of a community gift (the
    gift's own alert still plays)** above the **Subscriber** designs. Older alert boxes do not have this option: give
    the **Gifted sub** variation a short **Show for** or a low **Chance (%)** instead.

- Click a type's name to see and change its designs.
- The tick box in front of each type turns that alert on or off. An unticked type is struck through and never pops up.

Two options sit above the list:

- **Pick a random matching variation**: see [Which variation plays](#which-variation-plays).
- **Show catch-up alerts (missed while disconnected)**: see [Missed alerts (catch-up)](#missed-alerts-catch-up).

## Designs and variations

Each alert type has a **Default** design, and can have **variations**: other designs for special cases. For example a
bigger alert with fireworks for a tip of 50 or more, or a different sound for Tier 3 subs.

![The Subscriber designs: Default, and the variations Community gift, Gifted sub and Resub](../../assets/screens/alert-designer-subscriber.png)


Under "… designs" you see:

- **Default**, "when no variation matches". Click it to change the default design.
- Each variation, with a tick box (use it or not), its name, its rule in short (like "amount at least 2"), and three
  buttons: **↑** (check earlier), **↓** (check later) and **✕** (delete, after asking).

The **Subscriber** type starts with three variations: **Community gift** (someone gifts several subs at once),
**Gifted sub** (one viewer got a gifted sub: "{sender} gifted {name} a sub!") and **Resub** (amount at least 2: a resub
of two months or more).

### Add a variation

1. Pick the alert type, for example **Tip / donation**.
2. Click **+ Variation**. A new variation appears, already selected. It starts as a **copy** of the Default design, so
   you only change what should be different. Its rule starts as **Sub tier** is **Tier 1** for Subscriber,
   **Platform** is **Twitch** for Follow, and **Amount** at least 10 for the other types.
3. Under **When**, give it a **Name** and set its rule (see below).
4. Change its design in the form below, for example a bigger **Size** and another sound.
5. Click **Test this design** to see it, then **Save**.

![After + Variation on Subscriber: Variation 4 selected, with its When form (Name, Check = Sub tier, Value = Tier 1)](../../assets/screens/alert-designer-variation.png)

A variation's design is its own full copy. Changing the Default design later does not change the variation.

### The rule (When)

| Setting | What it means |
| --- | --- |
| **Name** | A name for the list, like `Big tip`. |
| **Check** | What to look at (see the table below). |
| **Is** / **Value** / **Contains** | What it must be. |
| **Chance (%)** | 100 means every time it matches. Below 100, the variation is skipped some of the time, for example 10 for a rare surprise alert. |

What **Check** can look at:

| Check | Choices | Example |
| --- | --- | --- |
| **Amount (months, bits, viewers, money…)** | **at least**, **exactly** or **between** two numbers | Tips at least 50; cheers between 100 and 499 |
| **Sub tier** | **Tier 1**, **Tier 2**, **Tier 3** or **Prime** | A gold design for Tier 3 |
| **Platform** | **Twitch**, **Kick**, **Rumble**, **YouTube**, **StreamElements**, **Donations**, **Ko-fi**, **Patreon**, **Fourthwall**, **Shopify** or **Buy Me a Coffee** | A green follow alert for Kick |
| **User name** | A name, or several separated by commas | A special alert for your best friend |
| **Gifted sub** | **Yes** or **No** | Someone got a sub as a gift |
| **Community gift** | **Yes** or **No** | Someone gave several gift subs at once (the alert for the whole gift) |
| **Part of a community gift** | **Yes** or **No** | The alert for one receiver of a community gift |
| **Currency** | A currency code like `EUR` | Tips in euros |
| **Message** | **Contains** some words | A tip whose message says "hydrate" |

"Amount" means different things for each type: months for a resub, the number of gifts for a community gift, bits for
a cheer, viewers for a raid, or the money for a tip. Names, currencies and messages are matched without caring about
upper and lower case.

A tip's platform is **Donations**. **StreamElements** matches tips that came through StreamElements (Streamlabs tips
match **Donations** only). In older alert boxes, **StreamElements** is not offered, because it never
matched there.

The number boxes in the form (like **Size** or **Show for**) show their lowest and highest value as a hint, but a
number you type outside that range is saved as typed.

### Which variation plays

When an alert comes in, the alert box:

1. looks at the variations that are ticked and whose rule matches;
2. without **Pick a random matching variation**: takes the **first** of them, from the top of the list, that passes its
   chance. The list says "The first matching variation, from the top, is shown." So put the most special case first:
   "Tip at least 100" above "Tip at least 10";
3. with **Pick a random matching variation**: takes one of them **at random** (each after its chance). The list says "A
   random matching variation is shown (each after its chance)." Use it for several looks that take turns;
4. if none is left, uses the **Default** design.

## The design form

Under the designs is the form for the design you selected (Default or a variation). It has five parts.

![The whole left column of the alert designer, with every part of the design form](../../assets/screens/alert-designer-form-full.png)

### Text

| Setting | What it does |
| --- | --- |
| **Headline** | The main line, like `{name} followed!`. Words in `{ }` are filled in (see below). |
| **Insert** | Click one of the `{…}` words to put it into the headline where your cursor is. |
| **Show the viewer's message under the headline** | Ticked: a tip's or sub's message shows under the headline, in smaller letters. Does nothing when the headline already has `{message}`, so the message is not shown twice. On for every type except Custom (actions). |
| **Font** | A Google Fonts name (the list suggests some, like `Poppins`, `Bebas Neue` or `Press Start 2P`), fetched from the internet. A font installed on the computer running OBS works too. |
| **Size (px)** | The headline's letter size, from 8 to 300. |
| **Text color** | The headline's colour. |
| **Highlight color** | The colour of the filled-in words, so `{name}` stands out. Yellow at first. |
| **Message size (px)** | The letter size of the viewer's message, from 8 to 200. |

The words you can put in the headline:

| Word | Becomes |
| --- | --- |
| `{name}` | Who it is about: the follower, subscriber, tipper or raider |
| `{amount}` | The number: months, gifts, bits, viewers or money. `{count}` means the same. |
| `{formattedAmount}` | Money written properly, like `$5.00` |
| `{currency}` | The currency code, like `USD` |
| `{message}` | The viewer's message |
| `{tier}` | The sub tier: `Tier 1`, `Tier 2`, `Tier 3` or `Prime`. Only Twitch has real tiers; everything else says `Tier 1` |
| `{tierName}` | A Patreon, Ko-fi or Buy Me a Coffee tier's own name, like `Cozy Club` (new alert boxes only) |
| `{sender}` | Who gave a gifted sub |
| `{platform}` | The platform, like `Twitch` |
| `{redemption}` | The channel point reward's name |
| `{items}` | What was bought, for a merch alert |

### Image or video

| Setting | What it does |
| --- | --- |
| **File (GIF, PNG, WebP, MP4, WebM)** | A picture or video for the alert: a web address, or **Upload…** a file from your computer (up to 200 MB; JPG, AVIF, SVG, APNG and MOV work too). |
| **Layout** | **Image above text**, **Image beside text** or **Text over image**. |
| **Video volume** | How loud a video's own sound is, 0 to 100. |

### Sound

| Setting | What it does |
| --- | --- |
| **Sound** | **Chime (built in)**, **No sound**, or **A sound file…** |
| **Sound file (MP3, OGG, WAV)** | Shows with **A sound file…**: a web address, or **Upload…** a sound (M4A, FLAC, OPUS and OGA work too). |
| **Sound volume** | How loud, 0 to 100. |

### Text to speech

| Setting | What it does |
| --- | --- |
| **Read the alert out with Cuebot's speech** | Ticked: Cuebot's [text-to-speech](../sound/text-to-speech.md) reads the alert out. |
| **Text to read** | What is read. Same `{…}` words as the headline, like `{name} says {message}`. Starts as `{message}`. |
| **Voice alias** | Which of your voice aliases reads it. Empty: the default voice. Your bad-word and link filters apply. |

Spoken alerts join Cuebot's speech queue, so pausing speech or **Speak next** works on them too. **Mute alerts**
silences alerts that start after you press it; a spoken alert already in the speech queue is still read. The text is
cut after 500 characters. Nothing is spoken when Cuebot's speech is off. Only Cuebot's own alert box can speak this
way; a bought widget cannot.

### Timing

| Setting | What it does |
| --- | --- |
| **Show for (seconds)** | How long the alert stays on screen, from 1 to 120. The next alert waits until this one is done. |
| **Enter** | How it comes in: **none**, **fadeIn**, **fadeInUp**, **fadeInDown**, **fadeInLeft**, **fadeInRight**, **slideInUp**, **slideInDown**, **slideInLeft**, **slideInRight**, **zoomIn** or **bounceIn** (the default). It takes 0.8 seconds. |
| **Exit** | How it goes out: **none** (it disappears at once), the matching **fadeOut…** and **slideOut…** ones, **zoomOut** or **bounceOut**. **fadeOut** is the default. It takes 0.6 seconds. |

## Try your alerts

Nothing you try here reaches your live overlays. Spoken alerts are the exception: **Test this design** and **Emulate**
really speak through Cuebot's speech, the same voice your stream hears if OBS captures it. Tick **Mute preview** to keep
them quiet.

- The preview shows the selected design by itself, a moment after every change, with a sample name like "Cuebot". It
  does not speak.
- **Test this design** shows the selected design (Default or a variation) in the preview, and **does** speak if text to
  speech is on.
- The preview ignores **Pause alerts** and **Mute alerts** on the Overlays page.

![Test this design shows the selected Subscriber design in the preview](../../assets/screens/alert-designer-test.png)

### Emulate

**Emulate** sends a pretend event, like a real one, from a platform or service. Unlike **Test this design**, it goes
through the alert queue and picks the variation exactly as a live alert would, so it is the way to check your rules.

![The Emulate row with Ko-fi picked: Tip, Membership, Resub, Shop order and Commission](../../assets/screens/alert-designer-emulate.png)

1. Pick a platform or service in the **Emulate** list: **Twitch**, **Kick**, **Rumble**, **YouTube**, **Donations**,
   **Ko-fi**, **Patreon**, **Fourthwall**, **Shopify** or **Buy Me a Coffee**.
2. Click one of its buttons, like **Follow**, **Sub**, **Gift subs**, **Cheer** or **Tip** (the same buttons as in
   the [widget editor](widget-editor.md#emulate), without **Chat**).
3. The status says, for example, "Sent a Ko-fi membership to the preview", and the alert plays (and speaks, if text
   to speech is on).

**Channel points**, **YouTube Jewels** and **Custom (actions)** have no Emulate button: try them with **Test this
design**, or with a [Show alert](#alerts-from-your-own-actions) action.

![A Ko-fi membership, emulated: "MoonWalker subscribed!" with the message "Monthly coffee!"](../../assets/screens/alert-designer-emulated.png)

Click several buttons quickly to see alerts wait their turn. Your unsaved designs are used.

**Mute preview** silences sounds, videos and spoken alerts in the preview, handy while you try things late at night.

## Save

When you change anything, **Save** lights up. Click it (or press **Ctrl+S**). The status says "Saved. Overlays using
this alert box reload now." If you try to leave with unsaved changes, your browser asks first.

**Code editor** (next to **Save**) opens the alert box in the [widget editor](widget-editor.md) in a new tab: its HTML,
CSS, JavaScript, fields and **My CSS**. Use it if you want to restyle the alert box with your own CSS. Your designs are
kept in its **Data**.

## Missed alerts (catch-up)

When Cuebot was disconnected or closed, it catches up afterwards: Streamlabs and StreamElements donations it fetches
after a reconnect, Ko-fi payments your relay kept, orders and donations Fourthwall or Shopify catch-up finds,
Buy Me a Coffee payments that come more than 10 minutes late, and Patreon's backlog after a paused webhook. These still count in event lists, goals, stream totals and top spenders, but
the alert box does **not** pop them up, so twenty old alerts never play in a row. To show them anyway, tick **Show
catch-up alerts (missed while disconnected)** at the top of the alert designer.

Pretend events from **Emulate** and **Test this design** are never treated as catch-up.

A Pally.gg **Replay Alert** always plays: that is you asking to see it again.

## Pause, skip and mute

Alerts play one after another: a new alert waits in line until the one on screen is done.

The card **Alerts** on **On stream > Overlays & Widgets** controls that line on every overlay at once:

| Button | What it does |
| --- | --- |
| **Pause alerts** | Pressed: new alerts wait in line. The alert on screen finishes. Press again to let them play. |
| **Skip alert** | Ends the alert on screen right now; the next one follows (unless paused). |
| **Mute alerts** | Pressed: alert sounds, videos and spoken alerts are silent. A sound or video that is playing stops being heard at once (in older alert boxes, a playing video keeps its sound). A spoken alert already in the speech queue is still read. Press again to hear them. |

Overlays opened later (or reloaded) start paused or muted too. Pause and mute are not kept when Cuebot closes: Cuebot
always starts with alerts playing and sound on.

From an action, use the **Pause, skip or mute overlay alerts** sub-action. Its **Mode** is **Pause**, **Resume**,
**Toggle pause**, **Skip current alert**, **Mute**, **Unmute** or **Toggle mute**. Afterwards `%alertsPaused%` and
`%alertsMuted%` say whether alerts are paused or muted now. For example: pause alerts when you switch to your "BRB"
scene, and resume them when you come back. See the [Overlays sub-actions](../../reference/sub-actions/overlays.md).

## Alerts from your own actions

Want an alert for something Cuebot has no alert for, like a `!hype` command or a channel point reward? Add the **Show
alert** sub-action to an action (see [How actions work](../actions/how-actions-work.md)):

| Setting | What to put in |
| --- | --- |
| **Design** | Which alert type's designs to use. The list shows these words: `custom` (Custom (actions), the default), `follower` (Follow), `subscriber`, `tip` (Tip / donation), `cheer`, `raid`, `superchat`, `kicks`, `redemption` (Channel points), `jewels`, `charityCampaignDonation` (Charity donation), `merch`. |
| **Name** | Who it is about. Starts as `%user%`, whoever started the action. |
| **Message** | The text. The **Custom (actions)** headline is just `{message}`, so this is what it shows. |
| **Amount** | A number, like 5. Starts as 1. Variations can check it. |
| **Currency** | For money, the currency code, like `USD`. Empty is fine otherwise. |
| **Platform** | `twitch`, `kick`, `rumble` or `youtube`. Starts as `%platform%`. Variations can check it. |

Your alert waits its turn behind other alerts, just like a real one, and picks variations the same way. The type you
pick must be ticked in the alert designer, or nothing shows.

Good to know:

- `{tier}`, `{sender}`, `{redemption}` and `{items}` are always empty in these alerts. `{formattedAmount}` is made
  from **Amount** and **Currency**.
- A box that holds only a `%variable%` with no value is sent empty. A box like `Hi %nope%` is sent as typed.
- These alerts do not count in event lists, goals or stream totals: they are only pop-ups.

### Example: a `!hype` alert

1. In the alert designer, click **Custom (actions)**. Leave **Headline** as `{message}`, upload a GIF under **Image or
   video**, pick a sound, and **Save**.
2. Make an action called `Hype alert` with a command trigger for `!hype` (see
   [Your first action](../actions/your-first-action.md)).
3. Add the sub-action **Show alert**: **Design** `custom`, **Message** `%user% wants HYPE!`.
4. Type `!hype` in chat. The alert plays on every overlay with an alert box.

## Mods and alert designs

With the [mod portal](../mods/mod-portal.md), you can let mods change each alert's text, picture or video, sound, look
and text-to-speech, and turn alerts and their variations on or off. Which variation plays when (the rules) stays with
you.

## Something wrong?

| What you see | What to do |
| --- | --- |
| No alerts at all | Is there an alert box on an overlay that is in OBS? Is **Pause alerts** pressed? Is the type ticked in the alert designer? |
| An alert has no sound | Is **Mute alerts** pressed? Is **Sound** set to **No sound**? With **Control audio via OBS** ticked on the browser source, check its slider in OBS. |
| Old donations did not pop up after a reconnect | That is on purpose: see [Missed alerts (catch-up)](#missed-alerts-catch-up). |
| The wrong variation plays | Variations are checked from the top. Move the special one up with **↑**, or check its **Chance (%)**. Try it with **Emulate**, not **Test this design**. |
| Channel point redemptions show no alert | **Channel points** is off at first. Tick it. |
| "Could not load the alert box: …" or "Preview failed: …" | The overlay server stopped. Check **Connect > Servers** and reload the page. |
| "This alert box was added with an older Cuebot, so it has no …" | Your alert box's code is an older copy. Add a new alert box to get the missing choices (see [the note above](#the-alert-box)). |
| A gift bomb plays dozens of alerts | Tick **Skip the alert for each receiver of a community gift** on the Subscriber type (see [Which events become which alert](#which-events-become-which-alert)). |
| A spoken alert is read twice | An older alert box speaks once per open copy of the overlay (two scenes, or the designer open in a browser). Add a new alert box, or close the extra copies. |
| My StreamElements variation never plays | In older alert boxes, tips count as **Donations**. Use **Donations**, or add a new alert box. |
| Mute did not silence a video alert | In older alert boxes, a video that is already playing keeps its sound. Press **Skip alert**, or add a new alert box. |
| A Patreon alert always says Tier 1 | Patreon has no Twitch-style tiers. Use `{tierName}` (new alert boxes) or `{formattedAmount}`. |
