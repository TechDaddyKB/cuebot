# Your platforms

Cuebot needs to be signed in to the places you stream, so it can read chat, see follows and post messages. For example:
sign in to Twitch once, and every new follower can get a thank-you in chat.

!!! tip "Where to find it"
    **Connect** (left rail) › **Twitch**, **YouTube**, **Kick** or **Rumble**. Or press ++ctrl+k++ and type the
    platform's name.

![Connect > Twitch > Accounts with Sign in, Broadcaster account, Bot account and Send a test message open](../../assets/shots/platforms/connect-twitch-accounts.png)

- [Twitch](twitch.md): sign in, then run your channel, rewards, polls and moderation from Cuebot.
- [YouTube](youtube.md): sign in with Google, and keep an eye on YouTube's daily limit.
- [Kick](kick.md): sign in, set your title and category, and manage rewards.
- [Rumble](rumble.md): connect with a key link from Rumble, and optionally sign in to write in chat.
- [Game categories](game-categories.md): switch your stream category to the Steam game you start.
- [More than one persona (profiles)](profiles.md): give each persona its own accounts, mods, actions and overlays,
  and switch between them in two clicks.

## How each platform signs in

| Platform | How you sign in |
| --- | --- |
| **Twitch** | Cuebot shows a code; you confirm it on twitch.tv in your browser. |
| **YouTube** | Google opens in your browser, or you type a code on google.com/device (handy on another device). |
| **Kick** | Kick opens in your browser; you approve Cuebot and Kick sends you back. |
| **Rumble** | You paste a key link from rumble.com. Writing in chat also needs your Rumble username and password. |

## Connecting when Cuebot starts

Every platform page has **Connect** and **Disconnect** buttons at the top right. **Connect automatically on startup**
(on Rumble: **Connect automatically**) is ticked at first, so Cuebot reconnects each time it starts. Untick it if you
only want to connect by hand. Where the box is:

| Platform | Where |
| --- | --- |
| Twitch | tab **Accounts** › card **Broadcaster account** |
| YouTube | card **Connection** |
| Kick | card **Connection** |
| Rumble | card **Connection** (labelled **Connect automatically**) |

If the platform can't be reached at startup (your internet isn't up yet, or the platform has a short outage), Cuebot
keeps trying in the background: after 5, 10, 20 and 40 seconds, then once a minute, until it connects. This works the
same on all four platforms. Clicking **Connect** or **Disconnect** yourself stops the retries. A sign-in or key the
platform rejects is not retried: sign in again or fix the key.

!!! note "Your sign-ins stay on your computer"
    Cuebot stores sign-ins in a locked (encrypted) form on your computer. They are never put in backups and never
    leave your computer, except to talk to the platform itself. See [Your data and privacy](../help/your-data.md).

## Broadcaster account and bot account

- Your **broadcaster account** is the channel you stream on. Cuebot gets every event (follows, subs, raids) through
  it. You always need this one.
- A **bot account** is optional. It is a second account, for example "CozyCassBot", that writes Cuebot's chat
  messages. Viewers then see the bot talking, not you.

!!! tip "Signing in the bot"
    Your browser is probably logged in as you. Before you sign in the bot, log in as the bot in your browser, or open
    the sign-in link in a private window. Otherwise the platform signs in the wrong account.

## Using your own app (advanced)

Cuebot signs in with its own app on Twitch, YouTube and Kick, so most people do nothing here. You only need your own
developer app in two cases:

- your copy of Cuebot was built without a built-in app (the page then says so), or
- on YouTube, you want your own daily allowance (quota) instead of sharing Cuebot's.

Where to set it:

| Platform | Where |
| --- | --- |
| Twitch | tab **Accounts** › card **Sign in** › **Advanced: use my own Twitch application**. See [Twitch](twitch.md#signing-in). |
| YouTube | card **Your own Google Cloud project**. See [YouTube](youtube.md#your-own-google-cloud-project). |
| Kick | card **Kick app and sign-in** › **Advanced: use my own Kick app**. See [Kick](kick.md#signing-in). |
| Rumble | Rumble has no developer apps; the key link is all there is. |

Leave the boxes empty to use Cuebot's own app.

## Signing out

Click **Sign out** on the platform page (**Sign out bot** for the bot account). On Twitch and Kick, Cuebot
also asks the platform to cancel its access. On YouTube it does so only for your last Google sign-in, because Google would
end the others too (see [YouTube](youtube.md#signing-in)). Rumble has no way to do that: Cuebot forgets the sign-in on your computer.
To cut off reading too, delete the key on [rumble.com/account/livestream-api](https://rumble.com/account/livestream-api).

## Something wrong?

- **A platform stays red after the computer started.** Wait a minute: Cuebot keeps trying. If it is still red, open
  its page and read the status line; a refused sign-in needs **Sign in** again.
- **The bot signed in as you.** Sign out the bot, log in to the platform as the bot in your browser (or use a private
  window), then sign in the bot again.

Next: [How actions work](../actions/how-actions-work.md).
