# Kick

Sign Cuebot in to Kick, and it reads your chat, sees follows, subs, gifts and KICKs, writes messages, and runs your
channel: for example, set your title and category, run an ad break or answer channel reward redemptions.

!!! tip "Where to find it"
    **Connect** (left rail) › **Kick**. The page has the cards **Connection**, **Channel**, **Channel rewards**,
    **Ads**, **Kick app and sign-in**, **Events** and **Send a test message**. Or press ++ctrl+k++ and type "kick".

![Connect > Kick before sign-in, with Connection, Channel and Kick app and sign-in open](../../assets/shots/platforms/connect-kick.png)

!!! warning "Kick chat uses an unofficial way in"
    Cuebot hears your Kick chat and most events through the same real-time connection the Kick website uses. Kick does
    not offer this to apps officially, so it can break when Kick changes its site. Kick's official events (below) keep
    the important ones coming. See [What's experimental](../help/experimental.md).

## Signing in

1. In your browser, log in to Kick as your streaming account.
2. Go to **Connect › Kick** and open the **Kick app and sign-in** card.
3. Click **Sign in broadcaster**.
4. Approve Cuebot in the browser window that opens. Kick sends you back to Cuebot. While waiting, **Open page again**
   opens the Kick page once more and **Cancel** stops.
5. Leave **Connect automatically on startup** ticked (card **Connection**), so Cuebot connects every time it starts.

![The Kick app and sign-in card: Sign in broadcaster, Sign in bot account, and Advanced: use my own Kick app](../../assets/shots/platforms/card-kick-kick-app-and-sign-in.png)

**Bot account (optional):** click **Sign in bot account** while logged in to Kick as the bot (see
[Broadcaster account and bot account](index.md#broadcaster-account-and-bot-account)). **Sign out bot** removes it.

**Check it:** open **Send a test message**, type a **Message**, tick **As bot** if the bot should send it, and click
**Send**. Everyone in chat sees it.

**When Cuebot learns something new.** If the **Connection** card shows a red line **Sign in again to let Cuebot …**,
and the **Kick app and sign-in** card says "Needs sign-in: permissions are missing", Cuebot can now do something (like
running ads) that your old sign-in did not allow. Click **Sign in broadcaster** once more and approve it.

**Your own Kick app (advanced):** only needed if your copy of Cuebot has no Kick app of its own. On kick.com, first
turn on two-factor sign-in (2FA): without it, Kick does not let you use the developer page. Then go to
**Settings › Developer** and create an app, with the redirect address Cuebot shows (`http://localhost:47582/callback`
at first). Then open **Advanced: use my own Kick app**, paste the **Client ID** and **Client Secret**, and sign in
again. Change **Redirect port** (1024–65535, 47582 at first) only if another program uses that port, and update the
redirect address in your Kick app to match. Kick's guide:
[OAuth 2.1 flow](https://docs.kick.com/getting-started/generating-tokens-oauth2-flow).

## Kick's events

![The Events card: real-time chat, the channel id boxes, the check interval, the relays and 7TV](../../assets/shots/platforms/card-kick-events.png)

Cuebot looks up your channel by itself. If kick.com blocks that, open `kick.com/api/v2/channels/YOURNAME` in your
browser and copy the number after `"id"` into **Channel id (automatic)**, and the number after `"chatroom"` → `"id"`
into **Chatroom id (automatic)**.

Some things, like KICKs gifts and channel reward redemptions, Kick only sends reliably as its official events. With
Cuebot's own Kick app (the normal case), **Receive Kick's official events through Cuebot's relay (recommended)** is on:
Kick sends them to Cuebot's event service, which passes yours, encrypted, only to your Cuebot. Nothing else is needed.
The line under it shows whether it works.

| Setting | What it does | Default |
| --- | --- | --- |
| **Real-time chat and channel events (Kick's website websocket, unofficial)** | How chat arrives at all, plus most events, as they happen. | on |
| **Channel id (automatic)** / **Chatroom id (automatic)** | Your channel's hidden numbers. Empty: Cuebot finds them. | empty |
| **Check channel (live, viewers, title) every (seconds)** | How often Cuebot asks Kick if you are live, how many watch and your title. | 60 (15–3600) |
| **Receive Kick's official events through Cuebot's relay (recommended)** | Follows, subs, gifts, KICKs, reward redemptions, bans and going live, straight from Kick. | on |
| **Also receive chat that way** | Kick lets Cuebot's app receive chat this way for only 1,000 channels in total until Kick verifies it ([Kick: subscribing to events](https://docs.kick.com/events/subscribe-to-events)). Leave it off unless real-time chat doesn't work. | off |
| **Register webhook events for my own relay (with my own Kick app)** | Only with your own Kick app and your own relay: Kick sends events to the address you set in that app. See [Webhooks](../services/webhooks.md). | off |
| **Watch this channel's 7TV emote set in real time** | Needed for the **7TV emote added** and **7TV emote removed** triggers. | on |

## Your channel

The **Channel** card shows your channel, whether you are live, your title, category, tags and **Subscribers** (active
subscriptions, gifted ones included). **Refresh** asks Kick again.

- Type a **New stream title** and click **Set title**.
- Type a **Category name or id** (the name the way Kick writes it, or Kick's category number) and click **Set
  category**.
- Type **Tags, separated by commas** (up to 10) and click **Set tags**. Leaving it empty removes every tag.
- **Send stream key to OBS** sets OBS to stream to your Kick channel: Cuebot reads your stream address and key from Kick
  and puts them into OBS's stream settings, so you never copy the key. It only shows when OBS is set up, and OBS must be
  connected and not streaming.

Want Cuebot to set the category to the game you start? See [Game categories](game-categories.md).

## Channel rewards

Open the **Channel rewards** card. It works like the Twitch rewards editor.

1. Click **Load from Kick** to list your rewards, or **+ Reward** to start a new one (Ctrl+D copies the selected one).
2. Pick a reward and change it (see the table).
3. Click **Save to Kick**. **Delete** removes it.

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The name viewers see, up to 50 characters. | empty |
| **Cost** | How many Kick points it costs (at least 1). | |
| **Colour** | The reward's colour. | |
| **Description** | Up to 200 characters. | empty |
| On/off switch | Off: viewers don't see it. | on |
| **Paused** | Viewers see it but can't use it now. | off |
| **Viewer input required** | The viewer must type something. | off |
| **Skip the request queue** | Marks redemptions as done straight away. | off |
| **Group** (Cuebot only) | Lets actions switch every reward of a group together. | empty |
| **Persist counter** / **Persist per-user counters** (Cuebot only) | Keep the counts from one stream to the next. | off |
| **Reset counters** (Cuebot only) | Sets the counts back to zero. | |

Kick has no cooldowns or per-stream limits for rewards. Kick allows **50 rewards per channel**, enabled and disabled;
above the list Cuebot shows how many you use, and at 50, **+ Reward** turns off. Kick only lets the app that made a
reward change it ([Kick: channel rewards](https://docs.kick.com/apis/channel-rewards)). Kick does not say which app
made a reward, so Cuebot remembers the ones it made. Rewards made on kick.com are listed with a note, and Kick refuses
changes to them, but they still start your actions. The group and counter settings work for every reward.

To run an action when a reward is redeemed, give it the Kick **Reward redemption** trigger and pick the reward's title
(empty matches every reward). Its **Status** filter picks **Any**, **pending**, **accepted** or **rejected**
redemptions. With **Any**, the action runs again when you accept or reject the same redemption; the counters, the activity
feed and the alert only take each redemption once. The trigger matches by title, so after renaming a reward, pick the new title in its trigger too.

## Ads

Open the **Ads** card. Your channel must be enrolled in Kick ads first: **Enroll in ads** does that once.

1. Set **Length (seconds)**: 7 to 90 (30 at first).
2. Click **Run ad break**.

**Check ads** shows how many ad breaks you have left; Kick decides how many you may run in a period
([Kick: ads](https://docs.kick.com/apis/ads)). Actions can do the same with **Run ad break** and **Get ad status**.

## Kick in your actions

See the [Kick triggers](../../reference/triggers/kick.md) and [Kick sub-actions](../../reference/sub-actions/kick.md)
reference for every setting and variable.

- **Triggers**, for example: **Chat message**, **Follow**, **Subscription**, **Gift subscription**, **Mass gift
  subscription**, **Kicks gifted**, **Raid / host**, **Reward redemption**, **Stream online** / **offline**,
  **7TV emote added** / **removed**, **User banned**, **User timed out**.
- **Channel**: **Set channel title**, **Set channel category**, **Set channel tags**, **Get channel info** (any channel,
  with your subscriber counts for your own), **Get subscriber count**, **Is a user live?** (handy for shout-outs),
  **Find live streams** in a category (handy for picking someone to host), **Get KICKs leaderboard** (your top gifters
  this week, month or of all time, 1 to 100 places).
- **Rewards**: all the **Reward: …** steps (create, delete, set enabled, paused, title, cost, description, colour,
  viewer input or skip queue, accept or reject a redemption, accept or reject all pending), the **Reward group** steps,
  and **Configure rewards**.
- **Moderation**: **Ban user**, **Unban user**, **Timeout user** (Kick counts whole minutes, so a timeout is rounded up
  to minutes), **Remove timeout**, **Delete chat message**.

## Something wrong?

- **No chat, but events work.** The unofficial real-time connection is off or broken. Check that **Real-time chat and
  channel events** is ticked; if Kick changed its site, try **Also receive chat that way**.
- **Cuebot can't find your channel.** Fill **Channel id** and **Chatroom id** by hand (see [Kick's events](#kicks-events)).
- **KICKs or reward redemptions don't arrive.** Check the line under **Receive Kick's official events through Cuebot's
  relay** on the **Events** card.
- **A reward can't be changed.** Kick only lets the app that made it change it; edit it on kick.com.
- **"Sign in again to let Cuebot …"**. Click **Sign in broadcaster** and approve the new permissions.

What **Connect**, **Connect automatically on startup** and **Sign out** do is the same on every platform: see
[Your platforms](index.md).
