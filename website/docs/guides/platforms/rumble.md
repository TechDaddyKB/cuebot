# Rumble

Connect Cuebot to your Rumble channel, and it sees followers, subscribers, gifted subscriptions and rants (paid chat
messages), knows when you are live, and reads your chat. For example: thank every rant in chat, or play a sound for a
new follower.

!!! tip "Where to find it"
    **Platforms** (left rail) › **Rumble**. The page has the cards **Connection**, **Send chat (optional)** and
    **Moderation**. Or press ++ctrl+k++ and type "rumble".

![Platforms > Rumble, connected (the channel is offline), with the Connection, Send chat (optional) and Moderation cards](../../assets/shots/platforms/platforms-rumble.png)

!!! warning "Reading is official, writing is not"
    Reading works with Rumble's official Live Stream API, a "key link" from Rumble, and was tried with a real Rumble
    channel. Rumble has **no** official way for apps to write in chat or moderate. Cuebot does those the way the Rumble
    website does, so they may stop working if Rumble changes its site, and they are not confirmed with the real Rumble
    yet. Signing in to write sends your password to rumble.com, like the website's own login. See
    [What's experimental](../help/experimental.md).

## Connecting

1. On rumble.com, open your account menu, then **Live Stream API**, or go straight to
   [rumble.com/account/livestream-api](https://rumble.com/account/livestream-api). Make a key and copy the **whole**
   web link. Rumble's guide: [How to use Rumble's Live Stream API](https://rumble.support/en/help/how-to-use-rumble-s-live-stream-api).
2. In Cuebot, go to **Platforms › Rumble** and open the **Connection** card.
3. Paste the link into the box. It starts with `https://rumble.com/-livestream-api/get-data?key=`. Treat it like a
   password.
4. Click **Connect**.

Cuebot now checks the link every few seconds for followers, subscribers, gifted subscriptions, rants and whether you
are live. Rumble's API gives at most 50 recent chat messages or rants per check, so while you are live Cuebot reads
the chat itself through Rumble's (unofficial) live chat stream.

**To write in chat (optional):**

1. Open the **Send chat (optional)** card.
2. Type your **Rumble username** and **Password**.
3. Click **Sign in**. Cuebot keeps only the login session, never your password. **Sign out** forgets it; Cuebot can
   still read chat then, but not post.

| Setting | What it does | Default |
| --- | --- | --- |
| Key link | The private web link from Rumble's Live Stream API page. | empty |
| **Check every (seconds)** | How often Cuebot asks Rumble for news. Lower is faster but asks Rumble more often. | 10 (5–300) |
| **Connect automatically** | Connects to Rumble every time Cuebot starts. | on |
| **Rumble moderation through unofficial endpoints** | See below. | off |

## Moderation

![The Moderation card with the unofficial moderation switch and Rumble's warning](../../assets/shots/platforms/card-rumble-moderation.png)

Rumble has no official way for apps to moderate. At first, the **Delete**, **Timeout** and **Ban** buttons on the
**Chat** page open your Rumble chat so you do it there.

Ticking **Rumble moderation through unofficial endpoints** (card **Moderation**) lets Cuebot do it itself, with your
chat sign-in, while you are live:

- a timeout becomes a **5-minute mute** (or a mute until the stream ends, for anything longer);
- a ban becomes a **permanent mute**;
- unmuting is always done on Rumble's website.

Rumble's terms do not allow automated use of its website without Rumble's written permission. Rumble could act against
your account. Use it at your own risk. Cuebot never lets mods act against your own Rumble channel or the account Cuebot
chats as. See [Moderating your chat](../chat/moderation.md#rumble).

## Rumble in your actions

- **Triggers**: **Chat message**, **Chat command**, **Follow**, **Subscription**, **Gift subscriptions**, **Rant**,
  **Stream online**, **Stream offline**. See [Rumble triggers](../../reference/triggers/rumble.md).
- **Sub-action**: **Send chat message** (needs the chat sign-in; unofficial). See
  [Rumble sub-actions](../../reference/sub-actions/rumble.md).

Rumble has no way for apps to change your category, so [Game categories](game-categories.md) leaves it out.

## Something wrong?

- **Connect fails.** Copy the **whole** link again from the Live Stream API page; it must contain `key=`. If you
  deleted the key on Rumble, make a new one.
- **Reading works, sending doesn't.** Sign in again in **Send chat (optional)**. If it still fails, Rumble may have
  changed its website.
- **Someone else has your key link.** Delete the key on
  [rumble.com/account/livestream-api](https://rumble.com/account/livestream-api) and paste a new one.

**Sign out** and the other buttons work the same as on every platform: see [Your platforms](index.md).
