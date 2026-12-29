# YouTube

Sign Cuebot in to YouTube, and it reads your live chat, sees Super Chats, members and new subscribers, and can change
your stream's title. For example: thank every new member in chat, or set the title from a deck button.

!!! tip "Where to find it"
    **Connect** (left rail) › **YouTube**. The page has the cards **Connection**, **Accounts**, **Your own Google
    Cloud project**, **Polling and quota** and **Send a test message**. Or press ++ctrl+k++ and type "youtube".

![Connect > YouTube with the account and connection settings open before sign-in](../../assets/shots/platforms/connect-youtube.png)

## Signing in

1. Go to **Connect › YouTube** and open the **Accounts** card.
2. Click **Sign in with the browser**. (No browser on this computer? Click **Sign in with a code**: Cuebot shows a
   short code and an address; type the code there, on any device, like your phone.)
3. Google asks which account to use. Pick the channel you stream on (a brand account if you have one).
4. Allow Cuebot to **Manage your YouTube account**. Cuebot needs this one permission for chat, moderation and titles.
5. Leave **Connect automatically on startup** ticked (card **Connection**), so Cuebot connects every time it starts.

While waiting, **Open page again** opens the Google page once more, and **Cancel** stops signing in.

!!! note "\"Google hasn't verified this app\""
    You may see this warning. Click **Advanced**, then **Go to Cuebot** (with your own Google project, it shows your
    project's name instead).

Cuebot finds your live stream by itself and reads its chat once you go live. When Cuebot is connected to OBS, it
looks for the stream as soon as OBS starts streaming, and chat sent since the stream started still runs your commands
and alerts. If YouTube briefly stops the chat during a stream, Cuebot starts reading it again by itself.
**Open broadcast on YouTube** (card **Connection**) opens your current stream in the browser.

**Bot account (optional):** **Sign in bot with the browser** or **Sign in bot with a code**, logged in as the bot (see
[Broadcaster account and bot account](index.md#broadcaster-account-and-bot-account)). The bot can only write in chat:
moderation and title changes always use your own (broadcaster) account. **Sign out bot** removes it.

**Signing out:** Google can only end all of Cuebot's sign-ins of one Google account together. So while Cuebot has another
Google sign-in (YouTube, the bot, [Google Drive](../help/google-drive-backups.md) or another
[profile](profiles.md)), **Sign out** only forgets this one on your computer. Cuebot then stays listed in your Google
account; the page tells you, and **Open my Google connections** opens the
[Google page](https://myaccount.google.com/connections) where you can remove it. Removing it there can also sign out the
others. When you sign out the last one, Cuebot ends its access at Google too, also for Cuebot on your other computers.

Cuebot uses YouTube's own service for apps, so the
[YouTube Terms of Service](https://www.youtube.com/t/terms) and the
[Google Privacy Policy](https://policies.google.com/privacy) apply. Both links are also on the **Accounts** card.

**Check it:** open **Send a test message**, type a **Message to the live chat** and click **Send**. It needs a live
stream, and real viewers see it.

## Quota: YouTube's daily limit

YouTube gives every app a daily allowance of "units", and every request Cuebot makes uses some. The allowance starts
again at **midnight Pacific time**. When it runs out, YouTube stops answering until then.

The **Polling and quota** card shows how many units Cuebot used today and estimates how much it needs per hour, while
live and while waiting. Checking less often makes the allowance last longer, but events arrive later.

| Setting | What it does | Default |
| --- | --- | --- |
| **Stream live chat (about half the quota of asking again and again)** | Lets YouTube send new messages to Cuebot. YouTube closes the connection every few seconds, so a message can take about 8 seconds. It uses about half the units of asking again and again. Leave it ticked unless chat stops working. | on |
| **Minimum seconds between chat polls** | The shortest wait before asking for new chat again (also the wait between two chat streams). | 8 (2–120) |
| **Seconds between checks for a live broadcast** | How often Cuebot looks to see if you are live. | 120 (30–3600) |
| **Seconds between viewer statistics updates** | How often viewer numbers update while live. | 60 (15–3600) |
| **Seconds between new subscriber checks** | How often Cuebot looks for new subscribers. | 300 (60–3600) |
| **Daily quota of your project (units)** | Your daily allowance, used for the estimate. | 10,000 |
| **Units moderation must leave for reading chat** | Bans, timeouts and deletions (from the Chat page and the mod portal) stop when less than this is left, so chat keeps arriving until midnight Pacific. | 2,000 |
| **Check for new subscribers (only public subscriptions are visible)** | Lets the **New subscriber** trigger run. YouTube only shows public subscriptions. | on |
| **Watch scheduled broadcasts** | Runs the **Broadcast added (scheduled)** and **Broadcast removed** triggers, but doubles the cost of checking for broadcasts. | off |

With the defaults and streamed chat, a live hour costs about 1,100 units, so 10,000 units last about 9 hours of
streaming. Google's own numbers are in [YouTube: quota costs](https://developers.google.com/youtube/v3/determine_quota_cost):
for example, sending or deleting a chat message costs 20 units, a ban or timeout 200, and changing the title or
category 50.

Cuebot also checks once a month whether [YouTube viewers who stay away](../chat/users-and-groups.md#youtube-viewers-who-stay-away)
still exist: about 24 units a month for 1,000 viewers and 240 for 10,000. It normally uses at most 100 units a day for this,
and up to 700 when viewers are late because Cuebot was closed. It never touches the units kept for reading chat.

If you stream a lot and run out, make your own Google Cloud project (below). That gives you your own allowance.

## Your own Google Cloud project

Most people skip this. You only need it if your copy of Cuebot comes without a Google app of its own, or you want your
own daily allowance instead of sharing Cuebot's.

**On the Google side** (in the [Google Cloud console](https://console.cloud.google.com/)):

1. Create a project.
2. Switch on the **YouTube Data API v3** for it.
3. Set up the OAuth consent screen: user type **External**; add yourself as a test user, or publish it.
4. Create an OAuth client ID of type **Desktop app** (to sign in through the browser) or **TVs and Limited Input
   devices** (to sign in with a code). Google's guide: [Using OAuth 2.0 for TV and limited-input apps](https://developers.google.com/identity/protocols/oauth2/limited-input-device).

**In Cuebot:**

1. Open the **Your own Google Cloud project** card.
2. Paste the **Client ID** (it ends in `apps.googleusercontent.com`) and the **Client secret**.
3. Pick the client's type in the list: **Desktop app (sign in through the browser)**, **TVs and Limited Input devices
   (sign in with a code)**, or **Not sure (show both ways to sign in)**. Cuebot then shows only the sign-in button
   that works with that type.
4. Sign in again on the **Accounts** card.

Leave the boxes empty to use Cuebot's app.

!!! note "Stay signed in"
    While the consent screen is in "Testing", Google signs you out after 7 days
    ([Google: refresh token expiration](https://developers.google.com/identity/protocols/oauth2#expiration)). Set it to
    "In production" to stay signed in. For your own use you can skip Google's review; you will then see the
    "not verified" screen when you sign in.

## Member emotes

YouTube's API sends member emotes as text, like `:_tamaDent:`, and gives apps no picture for them. Tell Cuebot which
picture goes with each code:

1. Go to **Chat** (left rail) › **Chat** and click **Options** (top right of the chat).
2. In **Chat options**, find **YouTube member emotes**.
3. Click **Import images** and pick your emote files. Each becomes an emote named after its file, so `tamaDent.png`
   becomes `:_tamaDent:`. Or click **+ Emote** and type a code and a picture's web address.
4. Check that each code matches chat exactly, because capital letters matter.

The emotes then show on the Chat page and in the chat box overlay. Images can be PNG, JPEG, GIF or WebP, up to 2 MB each.
7TV emotes already work on YouTube without this list.

## YouTube in your actions

YouTube gives actions 26 triggers and 18 sub-actions; see the [YouTube triggers](../../reference/triggers/youtube.md)
and [YouTube sub-actions](../../reference/sub-actions/youtube.md) reference.

- **Triggers**, for example: **Chat message**, **Super Chat**, **Super Sticker**, **Jewels gifted**, **New channel
  member**, **Member milestone**, **Membership gift**, **New subscriber**, **Members-only mode started** / **ended**,
  **Poll started** / **updated** / **closed**, **Broadcast started** / **ended**, **Broadcast added (scheduled)**,
  **API quota exhausted**, **Started watching a stream's chat** / **Stopped watching a stream's chat**.
- **Sub-actions**, for example: **Set title**, **Set description**, **Set privacy**, **Set category**, **Create poll**,
  **End poll**, **Add moderator**, **Remove moderator**, **Get latest monitored broadcast**, and the chat moderation
  steps.

Want Cuebot to set "Gaming" when you start a game? See [Game categories](game-categories.md).

## Something wrong?

- **"Access blocked" or an error from Google with your own project.** The client type doesn't match the button. Pick
  the right type in **Your own Google Cloud project**: **Desktop app** works only with **Sign in with the browser**,
  **TVs and Limited Input devices** only with **Sign in with a code**.
- **Signed out after a week.** Your own project's consent screen is still in "Testing". Set it to "In production".
- **Chat, alerts and moderation stopped in the middle of a stream.** The quota ran out (the **API quota exhausted**
  trigger runs). It comes back at midnight Pacific time. Check less often, or use your own project.
- **Moderation buttons stopped, but chat still works.** Less than **Units moderation must leave for reading chat**
  is left today.
- **No chat.** Cuebot only reads chat while a broadcast is live. Check **Polling and quota** and the connection status.

What **Connect**, **Connect automatically on startup** and **Sign out** do is the same on every platform: see
[Your platforms](index.md).
