# More than one persona (profiles)

Do you stream as more than one character, each with its own Twitch, YouTube, Kick or Rumble account? Give each one a
**profile**. A profile is a whole Cuebot of its own: its own accounts, mods, donation services, actions, commands,
overlays and viewers. You switch between them in two clicks, and nothing from one persona leaks into the other. For
example: **Kitsune** streams on one Twitch account, **Night Owl** on another, each with its own alerts.

!!! tip "Where to find it"
    **Settings** (left rail, at the bottom) › **Settings** › sub-page **Profiles**, with the cards **Your profiles** and
    **New profile**. Or click the profile name in the top bar and choose **Manage profiles…**, or press ++ctrl+k++ and
    type "profiles".

![Settings > Settings > Profiles: the Your profiles and New profile cards](../../assets/shots/platforms/settings-settings-profiles.png)

## What a profile keeps

Each profile has its own:

- **Accounts**: Twitch, YouTube, Kick and Rumble, broadcaster and bot.
- **Mods**: the [mod portal](../mods/mod-portal.md), its mods, roles and invites.
- **Services**: [tips and donations](../services/tips-and-donations.md), [webhooks](../services/webhooks.md) like
  Ko-fi, and the [Discord bot](../services/discord-bot.md).
- **Everything you build**: actions, commands, timers, overlays, widgets, decks, hotkeys, voices and variables.
- **Your viewers**: points, quotes, users and groups, top spenders, subathon timers and goals.

All profiles share the things that belong to your computer, not to a persona: the theme and where the window is,
backups, updates, big downloads like Python and voices, and the [servers](../developers/servers.md) (their ports and
the API token). Because the servers are shared, the [phone app](../mods/phone-app.md), OBS docks and other programs
keep working after a switch, with no new pairing.

You start with one profile, called **Main**. If you used Cuebot before profiles came, everything you had is in Main.

## Make a profile

1. Go to **Settings › Settings › Profiles**. (Or click the profile name in the top bar and choose **Manage
   profiles…**.)
2. Open the **New profile** card and type a **Name**, like `Night Owl` (up to 40 characters).
3. Pick a **Colour**. The colour shows next to the name, so you can tell at a glance which persona is open.
4. Under **Start with**, choose **Nothing: start empty**, or **A copy of** another profile.
5. For a copy, tick the parts to bring along (see the table).
6. Click **Make profile**.

| Part | What it brings along |
| --- | --- |
| **Actions, timers, queues and watchers** | Every action with its triggers and steps. |
| **Chat commands** | Your !commands and their settings. |
| **Overlays and widgets** | Overlays, their widgets, pictures and sounds. The copy gets **new overlay links**, so OBS needs the new links after the switch. |
| **Decks, hotkeys and controllers** | Deck buttons, keyboard shortcuts, Stream Deck, MIDI and game controllers. |
| **Global variables** | Remembered values, like a death counter. Viewer variables stay behind. |
| **Stream apps and devices** | OBS, Streamlabs Desktop, lights and mixers. |
| **Voices and voice control** | Speech engines and keys, voice aliases and voice control. |

!!! note "Sign-ins are never copied"
    A copy never takes the sign-ins of Twitch, YouTube, Kick, Rumble, the mod portal, donation services, webhooks or the
    Discord bot. So the new persona can never post as the old one by mistake. Switch to the new profile and sign in to
    its own accounts.

## Switch profiles

Any of these works:

- **The top bar**: click the profile name (with its coloured dot) and choose another profile.

    ![The top bar's profile menu open: the other profiles and Manage profiles…](../../assets/shots/platforms/profiles-menu.png)

- **The tray icon**: right-click it, choose **Profiles**, then the profile.
- **The jump box**: press ++ctrl+k++ and type the profile's name. It shows as `Profile: Night Owl`. Press ++enter++.
- **Settings › Settings › Profiles**: pick the profile in **Your profiles** and click **Switch to this profile**.
- **A shortcut**: start Cuebot with `--profile "Night Owl"` (see [Command-line options](../help/command-line-options.md)).
  If Cuebot is already running, it switches. Make one desktop shortcut per persona and switching is one double-click.
- **Your phone**: on the phone app's [Dashboard](../mods/phone-app-screens.md#dashboard), the **Profile** card shows
  the open persona. Tap **Switch** (on iPhone and iPad: tap the **Profile** row, and a **Profiles** sheet opens), pick
  another one, and confirm with **Switch**. See also [iPhone and iPad](../mods/phone-app-iphone.md).

    ![The phone app's Switch profile list: Kitsune (open) and Night Owl](../../assets/shots/mobile/phone/dashboard-profile-switch-dialog.png){ width="320" }

- **An action**: the **Switch profile** step (see below), so a deck button or a chat command can switch.

Switching saves everything, closes Cuebot and opens it again on the other profile, in the same place on your screen. It
takes a few seconds. Cuebot doesn't make a start-up backup when it only switches.

## Not while you are live

Switching persona in the middle of a stream is almost never what you want, so Cuebot checks first. While any platform
says you are live:

- **In Cuebot** (the top bar, the tray, ++ctrl+k++, Settings): a message says you are live. Choose the same profile
  again within 10 seconds to switch anyway.
- **On your phone**: the app asks **Switch anyway?**
- **The Switch profile step** does nothing and fails, unless you tick **Switch even while live**.
- **A shortcut with `--profile`** switches anyway: you asked for that profile on purpose.

## Get each persona's stream ready by itself

Two triggers (see [How actions work](../actions/how-actions-work.md)) make a switch do the setup for you:

- **Profile started** runs every time Cuebot opens on this profile, also right after a switch. Put this persona's
  setup in it: switch the OBS scene collection, load the VTube Studio model, set the stream title. Its variables
  include `%profile%`, `%profileId%`, `%previousProfile%` and `%previousProfileId%` (empty when Cuebot just started).
- **Profile stopping** runs just before Cuebot switches away. Cuebot waits for these actions (at most 10 seconds), so
  you can say goodbye in chat or put OBS back. Its variables include `%profile%`, `%profileId%`, `%nextProfile%` and
  `%nextProfileId%`.

Each profile has its own actions, so give each persona its own **Profile started** action.

## Switch from an action

The **Switch profile** step opens Cuebot on another profile. Pick the profile in **Profile** (it suggests your
profiles' names). Tick **Switch even while live** to switch even during a stream. Put it last in its action: Cuebot runs the **Profile stopping** actions, then closes and opens again. Use it on a
[deck](../apps/decks.md) or [Stream Deck](../apps/stream-deck.md) button, or a hotkey, for one-press switching.

Your [mods](../mods/mod-portal.md) can't use this step: the mod portal never lets mods switch your persona.

## From other programs

Programs that use Cuebot's [REST API](../developers/rest-api.md) can read the profiles with `GET /api/v1/profiles` and
switch with `POST /api/v1/profiles/{id}/activate` (send `"force": true` to switch while live). See the
[REST API reference](../../reference/rest-api.md#profiles).

When you have more than one profile, the window title shows the open one too, like `Cuebot – Night Owl`.

## Only one persona is online at a time

Only the open profile is connected. While **Night Owl** is open:

- **Kitsune**'s chat, events and alerts don't reach Cuebot.
- **Kitsune**'s mods see the mod portal as offline.
- Webhooks for **Kitsune** (Ko-fi, Patreon…) are missed. The relay passes them on but never stores them. Ko-fi and the
  other services keep their own list, so you can look there.

**OBS**: overlay links belong to one profile (a copied profile gets new ones). Give each persona its own OBS scene collection, with that persona's
overlay links in its browser sources.

## Rename, recolour or delete

On **Settings › Settings › Profiles**, pick a profile in **Your profiles**. Change its **Name** or **Colour** and click **Save**.

**Delete profile** removes a profile with its sign-ins, actions, overlays and everything else. Click it twice to be
sure. You can't delete the open profile: switch to another one first. A [backup](../help/backups.md) made before still
has it.

## Where profiles live

Each profile is a folder inside your [data folder](../help/your-data.md), under `profiles`, like `profiles/night-owl`.
The folder name stays the same when you rename the profile. A [backup](../help/backups.md) holds every profile.

## Something wrong?

- **"You are live on …" and nothing switches.** Cuebot checks that you are not live. Choose the same profile again
  within 10 seconds to switch anyway, or tick **Switch even while live** in the step.
- **OBS shows the wrong overlays after a switch.** Each profile has its own overlay links: use a separate OBS scene
  collection per persona.
- **The new persona has no chat.** Sign-ins are never copied: sign in to its own accounts on the
  [platform pages](index.md).
