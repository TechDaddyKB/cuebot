# Animaze

Cuebot can change your Animaze avatar, background or quickscene, play emotes, special actions, poses and idle
animations, and turn Animaze's virtual camera on or off. It can also start an action when Animaze connects or closes. Example: a
new follower makes your avatar wave. New to this? See [VTuber apps](index.md) for what Cuebot can do with each app.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › **VTuber apps** (in the list on the left) › card **Animaze**. Or press
    ++ctrl+k++ and type "animaze".

![The Animaze card: Host 127.0.0.1, Port 9000, Connect automatically, Keep trying, and the Connect, Disconnect and Reload buttons](../../../assets/shots/vtuber/card-stream-apps-animaze.png)

!!! warning "Partly tested"
    The steps were tried with Animaze from Steam on Windows. The trigger **Avatar changed** did not run: that version of
    Animaze does not tell Cuebot when the avatar changes. Quickscenes were not tried. See
    [What's experimental](../../help/experimental.md).

**What you need**

- **Animaze** (from Steam). Animaze runs on **Windows only**. Cuebot talks to it over the network, so Cuebot can run on
  the same Windows PC (the usual case) or on another PC.
- Animaze's own **Animaze API** switched on. It is Animaze's official, documented way in for other programs
  ([Animaze API](https://holotechconfluence.atlassian.net/wiki/spaces/HD/pages/157941761/Animaze+API)). No key or
  account is needed.

## Set it up

1. In Animaze open **Settings** › **Animaze API** and switch **Enabled** on. It is off at first, and it uses port
   **9000**.
2. In Cuebot open the **Animaze** card. Leave **Host** at `127.0.0.1` when Animaze runs on this PC.
3. Press **Connect**. The status says something like "Connected to Animaze at 127.0.0.1:9000: 12 avatars, 8 emotes,
   3 special actions", and a line shows "Avatar: …" with the avatar you are using.
   It says 0 avatars? Open **Avatars** in Animaze once (close its news window first). Cuebot then lists them by itself
   within half a minute. A step with an avatar's exact name works without the list too.
4. Your avatar's emotes appear with a **Play** button each. Press one to check that it works.
5. In an action, use the steps under **Animaze** (see below). The name boxes suggest what your avatar has once you
   are connected.

## Every setting on the card

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The PC where Animaze runs. `127.0.0.1` means this same PC. | `127.0.0.1` |
| **Port** | The port in Animaze's **Animaze API** settings. Only change it if you changed it there too. | `9000` |
| **Connect automatically on startup** | Connects to Animaze as soon as Cuebot starts. | Off |
| **Keep trying when Animaze closes (or its API is off)** | Tries again by itself, so you can open Animaze before or after Cuebot. | On |
| **Connect** / **Disconnect** | Opens or closes the connection. | |
| **Reload** | Reads your avatars, emotes and animations again. | |
| **Play** (next to each emote) | Plays that emote now, as a test. | |

## Steps (sub-actions)

| Step | What it does | Setting |
| --- | --- | --- |
| **Load Animaze avatar** | Switches to another avatar. | **Avatar**: its name, as Animaze lists it |
| **Load Animaze background scene** | Switches the background scene. | **Scene**: its name, as Animaze lists it |
| **Play Animaze emote** | Plays an emote, like `Angry`. | **Emote**: its name |
| **Play Animaze special action** | Plays one of the avatar's special actions, like `Hello`. | **Special action**: its name or its number |
| **Animaze pose** | Puts the avatar into one of its poses. | **Pose**: its name or its number |
| **Animaze idle animation** | Switches the avatar's idle animation. | **Idle animation**: its name or its number |
| **Load Animaze quickscene** | Loads one of your saved quickscenes (avatar, background and settings together). | **Quickscene**: its **number**; 0 is the first slot, 1 the second, and so on |
| **Animaze virtual camera on/off** | Turns Animaze's virtual camera on or off. | **Virtual camera**: On or Off (default On) |

Emotes, special actions, poses and idle animations belong to the avatar you are using, so the lists change when you
change avatar. Each step reads the list of the avatar you are using now. The suggestions can still show the avatar before
it: click **Reload** on the card to read them again.

Quickscenes have no names in Animaze (only a number and a picture), so the **Quickscene** box suggests the numbers.
Typing anything else fails with "'…' is not a quickscene number. Use its number (0 = the first)."

**Play Animaze emote** puts the emote it played into `%animaze.emote%`. Full details:
[Animaze sub-actions](../../../reference/sub-actions/animaze.md).

## Triggers

| Trigger | Runs when | Settings | Variables |
| --- | --- | --- | --- |
| **Animaze › Connected** | Cuebot connects to Animaze. | | `%animaze.host%`, `%animaze.port%` |
| **Animaze › Disconnected** | The connection ends. | | `%animaze.host%`, `%animaze.port%`, `%reason%` |
| **Animaze › Avatar changed** | Animaze switches avatar, whoever switched it. Did not run with Animaze from Steam (December 2026). | **Avatars**: avatar names separated by commas, empty = any | `%avatar%`, `%previousAvatar%` |

Full details: [Animaze triggers](../../../reference/triggers/animaze.md).

## Something wrong?

| What you see | What to do |
| --- | --- |
| The card keeps saying it is trying to connect | Switch on **Settings** › **Animaze API** › **Enabled** in Animaze, and check that **Port** matches. |
| A step fails with "Animaze: …" | That is Animaze's own answer: Animaze refused the request. Check the name you typed. |
| "Animaze has no pose called '…' for this avatar." (or emote, special action, idle animation) | The avatar you are using has no such item. Pick one from the suggestions. A pose, special action or idle animation can also be a number. |
| "Animaze did not answer … in time." | Animaze is busy or stuck. Try again, or restart Animaze. |
