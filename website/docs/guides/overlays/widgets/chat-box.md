# Chat box

The **Chat box** shows your chat on stream. Messages from Twitch, YouTube, Kick and Rumble all land in one list, each
with a small tag that says where it came from. It shows emotes, badges and pronouns, and it can show follows, subs and
tips as lines in the chat.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Chat box**. In
    the [designer](../overlay-designer.md): **+ Add** › **Chat box**, or **Chat box (YouTube popout layout)**. To
    change it, click **Edit…** on its row.

![The chat box in the widget editor](../../../assets/screens/widget-chatbox.png)

## Where the messages come from

Every platform you connected on the **Platforms** pages sends its chat here. Nothing else to set up: if Cuebot reads a
platform's chat, the chat box shows it. When a moderator deletes a message, or times out or bans someone, those messages
disappear from the chat box too.

The follow, sub, tip, Super Chat, cheer, Kicks and raid lines come from the same events as your
[alerts](../alerts.md).

**Emotes** come from the platform itself (Twitch and Kick), from the YouTube member emotes you added by hand (YouTube
sends none with a picture), and from **7TV**, **BetterTTV** and **FrankerFaceZ**. Those three are on at first; switch
them on or off at **Chat** › **Chat** › **Options** (the gear) › **Emotes** (see [The Chat page](../../chat/chat-page.md)).
7TV works for Twitch, YouTube and Kick, BetterTTV for Twitch and YouTube, FrankerFaceZ for Twitch only.

**Pronouns** come from the free [pronouns.alejo.io](https://pronouns.alejo.io) extension, which Twitch chatters use to
set their pronouns. They only exist for Twitch, and only show when you turn them on in Cuebot's chat options (see
[Limits](#limits)).

## Set it up

1. Go to **On stream** › **Overlays & Widgets**.
2. On your overlay's row, click **Add Cuebot widget** › **Chat box**. Cuebot puts it in the lower left: 480 × 600
   pixels on a landscape canvas. On a vertical canvas (for phones) it takes the whole width of the lower half.
3. Change **X**, **Y**, **W** and **H** on its row, or drag it in the [designer](../overlay-designer.md).
4. Click **Edit…** on the chat box's row. The widget editor opens in your browser (see
   [Widgets](index.md#change-a-widgets-settings)).
5. Change what you like, then click **Save**.

In the designer, **+ Add** › **Chat box (YouTube popout layout)** adds the same chat box with **Layout** already set
to the YouTube popout layout.

![Every settings group of the chat box](../../../assets/screens/widget-chatbox-settings.png)

## Every setting

### Layout

| Setting | What it does | Default |
| --- | --- | --- |
| **Layout** | **Cuebot chat box** is Cuebot's own look. **YouTube popout (for YouTube chat CSS themes)** builds the chat like YouTube's popout chat, so a ready-made YouTube chat theme (CSS you find online) works. Paste that CSS in the **My CSS** tab. | Cuebot chat box |
| **New messages appear at the** | **Bottom** (like most chats: new lines push old ones up) or **Top**. | Bottom |
| **Messages shown at most** | How many messages stay on screen, 1 to 100. The oldest goes when a new one comes. | 20 |
| **Hide messages after (seconds, 0 = never)** | Each message fades away after this many seconds, 0 to 3600. 0 keeps them until they are pushed out. | 0 |
| **Animation** | How a new message comes in: **Slide in**, **Fade in** or **None**. | Slide in |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name, like `Poppins`. | Inter |
| **Text size** | Size of the text, 10 to 48 pixels. | 18 |
| **Message colour** | Colour of the message text. | white (`#ffffff`) |
| **Message background** | The box behind each message. The `rgba(...)` value is a colour with see-through: the last number is how solid it is, from 0 (invisible) to 1 (solid). | dark, see-through (`rgba(16, 18, 24, 0.72)`) |
| **Corner rounding** | How round the corners of each message box are, 0 (square) to 24. | 10 |
| **Use chatters' name colours** | Shows each name in the colour the chatter picked on their platform. Off: names use the message colour. | on |

### Details

| Setting | What it does | Default |
| --- | --- | --- |
| **Show which platform each message is from** | A small **TWITCH**, **KICK**, **RUMBLE** or **YOUTUBE** tag before the name. | on |
| **Show the source channel in Twitch Shared Chat** | When you are in a Twitch Shared Chat session, messages from the other channels get that channel's picture and name, so you can see where they were written. | on |
| **Show badges** | Moderator, subscriber, VIP and other badges. | on |
| **Show profile pictures (where the platform has them)** | A small round picture next to the name. | off |
| **Show pronouns (Twitch chatters who set them; needs Show pronouns on in Cuebot's Chat page options)** | Pronouns like `she/her` after the name, for Twitch chatters who set them on pronouns.alejo.io. It only works when **Show pronouns (Twitch, alejo.io)** is also ticked in Cuebot's chat options (see [Limits](#limits)). Chat boxes added before the update show the shorter label "Show pronouns (Twitch chatters who set them)"; it works the same. | on |
| **Show follows, subs, tips and raids in the chat** | Adds lines like "Bob followed" or "Ann tipped $5.00" between messages. | on |

### Filters

| Setting | What it does | Default |
| --- | --- | --- |
| **Hide commands (messages starting with !)** | Leaves out `!commands`, so chat on stream stays readable. It only hides messages, not alert lines. | on |
| **Hide these users (comma separated)** | Chatters whose messages never show, like your bots. Type their login name (the name in their channel's web address), not the display name. Capitals do not matter. Their alerts still show as alert lines. | `Nightbot, StreamElements, Streamlabs` |

### Platform colours

| Setting | What it does | Default |
| --- | --- | --- |
| **Twitch colour** | The platform tag and the thin line on the left of Twitch messages. | `#9146FF` |
| **Kick colour** | The same for Kick. | `#53FC18` |
| **Rumble colour** | The same for Rumble. | `#85C742` |
| **YouTube colour** | The same for YouTube. | `#FF0033` |

### Test

| Setting | What it does | Default |
| --- | --- | --- |
| **Send a test message** | A button: puts a pretend message from "Cuebot" in the preview, so you can see your settings. | |

## What it reacts to

- **Chat messages** from every connected platform. A message with no text (like a Super Chat without a comment) is
  left out; its alert line says it all.
- **Deleted messages, timeouts and bans**: those messages are taken off.
- **Alerts**, when **Show follows, subs, tips and raids in the chat** is ticked:

| Alert | Line |
| --- | --- |
| Follow | "Bob followed" |
| Sub | "Ann subscribed", or "Ann subscribed for 12 months" |
| Gift sub | "Ann gifted a sub to Cy" |
| Gift bomb | "Ann gifted 5 subs", then one "Ann gifted a sub to …" line for each viewer who got one |
| Tip | "Ann tipped $5.00" |
| Super Chat | "Ann sent a $5.00 Super Chat" |
| Cheer | "Ann cheered 100 bits" |
| Kicks | "Ann sent 100 Kicks" |
| Raid | "Dee raided with 25 viewers" |

Alert lines wait while overlay alerts are paused, and catch up when you resume. Chat messages never wait.

## Limits

- **Pronouns need the Chat page option.** Pronouns only show when **Show pronouns (Twitch, alejo.io)** is ticked at
  **Chat** › **Chat** › **Options** (off at first). Ticking it sends your Twitch chatters' names to alejo.io to look up
  their pronouns.
- **Pronouns show from a chatter's second message.** Cuebot looks up a chatter's pronouns when their first message
  comes in, and does not hold that message back. It remembers them for 30 minutes.
- **The YouTube popout layout** never shows the platform tag or pronouns, and always shows profile pictures when the
  platform sends them, whatever **Show profile pictures** says. Only **Show badges** works there.
- Merch, charity donations, Jewels and channel point redemptions get no alert line.
- Money in alert lines uses the currency of each tip or Super Chat.

## Try it

In the editor, pick a platform next to **Emulate** and click **Chat** for a pretend message from that platform.
**Follow**, **Sub**, **Resub**, **Gift subs**, **Cheer** and **Raid** add the alert lines (when **Show follows, subs,
tips and raids in the chat** is ticked).

![The chat box preview after some emulated events](../../../assets/screens/widget-chatbox-emulated.png)

## Ideas

- **A chat that clears itself:** set **Hide messages after** to `30`. Old messages fade, so the chat box is empty when
  chat is quiet.
- **Chat on a vertical stream:** add the chat box to a **Vertical (1080 × 1920)** overlay. It fills the lower half.
- **A YouTube chat theme:** set **Layout** to **YouTube popout**, then paste the theme's CSS into **My CSS** and save.
  Messages from every platform get the theme. The platform is in `data-service` on each message, if you want to style
  them apart.
- **Style Shared Chat messages:** messages from another channel in a Twitch Shared Chat carry `data-source` (that
  channel's name), so you can colour them in **My CSS**.

## Something wrong?

- **No messages.** Check that Cuebot reads the chat: messages show on **Chat** › **Chat**. Check that the overlay is in
  OBS (see [Overlays](../overlays.md)), and that the chat box's row has a sensible size.
- **A message is missing.** It may start with `!` (and **Hide commands** is ticked), or come from a name in **Hide
  these users**. A Super Chat with no text has no message line; it shows only as an alert line.
- **A user in Hide these users still shows.** Type their login name, not their display name. Their alerts always show.
- **No pronouns for a chatter.** Tick **Show pronouns (Twitch, alejo.io)** at **Chat** › **Chat** › **Options**. They
  show from the chatter's second message, only on Twitch, and only if the chatter set
  them on pronouns.alejo.io.
- **No profile pictures.** Not every platform sends them. Tick **Show profile pictures** to show the ones that come.
- **7TV, BTTV or FFZ emotes show as words.** Check that they are ticked at **Chat** › **Chat** › **Options** ›
  **Emotes**, and click **Refresh emotes** there.
- **The YouTube theme does nothing.** Check that **Layout** is **YouTube popout**, and that the CSS is in **My CSS**,
  then click **Save**.
