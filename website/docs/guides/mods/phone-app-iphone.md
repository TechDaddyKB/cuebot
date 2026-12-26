# The app on iPhone and iPad

Cuebot Companion for iPhone and iPad does the same things as the Android app: the same five sections, the same texts
and the same buttons. Some things look or work the iOS way, like swiping a row instead of a ⋮ menu. This page lists
every difference, so you can follow the other pages (which show Android) on an iPhone or iPad.

!!! tip "Where to find it"
    Get it from the [App Store](https://apps.apple.com/us/app/cuebot-companion/id6835937932). It needs iOS or
    iPadOS 18 or newer. In the app, the menu button (☰, top left) opens **Deck**, **Dashboard**, **Chat**, **Mods**
    and **Settings**, as on Android.

Start with [The phone app](phone-app.md) (getting it, pairing, approving, modding) and
[Every screen of the phone app](phone-app-screens.md). Come back here when something on your iPhone looks different.

## Android and iPhone side by side

| What | Android | iPhone and iPad |
| --- | --- | --- |
| Get the app | [Google Play](https://play.google.com/store/apps/details?id=digital.techdaddy.cuebot.companion), or the APK from the releases page | [App Store](https://apps.apple.com/us/app/cuebot-companion/id6835937932) |
| Close the side menu | Tap beside it, Back, or swipe it left | Tap beside it |
| Waiting changes in the menu | A number next to **Mods**, and a dot on the menu button | A number next to **Mods** (no dot on the menu button) |
| **Keep menu open** works on | Any screen at least about 600 points wide: tablets, most phones turned sideways | iPad when the app has the whole screen or most of it (not Slide Over or a narrow Split View), and the big iPhones (Plus, Pro Max) turned sideways |
| Pair: picture of the code | **Choose an image of the code** | **Choose a photo of the code** (the iOS photo picker) |
| Rename or remove a paired Cuebot | ⋮ on the row › **Rename** / **Remove** | Swipe the row left › **Rename** / **Remove** |
| Leave Stream mode | Hold the top-right corner, or Back | Hold the top-right corner for about a second |
| Choose deck | Icon next to ☰, opens a list | **Choose deck** button in the top bar, opens a menu |
| Switch profile | **Switch** button on the Profile card, then a list | Tap the **Profile** row (with the up and down arrows), then the **Profiles** sheet |
| While switching profile | The Profile card says **Switching to …** | A bar at the top of the Dashboard says **Switching to …** |
| Top spenders period and platform | Chips | Segmented buttons |
| Chat platform filter | Chips | Segmented buttons |
| Moderate a chat line | Tap it, or press and hold it | Tap it (a sheet opens) |
| **Ban** asks first | A dialog | An action sheet |
| A waiting change shows | What it is, and when the mod asked | What it is, and who asked and what part of Cuebot it is about |
| Streamers you mod for: rename, forget | ⋮ on the row › **Rename** / **Forget on this phone** | Swipe the row (**Rename**, **Forget**), or press and hold it (**Rename**, **Forget on this phone**) |
| Join with an invite: paste | **Paste the invite link** | The iOS **Paste** button (iOS may ask whether the app may paste) |
| Sign out of a streamer's portal | ⋮ in the portal › **Sign out on this phone** | **More** button (⋯) at the top right › **Sign out on this phone** |
| Mod sign-in | Opens in your browser | Opens in an iOS sign-in sheet |
| Network permission | **Nearby devices** (Android 17 and newer) | **Local Network** |
| **Pair again** screen | With an **Open Settings** button | Text only: open **Settings** from the menu |
| **Send feedback** | A dialog | A full sheet, where you pick **Problem** or **Idea** |
| **Rate the app** | Only once the app is on Google Play | Opens the App Store review page |

## What works the same

These used to differ, and now work the same on both:

- **Pairing from a link asks first.** Scanning the pairing code with the iPhone's Camera app (or tapping a
  `cuebot://pair` link) opens Cuebot Companion, which asks **Pair with …?** with the computer's address. Tap **Pair**
  only if it is your own Cuebot; **Cancel** leaves everything as it was.
- **Notifications.** A mod's change waiting for your OK, or Cuebot's own question, shows as a notification, also while
  the app is open. Tapping it opens **Mods**. iOS asks for permission the first time there is something to show.
  As a mod, you also get one when the streamer's Cuebot needs a yes your role may give, while their portal is open.
- **The number next to Mods** stays up to date on every page, not only after you open **Mods**.
- **The first screen** (before pairing) has a **Pair a Cuebot** button.
- **Can't reach Cuebot** lists the firewall check too (are the REST API and HTTP server ports, 7475 and 7474 at the
  start, let in?).

Like on Android, the app only checks while it is open; it doesn't run in the background.

## Local Network access

iOS asks whether Cuebot Companion may find and connect to devices on your local network the first time the app
connects to your Cuebot. Tap **Allow**: without it, the app can't reach your computer, and **Can't reach Cuebot** asks
"Did iOS block Local Network access for Cuebot Companion?".

Said no by mistake? Open the iPhone's **Settings › Privacy & Security › Local Network** and switch on
**Cuebot Companion**. **Open Settings** on the **Can't reach Cuebot** screen takes you to the app's own settings page.
See Apple's [Local network privacy](https://support.apple.com/102229) help.

## Notifications

Turned notifications off? Open the iPhone's **Settings › Notifications › Cuebot Companion** and switch on
**Allow Notifications**. See Apple's help on [notifications](https://support.apple.com/108781).

## Something wrong?

- **The app can't reach Cuebot**: check Local Network access (above), then the list in
  [It doesn't connect?](phone-app.md#it-doesnt-connect).
- **Keep menu open does nothing on an iPhone**: only the big iPhones keep it open, and only turned sideways. On iPad
  it doesn't work in Slide Over or a narrow Split View: give the app more of the screen.
- **No Switch button on the Profile card**: tap the **Profile** row itself.
- **Pressing and holding a chat line does nothing**: tap it instead.
- **No notifications**: allow them in the iPhone's Settings (above). The app only checks while it is open.
