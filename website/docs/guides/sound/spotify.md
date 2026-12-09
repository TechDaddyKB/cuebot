# Spotify

Sign Cuebot in to your Spotify account and it can show the song you play on any device, and add, skip and pause songs
for you. You need this for [song requests](song-requests.md). Spotify asks every streamer to make their own small
"app" on Spotify's developer site first. It is free, it is only for you, and you do it once (about two minutes).

!!! tip "Where to find it"
    **Audio** (left rail) › **Music** › card **Spotify song requests**. Or press ++ctrl+k++ and type "spotify".

![The Spotify song requests card: the three steps, Open Spotify for Developers, Copy redirect address, Redirect address, Port, Client ID and Sign in](../../assets/shots/sound/card-music-spotify-song-requests.png)

!!! warning "You need Spotify Premium"
    Your Spotify app only works if **your own account has Premium**, even just to show the song. That is Spotify's
    rule for apps "in development mode", which is what every streamer's own app is
    ([Spotify: access tiers](https://developer.spotify.com/documentation/web-api/concepts/access-tiers)). Adding songs,
    skipping and pausing also need Spotify open on a device. Without Premium, set **Show songs from** to **Automatic
    (whatever plays)** on the [Now playing](now-playing.md) card: it shows the song from the Spotify app on your
    computer (Windows and Linux).

!!! info "Why your own app?"
    Since February 2026 a Spotify app in development mode may only be used by the person who made it plus 5 other
    people, the person who made it needs Spotify Premium, and each Spotify developer can make only one such app
    ([Spotify's announcement](https://developer.spotify.com/blog/2026-02-06-update-on-developer-access-and-platform-security)).
    One shared Cuebot app would stop working after a few streamers, so each streamer makes their own. You do not need
    to send it to Spotify for review.

!!! warning "Experimental"
    **Spotify** (showing the song and song requests) is built and tested by Cuebot's own tests, but not yet with a real
    Spotify account. See [What's experimental](../help/experimental.md).

## 1. Make the Spotify app

1. In Cuebot, open **Audio > Music**, open the **Spotify song requests** card and click **Open Spotify for
   Developers** (or go to [developer.spotify.com/dashboard](https://developer.spotify.com/dashboard)).
2. Log in with the Spotify account you stream with (the one with Premium). The first time, Spotify asks you to accept
   the developer terms: tick the box and click **Accept the terms**. (If Spotify asks you to verify your email address,
   do that first.)
3. Click **Create app**.
4. Fill in the form:
    - **App name**: anything, like `Cuebot for Kitsune`.
    - **App description**: anything, like `Song requests for my stream`.
    - **Website**: leave it empty.
    - **Redirect URIs**: in Cuebot click **Copy redirect address**, paste it here and click **Add**. It looks like
      `http://127.0.0.1:43117/callback`.
    - **Which API/SDKs are you planning to use?**: tick **Web API**.
5. Tick that you agree with the terms and click **Save**.

!!! warning "127.0.0.1, not localhost"
    Spotify only accepts the address with `127.0.0.1`
    ([Spotify: redirect URIs](https://developer.spotify.com/documentation/web-api/concepts/redirect_uri)). If you type
    `localhost` yourself, sign-in fails with "INVALID_CLIENT: Invalid redirect URI". Copy the address from Cuebot and
    it is right.

## 2. Copy the Client ID into Cuebot

1. Your new app opens on Spotify's site. Click **Settings**.
2. Under **Basic Information** you see **Client ID**: 32 letters and numbers. Copy it.
3. In Cuebot, paste it into **Client ID**.

You do **not** need the **Client secret**. Leave it alone and never paste it anywhere.

## 3. Sign in

1. In Cuebot, on the **Spotify song requests** card, click **Sign in**. Your browser opens Spotify. (Changed your mind?
   Click **Cancel**.)
2. Spotify shows what Cuebot may do (see what you play, control your player). Click **Agree**.
3. The browser says "Cuebot is signed in to Spotify. You can close this tab." Close it.

The card now says **Signed in to Spotify.** To test: open Spotify, start any song, type a song name into **Try it** and
click **Add a song**. It should show up in Spotify's queue.

Showing the song you play works like on the [Now playing](now-playing.md) page. To let viewers add songs, see
[Song requests](song-requests.md).

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Open Spotify for Developers** | Opens Spotify's developer dashboard in your browser. | |
| **Copy redirect address** | Copies the **Redirect address** to paste into your Spotify app. | |
| **Redirect address** | The address Spotify sends you back to after sign-in. It changes with the port. | `http://127.0.0.1:43117/callback` |
| **Port** | The port in that address. Change it only if another program uses it, then copy the address into your Spotify app again. | 43117 |
| **Client ID** | Your Spotify app's Client ID. | empty |
| **Sign in** / **Cancel** / **Sign out** | Signs in (you have 5 minutes in the browser), stops a sign-in, or forgets your sign-in. | |
| **Try it** + **Add a song** | Adds a song (a name or a Spotify song link) to your queue, to test. | |

## Something wrong?

| What you see | What to do |
| --- | --- |
| "Your Spotify app only works if your own account has Premium. …" | Spotify needs Premium on the account that made the app. Without Premium, set **Show songs from** to **Automatic** on the Music page. |
| "Your Spotify account is not allowed in your Spotify app yet." | Sign in with the same Spotify account that made the app. To use another account, open your app on developer.spotify.com, go to **User Management** and add that account's name and email. |
| "INVALID_CLIENT: Invalid redirect URI" in the browser, or "The redirect address does not match your Spotify app." | In Cuebot click **Copy redirect address**, then on developer.spotify.com open your app, **Settings > Edit**, remove the old address, paste the new one, click **Add** and **Save**. |
| "Spotify does not know this Client ID." | Copy the Client ID again from your app's **Settings** on developer.spotify.com. |
| "That does not look like a Client ID." | The Client ID is 32 letters and numbers. You may have copied the Client secret or a space. |
| "Another program already uses port …" | Pick another **Port** (any number from 1024 to 65535), click **Copy redirect address** and change it in your Spotify app too. |
| "Sign-in took too long." | You have 5 minutes to click **Agree** in the browser. Click **Sign in** again. |
| "Sign-in was cancelled in the browser." | You clicked **Cancel** on Spotify's page. Click **Sign in** again and click **Agree**. |
| "Your Spotify sign-in ran out" / **Needs attention** | Spotify ends sign-ins after a while (about six months), or you removed Cuebot under Manage apps. Click **Sign in** again. |

To disconnect Spotify completely, click **Sign out** in Cuebot, then on [spotify.com](https://www.spotify.com/account/)
open **Account > Manage apps** and remove your app.
