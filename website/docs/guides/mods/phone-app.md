# The phone app (Cuebot Companion)

**Cuebot Companion** puts your Cuebot on your phone or tablet. Use it as a button board next to your keyboard,
to keep an eye on your stream from the couch, or to approve your mods' changes. Mods can use it to help with
someone else's stream. It is free, for Android, iPhone and iPad.

!!! tip "Where to find it"
    Get the app first: see [Get the app](#get-the-app). In the app, the menu button (☰, top left) opens the menu
    with **Deck**, **Dashboard**, **Chat**, **Mods** and **Settings**. To pair it, in Cuebot on your computer:
    **Buttons** (left rail) › **Pair the Cuebot phone app**.

<div class="grid" markdown>

![The Deck on a phone: a deck's buttons, and the page bar at the bottom](../../assets/shots/mobile/phone/deck-stream-deck-page1.png){ width="320" }

![The Dashboard on a phone: profile, connections, quick actions, the subathon timer and a goal](../../assets/shots/mobile/phone/dashboard-top.png){ width="320" }

![The Chat on a phone: the Events card opened above chat from every platform](../../assets/shots/mobile/phone/chat-events-card-expanded.png){ width="320" }

</div>

This page covers getting the app, pairing it, the side menu, approving, modding for someone else and what to do when
it doesn't connect. Two more pages go into detail:

- [Every screen of the phone app](phone-app-screens.md): Deck, Dashboard, Chat, Mods and Settings, on a phone and on a
  tablet.
- [The app on iPhone and iPad](phone-app-iphone.md): what is different from Android.

| Section | What it is for |
| --- | --- |
| **Deck** | The buttons of your [decks](../apps/decks.md). Tap one and Cuebot runs it, just like a Stream Deck. See [Deck](phone-app-screens.md#deck). |
| **Dashboard** | What is connected (and what is not working), your **Quick actions**, your [subathon timers](../services/subathon-timers.md) and [goals](../services/goals.md) with their buttons, **Top spenders**, the **This stream** totals and the **Activity** list. See [Dashboard](phone-app-screens.md#dashboard). |
| **Chat** | Chat from every connected platform in one list, with the latest stream events next to it. Write as yourself or as your bot, and moderate. See [Chat on your phone](#chat-on-your-phone). |
| **Mods** | Your mods' changes that wait for your OK, and, if you are a mod for someone, their [mod portal](mod-portal.md). See [Approving from your phone](#approving-from-your-phone) and [For mods](#for-mods). |
| **Settings** | The Cuebots you paired, the look (System, Dark or Light), the events card on the Chat page, the menu, and About. See [Settings](phone-app-screens.md#settings). |

Everything stays up to date by itself while the app is open: a deck, an action, a profile or a waiting change you add
or rename in Cuebot shows up straight away.

## Get the app

| Phone | How to get it |
| --- | --- |
| **iPhone and iPad**, iOS or iPadOS 18 or newer | Get [Cuebot Companion on the App Store](https://apps.apple.com/us/app/cuebot-companion/id6835937932). |
| **Android** 10 or newer | Get [Cuebot Companion on Google Play](https://play.google.com/store/apps/details?id=digital.techdaddy.cuebot.companion). |
| **Android**, without Google Play | Download `Cuebot-Companion-<version>.apk` from the [releases page](https://github.com/TechDaddyKB/cuebot/releases/latest), next to the computer downloads. |

[Where to get Cuebot](../start/get-cuebot.md) has the full list, with the computer downloads.

**Installing the APK on Android:**

1. Open the downloaded file on your phone.
2. Android asks if your browser (or file app) may install apps: tap **Settings**.
3. Switch on **Allow from this source** (some phone makers word it a little differently).
4. Go back and tap **Install**.

You only do this once. The app is signed by Cuebot, so later versions install over it and keep your settings. See
Google's help on [installing apps from other sources](https://support.google.com/android/answer/17588095) if your
phone asks about a "verified developer" or offers **Install anyway**.

## Pair it with your Cuebot

Pairing lets the app control **your own** Cuebot. The phone and the computer must be on the **same network**: the
same Wi-Fi at home, for example.

!!! warning "Pair only your own phone or tablet"
    A paired phone has full control of your Cuebot, more than any mod role. Never pair a mod's phone. Send them an
    [invite](#for-mods) instead: they get the same app, with only what their role allows.

**On the computer:**

1. Click **Buttons** in the left rail, then **Pair the Cuebot phone app**. It opens **Connect › Servers** on the card
   **Phone app and REST API**. (Going there yourself? In the simple view, click **Show 1 more** under **Connect** to see
   **Servers**.)
2. Switch **Phone app and REST API** on. Open the **HTTP server** card and switch it on too. (Can't see that card? Click
   **Show … more settings**.)
3. In both cards, set **Address** to `0.0.0.0`. That means "let other devices on my network in"; `127.0.0.1` only lets
   in this computer.
4. Open the **Network and security** card and tick **Allow LAN connections**.
5. Click **Apply and restart servers** at the top of the page.
6. In the **Phone app and REST API** card, find **Pair a phone** and tick **Show pairing code**.
7. Pick your home network under **Address** (it usually starts with `192.168`; **Refresh** looks again). A QR code
   appears.

If something still stops the phone from connecting, the card lists it in orange above the code, for example "Turn on
the HTTP server…" or "Set the … address to 0.0.0.0…".

![Pair a phone on Connect > Servers: the code, and in orange what to change before the phone can connect](../../assets/screens/servers-pairing.png)

**On the phone:**

1. Open Cuebot Companion and tap **Pair a Cuebot**. (Paired before? Open **Settings** from the menu and tap
   **Pair a Cuebot** there.)
2. Allow the camera when the phone asks.
3. Point the camera at the QR code. It connects straight away.

![The Pair a Cuebot screen: the camera, Enter the details instead, Choose an image of the code and Paste a pairing link](../../assets/shots/mobile/phone/pairing-scan-camera.png){ width="320" }

No camera, or the camera is not allowed? Under the camera there are other ways:

- **Choose an image of the code** (iPhone and iPad: **Choose a picture**): a screenshot or photo of the QR code,
  for example one you sent yourself from the computer.
- **Paste a pairing link**: copy the link from Cuebot, then tap this.
- **Enter the details instead**: type the **Computer address** (e.g. 192.168.1.20), **API port** (7475),
  **Deck port** (7474), **API token**, **Deck token (if Cuebot shows one)** and a **Name (optional)**, then tap
  **Pair** at the top. Cuebot shows all of these in the **Phone app and REST API** card under **Pair a phone**.

You can also scan the code with the phone's own **Camera** app. It opens Cuebot Companion, which asks
**Pair with …?** and shows the computer's address. Tap **Pair** only if it is your own Cuebot.

Can't find the code on your computer? **Can't find the code?** in the app tells you where it is.

![Pairing from a link: Pair with Demo Cuebot? Pair only with your own Cuebot. A paired device has full control.](../../assets/shots/mobile/phone/pairing-link-confirm-dialog.png){ width="320" }

!!! warning "The code is a key"
    The pairing code holds the password (token) to your Cuebot. Untick **Show pairing code** when you're done, and
    never show it on stream. If someone saw it anyway, click **Regenerate** next to the REST API token and
    **New deck token** under **Pair a phone**, then pair your phone again.

You can pair more than one Cuebot, like a gaming PC and a streaming PC. Tap one in **Settings** to use it.

**Helping a streamer?** You don't pair. Tap **Join with an invite** on the first screen and use the invite they sent
you. See [For mods](#for-mods).

**Just looking?** The first screen also has **Try a demo Cuebot** (opens a demo in the browser) and **Get Cuebot**.

![The first screen: Use your phone as a remote, with Pair a Cuebot, Join with an invite, Try a demo Cuebot and Get Cuebot](../../assets/shots/mobile/phone/onboarding-unpaired.png){ width="320" }

## Finding your way around

### The menu

The menu button (☰, on a tablet with the word **Menu**) sits at the top left of every section. Tap it, and the menu slides in from the left. Tap a
section, and the menu closes again. To close it without choosing, tap beside it (Android: also Back, or swipe it to the
left).

When changes from your mods are waiting, a number shows next to **Mods** in the menu, and a dot sits on the menu button.

![The side menu on a phone: Deck, Dashboard, Chat, Mods (2 waiting) and Settings](../../assets/shots/mobile/phone/menu-drawer-paired-badge.png){ width="320" }

**Keep the menu open.** On a tablet you set up for the first time, the menu stays beside the page. You can change that,
and do the same on another wide screen: go to **Settings** and switch **Keep menu open** on or off under **Menu**. On: the menu
stays beside the page and the menu button goes away. Wide means a tablet, an iPad when the app has the whole
screen or most of it, or a phone turned sideways (on iPhone: the big Plus and Pro Max models). On a narrow screen you
still use the menu button, even with this switched on. **Stream mode** on the Deck hides the menu too.

![A tablet held sideways with Keep menu open: the menu stays on the left, next to the Chat page and its Events card](../../assets/shots/mobile/tablet/landscape-chat-menu-pinned.png){ width="560" }

More pictures of each section on a phone and on a tablet: [Every screen of the phone app](phone-app-screens.md).

## Chat on your phone

**In short:** read your chat from every platform, write in it, and moderate it, from your phone or tablet.

- Each line starts with the platform: **TW** for Twitch, **YO** for YouTube, **KI** for Kick, **RU** for Rumble.
- Write as **Broadcaster** (you) or **Bot** (your bot account), to **All platforms** or one.
- Tap a message for the moderation tools: **Delete message**, **Timeout 1 min** to **Timeout 7 days**, **Ban**,
  **Unban** and **Warn**. Everything you do here is done as you, the streamer, and goes in Cuebot's mod log.

All the details, with pictures: [Chat](phone-app-screens.md#chat).

!!! note "Mods use the mod portal"
    The Chat section is for your own paired phone. Your mods moderate from the [mod portal](mod-portal.md) (in the
    browser, or in this app under **Mods**), with only what their role allows.

### Events next to chat

The **Events** card on the Chat page shows the latest stream events from every platform, newest first: follows, subs
and memberships, bits, Kicks, Super Chats, rants, tips and raids. When the screen is wide enough for both (most
tablets turned sideways, some big phones turned sideways), the card sits **beside** chat. Otherwise it is a strip
**above** chat: tap it to open the list, and tap it again to close it.

Choose which events it shows in **Settings**, under **Chat events**. See [Chat](phone-app-screens.md#chat) and
[Settings](phone-app-screens.md#settings).

## Approving from your phone

Your mods can change things through the [mod portal](mod-portal.md). If their changes need your OK (see
[Approving and undoing changes](mod-portal.md#approving-and-undoing-changes)), you can answer from the phone:

![The Mods section: changes waiting for your OK, with Approve and Reject, and Join with an invite](../../assets/shots/mobile/phone/mods-approvals-waiting.png){ width="320" }

1. Open **Mods** from the menu. The number next to **Mods** in the menu shows how many changes are waiting.
2. Under **Waiting for your OK**, each change says what the mod wants to change, who asked and when.
3. Tap **Approve** to make a change live, or **Reject** to drop it.

If you changed the same thing yourself since the mod asked, the app says so: tap **Approve anyway** to use the mod's
version. A change nobody answers expires after 7 days. **Nothing waiting** means you are done. If the list can't be
read, the app says why: for example **Mod portal isn't set up.**

Cuebot's own questions show up in the same list: for example *Switch the stream category to Helldivers 2?* when you
start a game (see [Game categories](../platforms/game-categories.md)). **Approve** does it, **Reject** leaves
everything as it is.

**Notifications.** Something new waiting for a yes also shows as a notification, so you see it while the Deck fills
the screen. Tapping it opens **Mods**.

- **Android 13 and newer** asks once whether the app may show notifications. Said no? Turn them on in Android's
  **Settings › Apps › Cuebot Companion › Notifications** (the channel is called **Requests and approvals**).
- **iPhone and iPad** ask the first time there is something to show. Said no? Turn them on in the iPhone's
  **Settings › Notifications › Cuebot Companion**.
- The app only checks while it is open (or was just put aside); it doesn't run in the background. Each request is
  announced once, also after the app restarts.

![An Android notification: A mod's change is waiting for you](../../assets/shots/mobile/phone/notification-approval-heads-up.png){ width="320" }

## For mods

A streamer can make you a mod in their Cuebot with an invite (a link or a QR code). Everything the
[mod portal](mod-portal.md) has is in the app, too: it shows the streamer's own portal pages, with only what your role
allows. It works from anywhere, not only on the streamer's network.

**Streamer:** on the **Mod portal** page, open **Invite a mod**, choose the role and click **Make invite link**.
Cuebot shows the link and a QR code, with a **Get the Companion app** button that opens [Get the app](#get-the-app).
Send the link privately, or let your mod scan the code. See [Invites](mod-portal.md#invites).

**Mod**, in the app:

1. Open **Mods** and tap **Join with an invite**.
2. Scan the invite's QR code, tap **Choose a picture of the QR code** (iPhone: **Choose a picture**), or copy the link and tap
   **Paste the invite link** (iPhone: **Paste**). An invite works once, for one account.
3. Tap **Sign in with** Google, Twitch or Discord. The sign-in opens in your browser (iPhone: in a sheet) and comes
   back to the app when it is done. Your account is only used to recognise you.
4. The streamer's mod portal opens, with the same pages as in a browser.

![Join with an invite: the camera, Paste the invite link and Choose a picture of the QR code](../../assets/shots/mobile/phone/mods-join-invite-dialog.png){ width="320" }

An invite link opened outside the app (from a message or the phone's camera) opens the portal in the browser, not in
the app. To use the app, paste the link under **Join with an invite**.

The app remembers each streamer you mod for, under **Streamers you mod for**: tap one in **Mods** to open their portal
again without signing in.

- **Rename** gives it the streamer's name, and **Forget on this phone** removes it. On Android, use ⋮ on the row. On
  iPhone and iPad, swipe the row or press and hold it.
- **Sign out on this phone** removes you from this phone: in the portal, under ⋮ on Android, or the **More** button
  at the top right on iPhone and iPad.

You don't need to pair the app with a Cuebot of your own for this; the portal goes through the streamer's Cuebot over
the internet, encrypted end to end.

If the connection drops (switching between Wi-Fi and mobile data, the phone waking up), the portal stays on screen
with **Reconnecting to the streamer's Cuebot…** at the top and picks up where you were by itself. Only if the
streamer's Cuebot can't be reached for about a minute does the app give up and say why, with **Try again**.

While the portal is open, the app also tells you with a notification when Cuebot asks for a yes that your role may
give, like switching the stream category to the game being played. Answer on the portal's **Home** page, under
**Needs a yes**.

## It doesn't connect?

When the app can't reach your Cuebot, the Deck, Dashboard and Chat show **Can't reach …** with your Cuebot's name, the
address it tried, a list of things to check, and **Retry**. Go through it:

![Can't reach Demo Cuebot: the address it tried, Retry, Paired Cuebots, Device settings and the list of things to check](../../assets/shots/mobile/phone/error-cant-reach-cuebot.png){ width="320" }

- Is Cuebot running on the computer?
- Is the phone on the same Wi-Fi as the computer? (Not on mobile data, and not on a guest network.)
- On the computer: are the **Phone app and REST API** and the **HTTP server** on, with **Allow LAN connections** ticked, and their
  **Address** set to `0.0.0.0` (so other devices can reach them)? Did you click **Apply and restart servers**? See
  [Cuebot's servers](../developers/servers.md).
- Is a firewall on the computer blocking Cuebot? The phone needs the ports of both cards (7475 and
  7474 at the start). On Windows, allow Cuebot on **private networks** when Windows asks. On Linux with ufw, allow them
  from your home network, for example `sudo ufw allow from 192.168.1.0/24 to any port 7474:7475 proto tcp` (use your
  own network's range); with firewalld, `sudo firewall-cmd --permanent --add-port=7474-7475/tcp`, then
  `sudo firewall-cmd --reload`.
- Still nothing, even with the firewall off? Another app may be blocking connections. On Windows, the ChatGPT /
  Codex app's sandbox service is a known cause: see
  [Troubleshooting](../help/troubleshooting.md#common-problems) for how to check and fix it.
- On Android 17 and newer, the app needs **local network access** (**Nearby devices** in the app's settings). It
  asks for it once you have paired. **Device settings** on this screen opens the right page.
- On iPhone and iPad, the app needs **Local Network** access. iOS asks the first time the app connects. Said no? Turn
  it on in the iPhone's **Settings › Privacy & Security › Local Network**, or in **Settings › Cuebot Companion**.
- Is Cuebot updating? It closes and opens again in about 30 seconds. Your pairing stays, so just wait a moment. A
  yellow **Reconnecting…** bar shows meanwhile.
- Did the computer get a new address? Pair again with a fresh code.

Other messages:

- **Pair again**: Cuebot did not accept the phone's token, for example after you clicked **Regenerate**. Tap
  **Pair again** and scan a fresh code.
- **Can't open the deck**, with **The deck code changed**: you clicked **New deck token**. Tap **Pair again**. The other
  sections still work.
- **No deck turned on**: make one in Cuebot under **Buttons › Phone & Web Decks**.
- **Update Cuebot**: your Cuebot is older than the app. The other sections still work.

**Settings › Troubleshooting** in the app opens the [Troubleshooting](../help/troubleshooting.md) page on this website.

!!! note "New"
    The phone app is new. Tell us what works and what doesn't with **Send feedback** in the app's **Settings**, or on
    the [issues page](https://github.com/TechDaddyKB/cuebot/issues). See also [What's experimental](../help/experimental.md).
