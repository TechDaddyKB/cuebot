# Chat

The **Chat** page shows the chat of every platform you are connected to in one list: Twitch, YouTube, Kick and Rumble
together. You read it, write in it, see follows and tips arrive, and moderate people, all in one place. **Example:**
CozyCass writes on Kick and Kitsune on YouTube; both messages show up one after the other, each with its platform in
front.

!!! tip "Where to find it"
    **Chat** (left rail) › **Chat**. The list next to the rail is titled **Chat & Events**. Or press ++ctrl+k++ and type
    "chat".

![The Chat page: the chat with its platform filter on the left, Activity in the middle, and the Chatter, Mod log, Held and Mod tools tabs on the right](../../assets/shots/chat/chat-chat.png)

The page has three parts:

| Part | What it shows |
| --- | --- |
| **Chat** (left) | Every message, newest at the bottom, with the platform and the time in front. The send box is at the bottom. |
| **Activity** (middle) | Follows, subs, tips, raids, redemptions and stream on/off. |
| **The side tabs** (right) | **Chatter**, **Mod log**, **Held** and **Mod tools**. **Options** turns this part into **Chat options**. |

Is the Cuebot window narrow (less than about 1000 pixels wide)? Then **Activity** moves into a tab next to **Chatter**.

Cuebot keeps the last 500 messages and the last 500 activity lines on this page.

## The chat list

- **The filter** above the chat: **All** shows every platform. Click **Twitch**, **YouTube**, **Kick** or **Rumble**
  to show that one only. A platform button shows up once that platform has sent a message.
- **Click a message** to see who wrote it on the **Chatter** tab.
- **Right-click a message** for a menu: **Delete message**, **Timeout 1 minute**, **Timeout 10 minutes**,
  **Ban name…** (it asks **Yes, ban name** before it bans), your [quick actions](#quick-actions), and **Copy message to
  send box**. Only what the platform allows right now is in the menu. When a platform rounds a timeout, the menu says
  so, like "Timeout 1 minute (Kick: …)".
- **Coloured messages** are [highlights](#highlights). Hold the mouse over one to see why ("Mentions …", "Keyword …",
  "First message").
- A message from another channel of a **Twitch Shared Chat** shows that channel's name and picture (you can switch
  this off in [Chat options](#chat-options)).
- A deleted message is crossed out, also when a mod deleted it on the platform's website.

![Right-click on a Kick message: the menu offers Copy message to send box; Kick's chat buttons say (website)](../../assets/shots/chat/chat-message-menu.png)

### Buttons for the whole chat

When you click a message, or pick one platform in the filter, a row of buttons shows above the chat for that platform:
**Clear chat**, **Slow mode**, **Followers-only**, **Subscribers-only** and **Emote-only**. A button that ends in
**(website)** opens the platform's own page, because the platform does not let apps do it. For YouTube, a line under
the buttons shows how much [quota](moderation.md#youtube-quota) is left today. See
[Moderating your chat](moderation.md) for what each platform can do.

## Writing in chat

Type in the box at the bottom and press ++enter++, or click **Send**.

1. Pick **where** it goes in the first list: **All** (every connected platform) or one platform.
2. Pick **who** posts it in the second list:
    - **Default**: each platform's own setting.
    - **Broadcaster**: your channel.
    - **Bot**: your bot account. It shows only when a bot account is signed in on that platform (Twitch, YouTube or
      Kick).
3. Type your message and press ++enter++.

The line under the box says what happened, like "Sent to Twitch, Kick", or what went wrong.

- Type `:` and a few letters to pick an emote from a list.
- **Reply** on the **Chatter** tab puts `@name` in the box and picks that person's platform.

### Slash commands

These work in the send box. They are not sent to chat.

| Type | What it does |
| --- | --- |
| `/help` | Lists these commands under the box. |
| `/action name text` | Runs your action called *name*. It gets the selected message and person, and the text after the name as `%rawInput%`, `%input0%`, `%input1%`… |
| `/announce text` | Posts an announcement, on platforms that have them. |
| `/me text` | Posts an action line ("CozyCass waves"), on platforms that have them. |
| `/clear` | Empties this list on your screen. It deletes nothing on your channel. |
| `//text` | Sends text that starts with a slash, like `/shrug`. |

## Activity

**Activity** lists what happens on your channels: follows, subs, gift subs, tips, raids, redemptions and when a stream
goes on or off. The buttons on top (**All**, **Follows**, **Subs**, **Tips**, **Raids**, **Redemptions**, **Stream**,
**Other**) show one kind only. **Clear** empties the list; it deletes nothing on your channel.

## The side tabs

| Tab | When it shows | What it is for |
| --- | --- | --- |
| **Chatter** | Always | Click a message: who wrote it (name, platform, badges, pronouns), **Reply**, the **Moderation** buttons, their recent messages, and their mod log rows. With [identity links](identity-links.md) on, also **Linked accounts** and **Notes**. |
| **Mod log** | When moderation is set up | Every ban, timeout, unban, deletion and warning: yours, your mods' and those made on the platforms' websites. See [The mod log](moderation.md#the-mod-log). |
| **Held** | When a platform holds messages back (Twitch) | Messages AutoMod held back, with **Allow** and **Deny**. Its name shows how many wait, like **Held (2)**. |
| **Mod tools** | Same as Held | **Shield Mode**, **Unban requests** and **Blocked terms**. |
| **Activity** | Only on a narrow window | The Activity list. |

The moderation buttons, Held and Mod tools are explained in [Moderating your chat](moderation.md#twitch-held-messages-shield-mode-and-more).

## Chat options

Click **Options** (the gear, top right of the chat). The side tabs turn into **Chat options**. **Close** (or **Options**
again) brings the tabs back. Every change is saved at once.

![Chat options: Display, Highlights, Quick actions and Emotes (an older picture: it does not show every setting below)](../../assets/screens/chat-options.png)

### Moderation

This part shows only when moderation is available in your Cuebot.

| Setting | What it does | Default |
| --- | --- | --- |
| **Identity links (off by default)** | Lets you and your mods record that accounts on different platforms are one person, keep notes, and ban all of them at once. See [Linked accounts and linked bans](identity-links.md). | Off |
| **Automatic mirroring (off by default)** | A ban on one platform is copied to that person's verified and confirmed accounts. Needs identity links. | Off |

**Banned accounts and bots** (under Moderation):

| Setting | What it does | Default |
| --- | --- | --- |
| **Ignore follows from banned accounts** | Their follow gets no alert, no speech, no credit and no place in the feed. | On |
| **Ignore channel point redemptions from banned accounts** | The same for redemptions. Subs, cheers and tips are never ignored. | Off |
| **Keep banned accounts out of the credits** | Takes someone off this stream's [credits](credits.md) the moment they are banned. | On |
| **Treat known bots like banned accounts** | Applies the options above to common bots like Nightbot, and stops their chat being read aloud. | Off |
| **Read the Twitch ban list once a day** | So people you banned before you installed Cuebot count too. | On |
| **Your own bots (comma separated)** | Your own bot names, added to the list of known bots, like `NightOwlBot`. | Empty |

More about these: [Banned accounts and bots](moderation.md#banned-accounts-and-bots).

### Display

| Setting | What it does | Default |
| --- | --- | --- |
| **Show emotes as images** | Emotes show as little pictures. Unticked, you see their names as text. | On |
| **Show pronouns (Twitch, alejo.io)** | Shows he/she/they next to a Twitch chatter who set it on alejo.io, a pronoun website. Cuebot sends chatters' Twitch names to alejo.io to look them up. | Off |
| **Show the source channel in Twitch Shared Chat** | Shows the channel name and picture on messages from another channel of a shared chat. | On |
| **Chat text size** | How big chat messages are, from 10 to 28. | 13 |

### Highlights

A highlighted message gets a colour, so you do not miss it.

| Setting | What it does | Default |
| --- | --- | --- |
| **Mentions of these names** | Colours a message that says one of your names, with or without `@`. Type your names in the box under it, separated by commas, like `cozycass, cozybot`. | On (the name box starts empty) |
| **Keywords** | Messages with one of these words or phrases get a colour too, like `giveaway, raid`. Capital letters do not matter. | Empty |
| **First-time chatters (when the platform flags them)** | Colours the first message a person ever writes in your chat, so you can say hello. | On |

### Quick actions

Quick actions are your own buttons under the chat. Each one runs one of your [actions](../actions/how-actions-work.md)
for the message you selected.

1. Click **Add** next to **Quick actions**.
2. Type a **Label**: the words on the button, like `Shout out`.
3. Pick the **Action** that runs.
4. Pick when the button works:
    - **Message**: needs a selected message. The action gets the message (`%message%`, `%messageId%`, `%rawInput%`)
      and the person (`%user%`, `%userName%`, `%userId%`, `%platform%`).
    - **User**: needs a selected message, but the action gets only the person.
    - **Global**: always works, even with nothing selected. It gets the selection when there is one.

The buttons show under the chat and in each message's right-click menu. **Remove** deletes a button. The action also
gets `%quickAction%` (the label) and `%source%` = `chat`.

**Example:** a quick action **Shout out** (Message) that runs your shout-out action. Click Kitsune's message, then
click **Shout out**, and the action gets Kitsune's name in `%user%`.

### Emotes

| Setting | What it does | Default |
| --- | --- | --- |
| **7TV**, **BTTV**, **FFZ** | Also shows emotes from these extra-emote websites. | All on |
| **Refresh emotes** | Downloads the emote lists again, for example after you added new emotes. | |
| **Twitch user id**, **YouTube channel id**, **Kick user id** | Lets Cuebot load the emotes made for your channel. Leave them empty when the platform is connected: Cuebot then knows your channel. | Empty |

The line under the boxes says what was loaded.

### YouTube member emotes

YouTube sends member emotes to apps as text, like `:_cozyWave:`, with no picture. Add each one here and Cuebot shows
the picture in the chat and on your overlays.

1. Click **Import images** and pick the image files. Each file becomes an emote named after it: `cozyWave.png` becomes
   `:_cozyWave:`.
2. Or click **+ Emote** and fill in the row yourself: the code exactly as it shows in chat (capital letters matter),
   and a web address of the picture.
3. **Remove** deletes one.

## On your phone

The Cuebot phone app has a Chat page too. See [Chat on your phone](../mods/phone-app.md#chat-on-your-phone).

## Something wrong?

- **A platform is missing from the filter.** Its button shows only after that platform sent a message. Check it is
  connected (the chips at the top of the window).
- **No Bot in the second list.** No bot account is signed in for the platform picked in the first list. Sign one in on
  that platform's page, like **Platforms** › **Twitch** › tab **Accounts** › card **Bot account (optional)**.
- **"/announce is not supported on …"**: that platform has no announcements. Pick another platform in the first list.
- **"Unknown command /…"**: Cuebot read your message as a slash command. Type `//` to send a text that starts with a
  slash.
- **A quick action button is greyed out.** It needs a selected message: click one, or set it to **Global**.
- **A YouTube member emote shows as text.** Add it under **YouTube member emotes**, with the code exactly as it shows.
- **Moderation is missing from Chat options.** It shows only when moderation is available in your Cuebot.
