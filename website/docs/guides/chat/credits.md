# Credits

**Credits** are a thank-you list at the end of your stream, like the end of a film. Cuebot collects everyone who
helped, and your actions can use the list. **Example:** at the end of the stream an action writes "Thanks to our new
followers CozyCass and Kitsune, and to Night Owl for the raid!".

!!! tip "Where to find it"
    **On stream** (left rail) › **Credits**. The settings are in the **Collecting** part at the top. Or press ++ctrl+k++ and
    type "credits".

![On stream > Credits](../../assets/screens/page-credits.png)

## What gets collected

During your stream, Cuebot adds people from every connected platform to these sections:

- **Followers**, **Subscriptions**, **Gifted subscriptions**, **Cheers**, **Tips & donations**, **Raids** and
  **Redemptions**;
- **Chatters**, and the **Moderators**, **VIPs** and **Subscribers** it saw in chat.

Left out:

- you, the broadcaster, in the chat sections;
- names in **Never credit (bots)**;
- banned accounts, while **Keep banned accounts out of the credits** is on (it is, at first). It also takes someone off
  the list the moment they are banned. The switch is in [Chat options](chat-page.md#chat-options), under
  **Moderation** › **Banned accounts and bots**;
- a raid **you send** to another channel. Only raids that come to you count.

The **Get credits** sub-action reads the list into variables, for example for a "thanks to everyone" chat message, and
**Add to credits** puts in anyone else, like a "Special thanks" line. See the
[credits sub-actions](../../reference/sub-actions/credits.md).

!!! note "The Credits roll widget is separate"
    The **Credits roll** overlay widget does not read this list. It makes its own from the stream totals (this
    stream's followers, subscribers, tippers, cheerers and raiders), so **Never credit**, **Reset credits** and
    **Show test data** here do not change it. See [Credits roll](../overlays/widgets/credits-roll.md).

## Every setting

![The Collecting part with Start fresh, Reset after and Reset credits](../../assets/screens/card-collecting.png)

| Setting | What it does | Default |
| --- | --- | --- |
| **Start fresh when a stream goes live** | Clears the list each stream. Only a new stream counts: a platform that drops and comes back, or one you add while already live on another, keeps the list. A stream is new when no platform was live for the last 10 minutes. | On |
| **Reset after** … **idle hours** | Empties the list after that many hours with no new events. 0 means never. | 12 |
| **Credit everyone who chatted** | Untick it to leave out people who only wrote in chat. | On |
| **Never credit (bots)** | Names that never appear, separated by commas, like `Nightbot, StreamElements`. | Empty |
| **Reset credits** | Empties the list now. | |
| **Show test data** | Fills the view with pretend names, so you can see how it looks. The real list is not changed. | |

**Overlay JSON**, at the bottom of the page, shows the list as text, the way an overlay or a script gets it from
**Get credits**.

## Something wrong?

- **The list is empty.** Nothing happened yet this stream, or **Reset after** emptied it. Click **Show test data** to
  see what it would look like.
- **A bot is in the list.** Add its name to **Never credit (bots)**.
- **You are not in the chatters.** That is on purpose: the broadcaster is left out.
- **The list was cleared mid-stream.** Every platform was offline for more than 10 minutes, so the next go-live counted
  as a new stream.
