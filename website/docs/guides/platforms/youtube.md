# YouTube

This page shows how to sign Cuebot in to YouTube, so it can read your live chat and see your viewers and subscribers.
It also explains YouTube's daily limit, the quota.

## Signing in

![Platforms > YouTube](../../assets/screens/page-youtube.png)

1. Go to **Platforms > YouTube**, open the **Accounts** card and click **Sign in with the browser**. (No browser on this
   computer? Use **Sign in with a code**.)
2. Google asks which account to use. Pick the channel you stream on.
3. Allow Cuebot to manage your YouTube account.

![The Accounts card with the browser and code sign-in buttons for broadcaster and bot](../../assets/screens/card-accounts.png)

!!! note "\"Google hasn't verified this app\""
    While Google is still checking Cuebot, you may see this warning. Click **Advanced**, then **Go to Cuebot**.

Cuebot finds your live stream by itself and reads its chat once you go live. When Cuebot is connected to OBS, it
looks for the stream as soon as OBS starts streaming, and chat sent since the stream started still runs your commands
and alerts. If YouTube briefly stops the chat during a stream, Cuebot starts reading it again by itself. A bot account is optional, with **Sign
in bot with the browser** (or **Sign in bot with a code**). See
[Broadcaster account and bot account](index.md#broadcaster-account-and-bot-account).

Tick **Connect automatically on startup** so Cuebot connects every time it starts.

## Member emotes

YouTube's API sends member emotes as text, like `:_tamaDent:`, and gives apps no picture for them. To show them, tell
Cuebot which picture goes with each code:

1. On the **Chat** page, open the options and find **YouTube member emotes**.
2. Click **Import images** and pick your emote files. Each becomes an emote named after its file, so `tamaDent.png`
   becomes `:_tamaDent:`. Or click **+ Emote** and type a code and a picture's web address.
3. Check that each code matches chat exactly, because capital letters matter.

The emotes then show on the Chat page and in the chat box overlay. Images can be PNG, JPEG, GIF or WebP, up to 2 MB each.
7TV emotes already work on YouTube without this list.

## Quota: YouTube's daily limit

YouTube gives every app a daily allowance of "units", and every request Cuebot makes uses some. The **Polling and
quota** part of the page shows how much Cuebot expects to use and how much it used today. Checking less often makes the allowance last longer, but events arrive later. A few boxes there change how
much Cuebot uses:

![The Polling and quota card with the quota settings and the units used today](../../assets/screens/card-polling-and-quota.png)

- **Stream live chat** gets chat messages as they are posted, for a small part of the quota.
- **Check for new subscribers** looks for new subscribers. YouTube only shows public subscriptions.
- **Watch scheduled broadcasts** runs the **Broadcast added / removed** triggers, but doubles the cost of checking for
  broadcasts.

If you stream a lot and run out, open the **Your own Google Cloud project** card and follow the steps there. That
gives you your own allowance.

!!! note "Your own Google Cloud project"
    While its consent screen is set to "Testing", Google signs you out after 7 days. Set it to "In production" (no
    review is needed for your own use) to stay signed in.

What the **Connect** button, **Connect automatically on startup** and **Sign out** do is the same on every
platform: see [Your platforms](index.md).
