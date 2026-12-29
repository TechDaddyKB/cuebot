# Twitch

Sign Cuebot in to Twitch, and it reads your chat, sees follows, subs and raids, and can run your channel for you: for
example, change your title, start a poll or time out a spammer without opening Twitch.

!!! tip "Where to find it"
    **Connect** (left rail) › **Twitch**. The page has seven tabs: **Accounts**, **Channel**, **Rewards**,
    **Power-ups**, **Polls & predictions**, **Moderation** and **Settings**. Or press ++ctrl+k++ and type "twitch".

![Connect > Twitch > Accounts with Sign in, Broadcaster account, Bot account and Send a test message open](../../assets/shots/platforms/connect-twitch-accounts.png)

## Signing in

1. Go to **Connect › Twitch**, tab **Accounts**.
2. Open the **Sign in** card and click **Sign in with Twitch**.
3. Twitch opens in your browser, and Cuebot shows a code in big letters. Check that the code on the Twitch page is
   the same, then confirm it on Twitch. Closed the browser by mistake? Click **Open page again**. Changed your mind?
   Click **Cancel**.
4. Cuebot connects by itself.
5. Leave **Connect automatically on startup** ticked (card **Broadcaster account**), so Cuebot connects every time it
   starts. If your internet isn't up yet when Cuebot starts, it keeps trying (see
   [Connecting when Cuebot starts](index.md#connecting-when-cuebot-starts)).

![The Sign in card with Sign in with Twitch and the Advanced part for your own Twitch application](../../assets/shots/platforms/card-twitch-sign-in.png)

**Your own Twitch application (advanced):** only needed if your copy of Cuebot comes without a Twitch app of its own.
First turn on two-factor authentication in your Twitch account (Twitch asks for it before you can make an application).
Then create one at [dev.twitch.tv/console](https://dev.twitch.tv/console) with category **Chat Bot**, client type **Public**
and redirect address `http://localhost`. Then open **Advanced: use my own Twitch application** in the **Sign in** card,
paste its **Client ID** (no secret needed) and sign in again. Leave it empty to use Cuebot's app. Twitch's guide:
[Registering your app](https://dev.twitch.tv/docs/authentication/register-app/).

**Bot account:** open the **Bot account (optional)** card, click **Sign in bot**, then confirm the code while logged in
to Twitch as the bot (see [Broadcaster account and bot account](index.md#broadcaster-account-and-bot-account)). The
same card has:

- **Send chat messages as the bot** and **Send whispers as the bot** (both ticked at first);
- **Reconnect bot**, for when the bot lost its connection;
- **Sign out bot**, after which messages come from your own account again.

**Check it:** open the **Send a test message** card, type a **Message**, pick who sends it (**Default** uses the bot if
it is signed in and chosen above, otherwise you), and click **Send**. Real viewers see it.

**Staying signed in:** Twitch asks apps to check every hour that a sign-in still works
([Twitch: validating tokens](https://dev.twitch.tv/docs/authentication/validate-tokens/)), and Cuebot does so even
while you are not connected. If Twitch stopped accepting it (you changed your password, or removed Cuebot under
Twitch's **Settings › Connections**), the status turns red and asks you to sign in again.

## Permissions

Cuebot asks Twitch for permissions (Twitch calls them "scopes") when you sign in. To choose them, go to the
**Settings** tab and open the **Permissions (scopes)** card.

- **Request everything** ticks every permission, so all Twitch features work.
- **Minimal (chat and alerts)** ticks only reading and writing chat, follows, subs, bits and channel point
  redemptions. Moderation, polls, rewards and the rest then don't work.
- Some boxes can't be unticked: reading and writing chat are always asked for.
- After a change, **sign in again** on the **Accounts** tab. Until then the card says so.

Anything that needs a missing permission is skipped, and a warning goes to the log. The **Event availability** card
(also on **Settings**) lists events Twitch is not sending you, for example because the bot is no longer a moderator.
Newer Cuebot versions ask for a few more permissions (AutoMod settings, your stream schedule, blocking users): sign in
again once to use those features. Every permission is listed in
[Twitch's scope list](https://dev.twitch.tv/docs/authentication/scopes/).

## Channel

Your stream's info, and buttons for things you do while live.

![Connect > Twitch, tab Channel: the Stream info and Quick actions cards](../../assets/shots/platforms/connect-twitch-channel.png)

**Stream info:**

1. Click **Load from Twitch** to see your **Title**, **Category** and **Tags**.
2. Change the **Title** (up to 140 characters).
3. To pick another category, type part of its name under **Find a category**, click **Search**, then click a result.
   You can't type in the **Category** box itself.
4. Type **Tags**, separated by commas: at most 10, letters and digits only.
5. Tick **Branded content (sponsored stream)** when a company pays you for this stream.
6. Click **Save to Twitch**.

**Quick actions:**

- **Create marker** puts a bookmark in your video at this moment (type a **Marker description** first if you like).
- **Create clip** saves the last moments as a Twitch clip.
- **Run ad** starts an ad break; pick its length first in the list next to it (30, 60, 90, 120, 150 or 180 seconds).
  **Snooze next ad** pushes the next planned one back a little; Twitch only allows a few snoozes.
- **Start raid** sends your viewers to the **Channel to raid**; **Cancel raid** stops it before it happens.
- **Send shoutout** shows your viewers a card recommending the **Channel to shout out**.

Want Cuebot to set the category to the game you start? See [Game categories](game-categories.md).

## Rewards

Your channel point rewards.

![Twitch > Rewards with a new reward called Bonk that costs 250 points](../../assets/shots/platforms/connect-twitch-rewards.png)

1. Click **Load from Twitch** to see them, or **+ Reward** to make a new one.
2. Pick a reward and change it (see the table).
3. Click **Save to Twitch**. **Delete** removes it from Twitch for good.

Twitch only lets Cuebot change rewards Cuebot made: rewards you made on the Twitch website show as
**Created outside Cuebot: read-only**, but they still start your actions. Twitch allows **50 rewards per channel**,
enabled and disabled, wherever they were made. Above the list Cuebot shows how many you use; at 50, **+ Reward** turns
off until you delete one. ([Twitch: channel points](https://dev.twitch.tv/docs/api/reference/channel-points))

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The name viewers see, up to 45 characters. | empty |
| **Cost** | How many channel points it costs. | |
| **Colour** | The button colour, as `#` and six letters or digits, like `#9146FF`. | |
| **Prompt** | The text viewers see when they pick it, up to 200 characters. You can change it later, but Twitch does not let apps empty it. | empty |
| **Global cooldown (s, 0 = off)** | After anyone uses it, nobody can for this many seconds (up to 7 days). | 0 |
| **Max per stream (0 = off)** | How often everyone together may use it in one stream. | 0 |
| **Max per user per stream (0 = off)** | How often one viewer may use it in one stream. | 0 |
| On/off switch | Off: viewers don't see it. It is not deleted. | on |
| **Paused** | Viewers see it but can't use it for now. | off |
| **User input required** | The viewer must type a message; your action reads it as `%input%`. | off |
| **Skip the request queue** | Marks redemptions as done straight away. | off |

These last settings stay in Cuebot and are not sent to Twitch; they are saved right away:

| Setting | What it does | Default |
| --- | --- | --- |
| **Group** | A name of your choice. Actions can switch every reward with the same group on or off together (**Reward group** sub-actions). | empty |
| **Persist counter** | Keeps the reward's total count from one stream to the next. Unticked, it starts at zero each time you go live. | off |
| **Persist per-user counters** | The same for each viewer's own count. | off |
| **Reset counters** | Sets the total and every viewer's count back to zero. | |

To run an action when a reward is redeemed, give it the **Channel point reward** trigger and pick the reward's title
(empty matches every reward). It matches by title, so after renaming a reward, pick the new title in its trigger too.

## Power-ups

Your custom Power-ups: rewards viewers buy with bits. Cuebot cannot create, change or delete them yet, so make
and edit them on your Twitch dashboard (**Viewer Rewards › Power-ups**). **Load from Twitch** lists them here with
their bits price, state, limits and cooldown, and shows how many of Twitch's **50 custom Power-ups** you use. Loading
them needs the Community (bits) permission. The **Custom power-up redemption** trigger starts an action when one is
used. ([Twitch: bits reference](https://dev.twitch.tv/docs/api/reference/bits))

![Connect > Twitch, tab Power-ups](../../assets/shots/platforms/connect-twitch-power-ups.png)

## Polls & predictions

Start a Twitch poll or prediction, end it, and pick the winning outcome. A poll question can be up to 60 characters,
a prediction question up to 45, and each choice or outcome up to 25. Bets stay open for 1 to 1800 seconds. See
[Polls and predictions](../chat/polls-and-predictions.md).

![Connect > Twitch, tab Polls & predictions: the Poll and Prediction cards](../../assets/shots/platforms/connect-twitch-polls-predictions.png)

## Moderation

Keep your chat friendly.

![Connect > Twitch, tab Moderation: the User, Chat modes and Announcement cards](../../assets/shots/platforms/connect-twitch-moderation.png)

**User** card: type a **User name**, then:

- **Timeout** for the seconds in **Timeout (s)** (600 = 10 minutes; at most 14 days);
- **Ban** (click twice within 5 seconds to confirm), **Unban / untimeout**;
- **Warn**: the viewer must accept the warning before they can chat again. It needs a **Reason**.
- **Add VIP**, **Remove VIP**, **Add moderator**, **Remove moderator** change their badges.

The viewer sees the **Reason** of a warning. The reason of a ban or timeout goes to Twitch for your moderators.

**Chat modes** card: tick the modes, then press **Apply**. Nothing changes until you do. **Load current** shows what
is on right now.

| Setting | What it does | Range |
| --- | --- | --- |
| **Emote-only** | Only emotes, no words. | |
| **Follower-only (minutes followed)** | Only people who followed at least this long may chat. 0 = any follower. | 0–129600 minutes |
| **Slow mode (seconds)** | Each viewer waits this long between messages. | 3–120 seconds |
| **Subscriber-only** | Only subscribers (and mods) may chat. | |
| **Unique chat** | Blocks a message that repeats one just sent (copy-paste spam). | |
| **Shield mode** | Twitch's emergency protection against hate raids, with the settings you made on Twitch. Press **Apply shield mode**. | |

**Clear chat** wipes all messages for everyone (click twice within 5 seconds). The **Announcement** card posts a
highlighted **Message** (up to 500 characters) in the colour you pick, with **Send announcement**.

During a stream the **Chat** page is easier: it has the same tools and more. Its **Mod tools** tab has Shield Mode,
unban requests and blocked terms, its **Held** tab has the messages AutoMod held back, and the **Chatter** tab marks
suspicious chatters. See [Moderating your chat](../chat/moderation.md#twitch-held-messages-shield-mode-and-more).

## Settings

![Connect > Twitch, tab Settings: Permissions (scopes), Polling, Watched channels, Sub counter and Event availability](../../assets/shots/platforms/connect-twitch-settings.png)

| Card | Setting | What it does | Default |
| --- | --- | --- | --- |
| **Polling** | **Viewer count every (seconds, 0 = off)** | How often Cuebot checks how many people watch. Feeds the **Viewer count update** trigger. | 60 |
| **Polling** | **People in chat every (seconds, 0 = off)** | How often Cuebot checks who is in your chat. Feeds the **People in Twitch chat (checked regularly)** trigger. | 300 |
| **Polling** | **Upcoming ad warnings** | Runs the **Upcoming ad (5 to 1 minutes before)** trigger once a minute in the 5 minutes before a planned ad, while live. | on |
| **Watched channels** | channel list | Twitch names, separated by commas. Their going live and offline runs the **Watched channel went live** and **went offline** triggers, for example to tell your chat a friend is live. | empty |
| **Watched channels** | **Also when they change their title or category** | Also runs **Watched channel changed title or category**. | off |
| **Sub counter** | **Count** | The subs counted so far. You can correct it by hand. | 0 |
| **Sub counter** | **Rollover (0 = never)** | At this number the count starts at zero again and **Sub counter rollover** runs, handy for a sub goal. | 0 |
| **Sub counter** | **Rollovers so far** | How often it rolled over. You can correct it. | 0 |
| **Sub counter** | **Count resubs** / **Count gifted subs** | Count those too. | on |
| **Sub counter** | **Reset** | Sets the count and the rollovers back to zero. | |

Polling changes start working the next time Cuebot connects to Twitch. Watched channels: Twitch limits this to
**5 channels, or 3 with title and category changes** (each Twitch connection has a budget of 10 subscriptions,
[Twitch: EventSub WebSockets](https://dev.twitch.tv/docs/eventsub/handling-websocket-events/)). Actions can read and
change the sub counter with **Get sub counter** and **Set sub counter**.

## Twitch in your actions

Twitch gives actions over 140 triggers and over 120 sub-actions. The full lists, with every setting and variable, are
in the [Twitch triggers](../../reference/triggers/twitch.md) and [Twitch sub-actions](../../reference/sub-actions/twitch.md)
reference. Some useful groups:

??? note "Sub-actions (Twitch group)"
    - **Clips**: **Create clip** takes a title and a length of 5 to 60 seconds; 0 uses Twitch's default of 30.
      **Clip a past moment** clips something that already happened, such as "the last two minutes", from the current or
      a past broadcast (Twitch needs **Store past broadcasts** turned on for your channel). **Get clip download URLs**.
    - **Rewards**: all the **Reward: …** steps (create, delete, enable, pause, change title or cost …) and
      **Reward group** steps, which switch every reward of a **Group** together.
    - **Pinned chat messages**: pin, unpin, send and pin, change how long a pin lasts.
    - **Hype train, goals, charity**: **Get hype train status**, **Get creator goals**, **Get charity campaign** and
      its donations.
    - **Bits**: **Get bits leaderboard**, **Get custom power-ups**.
    - **Moderation**: unban requests, **Get ban status**, AutoMod settings and level, **Block user** / **Unblock user**.
    - **Schedule**: read the stream schedule (handy for `!schedule`), add, cancel or remove streams, vacation on or off.
    - **Guest Star**: sessions, slots and invites (Twitch calls it beta).
    - **Your channel**: content classification labels, branded content, **Get / Set sub counter**, **Get follow age**,
      **Get team info**, **Get stream markers**.
    - **Other channels**: **Get videos** (a channel's latest broadcast, handy for shoutouts) and **Search channels**.
    - **Shared chat**: **Get shared chat session**. Messages from a partner's channel show that channel's name and
      picture on the Chat page and in the chat box overlay (turn it off with **Show the source channel in Twitch
      Shared Chat**). In actions, use `%sourceBroadcaster%`, `%sourceBroadcasterProfileUrl%` and `%sourceBadges%`.

??? note "Triggers (Twitch group)"
    - Follows, subs, gift subs, cheers and bits, raids, channel points and Power-ups.
    - Hype train, charity, creator goals, polls and predictions.
    - Shared chat (15 kinds), suspicious users, unban requests, AutoMod (**AutoMod message held** says why: the filter,
      a blocked term, or a link), **AutoMod settings changed**.
    - **Subscription ended**, **Drops gifted to chat**, **Cuebot's message held by AutoMod** and **Cuebot's held
      message reviewed** (when AutoMod holds something your bot sent).
    - **Main account signed in**, **Main account connected to Twitch events**, **Main account lost Twitch events**.
    - **Viewer count update**, **People in Twitch chat (checked regularly)**, and the watched channel triggers.

Chat messages and announcements are limited to 500 characters by Twitch
([Twitch: Send Chat Message](https://dev.twitch.tv/docs/api/reference/chat)); a longer one fails with a clear message
instead of being cut off. Whispers can be longer, but Twitch cuts off everything after 500 characters, without an error,
when the person never whispered you. Twitch also limits how often an account can chat: a bot that is not a moderator or
VIP can send 1 message per second and 20 per 30 seconds; a moderator, VIP or the streamer 100 per 30 seconds
([Twitch: chat limits](https://dev.twitch.tv/docs/chat/)).

## Something wrong?

- **Twitch is red after a restart.** Cuebot retries by itself (see
  [Connecting when Cuebot starts](index.md#connecting-when-cuebot-starts)). If the status asks you to sign in again,
  Twitch stopped accepting the sign-in: click **Sign in with Twitch**.
- **A feature does nothing, and the log says a permission is missing.** Tick it in **Permissions (scopes)** (or click
  **Request everything**) and sign in again.
- **"Created outside Cuebot: read-only".** Twitch only lets the app that made a reward change it. Edit it on Twitch,
  or make a new one in Cuebot.
- **Can't add a watched channel.** Twitch's limit is 5 channels (3 with title and category changes).
- **An event stopped arriving.** Open **Event availability** on the **Settings** tab: it lists the event and the log
  says why.

What **Connect**, **Connect automatically on startup** and **Sign out** do is the same on every platform: see
[Your platforms](index.md).
