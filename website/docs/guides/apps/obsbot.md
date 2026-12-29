# OBSBOT

OBSBOT makes webcams that can turn and follow you by themselves: the Tiny, Meet and Tail cameras. Cuebot can turn the
camera, zoom, jump to a saved position, change how it tracks you, change picture settings, take a snapshot and more. It
also starts your actions when the camera moves, zooms or goes to sleep. For example: a `!zoom` chat command can zoom in
on your face for ten seconds.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **OBSBOT**, card **OBSBOT Center (OSC)**. ++ctrl+k++ finds pages
    and cards, not this sub-page: type "stream apps" there, then click **OBSBOT** in the list under **OBS & Stream Apps**.

![The OBSBOT sub-page: the OBSBOT Center (OSC) card with Host, Port, UDP, Reply port, Poll every, the camera box, Connect, and the greyed-out Quick controls](../../assets/shots/apps/connect-obs-stream-apps-obsbot.png)

!!! warning "Partly tested"
    Cuebot was tried with a real OBSBOT Center 2.0.18 on Windows, but without a camera. It connects, and OBSBOT Center
    takes the steps. What a real camera does with them is not tried yet. See [What's experimental](../help/experimental.md).

## Two ways to connect

- **Through OBSBOT Center**, the camera's own app. This works with Tiny, Meet and Tail cameras. OBSBOT Center runs
  on Windows and macOS, and it must be running.
- **Straight to a Tail 2 or a Tail Air** over your network, without OBSBOT Center. This also works on Linux, but the
  camera understands fewer commands this way.

On Linux there is no OBSBOT Center: point Cuebot at a Tail 2 / Tail Air's own address, or at a Windows or Mac computer
that runs OBSBOT Center.

OBSBOT also lists the Tail 2 ADV, Tail Air 2 and Talent cameras as controllable directly. Cuebot's direct modes only
know the Tail 2 and the Tail Air: use other models through OBSBOT Center.

Neither way has a password. Only use it on networks you trust, like your home network.

## Set it up through OBSBOT Center

Cuebot talks to OBSBOT Center with **OSC**, a simple remote-control language many stream tools use. OSC can travel two
ways: **UDP** (quick little messages) or **TCP** (a steady connection). Pick either; both sides need the same one.

**In OBSBOT Center:**

OBSBOT Center does not listen to other apps until you set this up.

1. Open **Settings › OSC**.
2. **Host** is empty at first. Click the **...** button next to it and choose `127.0.0.1` if Cuebot runs on this computer.
3. If there is a switch for OSC, turn it on. Pick **UDP** or **TCP**.
4. Note the **receive port**: the port OBSBOT Center listens on (a **port** is the door number an app listens on).
   In version 2.0.18 it is `16284`, the same as in Cuebot. For UDP, also note the port it sends its replies to.

??? note "No switch for OSC, and Cuebot keeps waiting?"
    In version 2.0.18 on Windows, without a camera, we found no switch on that page, and OSC stayed off. This turned it
    on. It is not an official OBSBOT instruction, so keep a copy of the file.

    1. Close OBSBOT Center completely.
    2. Press ++win+r++, type `%APPDATA%\OBSBOT_Center` and press ++enter++.
    3. Copy `global.ini` to a safe place, then open it in Notepad.
    4. Change `OSC=false` to `OSC=true`, save, and start OBSBOT Center again.

**In Cuebot:**

1. Open **Connect › OBS & Stream Apps › OBSBOT**.
2. Leave **Host** at `127.0.0.1` if OBSBOT Center runs on this computer.
3. Type OBSBOT Center's receive port in **Port** (Cuebot starts with `16284`), and pick the same **UDP** or **TCP**.
4. For UDP: type OBSBOT Center's reply port in **Reply port (UDP)** (Cuebot starts with `57120`).
5. Leave the camera box on **Auto (from the camera name)**.
6. Click **Connect**.

**Did it work?** The status says **Connected to OBSBOT Center at tcp://…** (TCP) or **OBSBOT Center answered at
udp://…** (UDP). **Camera** shows the selected camera, **Presets** its saved positions, and **Cameras in OBSBOT Center**
lists every camera. Now try the **Quick controls**.

## Set it up straight to a Tail 2 or Tail Air

1. Find the camera's address (IP) on your network, for example in your router or the OBSBOT app.
2. In Cuebot, open **Connect › OBS & Stream Apps › OBSBOT** and type the camera's address in **Host**.
3. In the camera box pick **Tail 2 direct (no OBSBOT Center)** or **Tail Air direct (no OBSBOT Center)**.
4. Leave **Port** at `16284`: Cuebot then uses the camera's own port, `57110`, by itself.
5. Click **Connect**.

Reached this way, the camera knows only part of the commands: moving, zooming, mirror, focus, exposure, white balance,
presets, AI mode, tracking speed, recording and snapshots on the camera. Sleep and wake, field of view, the AI lock,
recording on the computer, decimals for the gimbal position and the Tiny and Meet steps need OBSBOT Center. A step that
needs OBSBOT Center stops with a clear message (see [Something wrong?](#something-wrong)).

A Tail 2 reached directly has a few extras:

- It turns further: pan −159 to 159 degrees and tilt −62 to 62 (through OBSBOT Center: pan −129 to 129, tilt −59 to
  59).
- Its zoom speed goes up to 10 (through OBSBOT Center: 11).
- **AI tracking on/off (Tail 2 reached directly)** switches tracking on or off. Its **Set AI mode** only knows
  0 single person and 1 several people, so this is the way to make it stop following you.
- OBSBOT's Tail 2 sheet also has **Auto Zoom** (`SetAutoZoom`, 0-7, from close-up to long shot) and **Only Me**
  (`SetOnlyMe`, 0 or 1). Cuebot has no step for them: use **Send OSC message (advanced)** with the address
  `/OBSBOT/Camera/Tail2/SetAutoZoom` or `/OBSBOT/Camera/Tail2/SetOnlyMe` and the number.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer running OBSBOT Center, or the Tail's own address when you connect to it directly. | `127.0.0.1` |
| **Port** | OBSBOT Center's receive port. Left at 16284 with a direct Tail, Cuebot uses the Tail's port 57110. | `16284` |
| **UDP** / **TCP** | How messages travel. Pick the same as in OBSBOT Center. A Tail reached directly takes both. | UDP |
| **Reply port (UDP)** | Only for UDP: the port Cuebot listens on for replies. Use the reply port set in OBSBOT Center. | `57120` |
| **Poll every (s)** | How often Cuebot asks for zoom, angle, AI lock and presets. `0` means never ask. | `5` |
| Camera box | Which camera family the steps talk to: **Auto (from the camera name)**, **Tiny series**, **Tail series**, **Meet series**, **Tail 2 direct (no OBSBOT Center)**, **Tail Air direct (no OBSBOT Center)**. Pick a family only if controls do not work. | Auto |
| **Connect automatically on startup** | Connects as soon as Cuebot starts. | Off |
| **Reconnect when the connection drops (or OBSBOT Center is not running yet)** | Keeps trying by itself when the link is lost, or when OBSBOT Center was not open yet. | On |

Buttons: **Connect**, **Disconnect** and **Refresh** (asks the camera for its state now, like zoom and presets).

**Quick controls** (they work once connected):

- the arrow buttons turn the camera a little left, up, down or right;
- **Reset gimbal** points it straight ahead again (the gimbal is the motor that moves it);
- **AI lock** turns the tracking lock on or off;
- **Zoom** with **Set zoom** zooms to the number in the box (0 widest, 100 closest);
- **Preset** **1**, **2** and **3** move to a saved position;
- **Snapshot** takes a picture. OBSBOT Center only saves it while its preview window is open.

**Last OSC message** shows the last thing the camera sent, handy for **Send OSC message (advanced)** and the
**Other OBSBOT message (advanced)** trigger.

Settings are stored in `streamapps.json`.

## Triggers

Add them on **Automation › Actions** with **+ Add trigger**, in the **OBSBOT** group.

| Trigger | Runs when… | Useful variables |
| --- | --- | --- |
| **Connected** / **Disconnected** | Cuebot starts or stops talking to OBSBOT Center or the camera | `%reason%` (Disconnected) |
| **Zoom changed** | The zoom changes, from Cuebot, OBSBOT Center or the camera | `%obsbot.zoom%`, `%obsbot.oldZoom%` |
| **Gimbal moved** | The camera turns or tilts | `%obsbot.yaw%` (left-right), `%obsbot.pitch%` (up-down) |
| **AI tracking locked/unlocked** | Tracking locks onto someone, or lets go. **State**: Any, Locked, Unlocked | `%obsbot.aiLocked%` |
| **Camera slept or woke** | The camera goes to sleep or wakes up. **State**: Any, Awake, Asleep | `%obsbot.awake%` |
| **Selected camera changed** | Another camera is picked in OBSBOT Center | `%obsbot.deviceName%` |
| **Other OBSBOT message (advanced)** | Any other OSC message from OBSBOT. **Addresses** filters it | `%obsbot.address%`, `%obsbot.arg0%` |

Every OBSBOT trigger also gives `%obsbot.host%`, `%obsbot.port%` and `%obsbot.transport%`. All variables are on the
[OBSBOT triggers page](../../reference/triggers/obsbot.md).

## Sub-actions

Add them with **+ Add step**, in the **OBSBOT** group. Most steps have **Camera**: 1 is the first one in
OBSBOT Center's list, 2 the second and so on (**Select camera** only knows 1 to 4).
Leave it empty for the camera selected in OBSBOT Center. With a Tail reached directly, **Camera** is ignored. In
**Select camera**, **Camera** is the camera to pick (it starts at `1`), not a filter.

Some steps only fit one camera family; the name says so, like **(Tiny)**, **(Tail 2)** or **(Meet)**. Steps with a
**Camera series** box (Auto, Tiny, Tail) use the camera box of the card when left on Auto.

| Sub-action | What it does |
| --- | --- |
| **Move gimbal** | Turns the camera **Up**, **Down**, **Left** or **Right** at **Speed (1-100)**, for **Duration (ms, optional)**, or until a step with **Stop**. |
| **Set gimbal position** | Turns to an exact angle: **Pan** −129 to 129 and **Pitch** −59 to 59 degrees, **Speed (0-90)**. **Send decimals** sends exact decimals (OBSBOT Center only). |
| **Reset gimbal** | Points the camera straight ahead again. |
| **Go to preset position** | Moves to saved position 1, 2 or 3. |
| **Set zoom** / **Zoom to maximum / minimum** | **Zoom (0-100)**, 0 widest; **Speed (optional, 0-11)**, empty means instant. Or all the way in or out. |
| **Set field of view** | 86° (widest), 78° or 65°. OBSBOT Center only. |
| **Wake / sleep camera** | Wakes the camera, puts it to sleep, or toggles. OBSBOT Center only. **Toggle** needs the camera to be the selected one: OBSBOT Center does not tell if another camera is awake. |
| **AI tracking lock (Tiny)** | Locks tracking onto the person it follows, unlocks, or toggles. |
| **Set AI mode** | How the camera tracks. The numbers differ per model: see [AI mode numbers](#ai-mode-numbers). |
| **AI tracking on/off (Tail 2 reached directly)** | Switches tracking **On** or **Off** on a Tail 2 reached directly. Through OBSBOT Center it stops with a message; use **Set AI mode** there. |
| **Set tracking mode (Tiny)** | Headroom, Standard or Motion. Tiny 2, Tiny 2 Lite and Tiny SE only have Standard and Motion. |
| **Set tracking speed** | How fast it follows: see [Tracking speed](#tracking-speed). **Axis** Pan or Tilt (1-10) is for a Tail 2. |
| **Lock pan / tilt axis (Tail 2)** | Stops a Tail 2 from turning one way. OBSBOT Center only. |
| **Set auto framing (Meet)** | Disable, Single or Group. Sending **Single** again switches between close-up and upper body. |
| **Set virtual background (Meet)** | Disable, Blur, Green screen or Replacement. Sending the same choice again switches to its other kind: **Green screen** twice gives a blue screen. |
| **Standard mode (Meet)** | Back to the plain picture. |
| **Set image setting** | Focus, exposure, shutter, ISO, white balance and more. The **Value** help lists the numbers per setting. **White balance shift** and **Red/blue gain** are only for Tiny 3, Tiny 3 Lite and Meet Flip. |
| **Set mirror** | Flips the picture left to right. |
| **Recording** | **PC recording**, **High-fps recording** or **Camera recording (Tail)**, Start or Stop. See [Recording and snapshots](#recording-and-snapshots). |
| **Take snapshot** | **PC snapshot** or **Camera snapshot (Tail)**. |
| **Select camera** | Picks which camera OBSBOT Center controls, if you have more than one. |
| **Get camera state** | Puts zoom, angle, AI lock, presets and more in variables like `%obsbot.zoom%`. If OBSBOT does not answer, the step still counts as done, with `%obsbot.isConnected%` False and the rest empty. |
| **Send OSC message (advanced)** | For experts: any address from OBSBOT's OSC sheets, with its **Arguments**. |

All fields and variables are on the [OBSBOT sub-actions page](../../reference/sub-actions/obsbot.md). Scripts can use
the [obsbot functions](../../reference/script-functions/obsbot.md).

### AI mode numbers

| Camera | Numbers |
| --- | --- |
| Tiny 2 | 0 no tracking, 1 normal, 2 upper body, 3 close-up, 4 headless, 5 lower body, 6 desk, 7 whiteboard, 8 hand, 9 group |
| Tiny 2 Lite, Tiny SE | only 0, 1, 2, 3 and 9 |
| Tiny 3, Tiny 3 Lite | 0 single person, 1 group, 2 voice tracking, 3 desk, 4 hand, 5 whiteboard |
| Tail Air (through OBSBOT Center) | 0 no tracking, 1 normal, 2 upper body, 3 close-up, 4 headless, 5 lower body, 6 animal, 7 group |
| Tail Air (direct) | 0, 1, 2, 3, 6, 7 |
| Tail 2, Tail 2s (through OBSBOT Center) | 0 single person, 1 group, 2 animal, 3 animal close-up |
| Tail 2 (direct) | 0 single, 1 several people |

When OBSBOT Center tells Cuebot the camera's name, Cuebot only accepts that model's numbers. When it does not, Cuebot
accepts every number of the family, and a number your camera does not have is probably ignored.

### Tracking speed

- Tiny 3, Tiny 3 Lite and Tail Air: 0 slow, 1 standard, 2 fast.
- Tail 2 and Tail 2s: 0 super lazy, 1 lazy, 2 slow, 3 fast, 4 crazy, 5 auto. Reached directly, 5 means custom.
- Other Tiny cameras have no tracking speed.

### Recording and snapshots

- **PC recording** records on the computer. It does not work while another app (like OBS) is using the camera. With
  several cameras it records the selected one.
- **High-fps recording** is only for the Tail 2s, Tiny 3 and Tiny 3 Lite.
- **PC snapshot** only works while the computer shows the picture, for example with OBSBOT Center's preview open.
- **Camera recording (Tail)** and **Camera snapshot (Tail)** record on the camera. The Tail 2S does not have them.

## Examples

**A `!zoom` command.**

1. Make a chat command `!zoom` and an action called `Zoom in` with the trigger **Commands › Command triggered**.
2. Add **OBSBOT › Set zoom** with **Zoom (0-100)** `80`.
3. Add **Core › Delay** for 10 seconds.
4. Add **OBSBOT › Set zoom** with **Zoom (0-100)** `0`.

**Look at the guitar.** Save the guitar view as preset 2 in OBSBOT Center. Then make an action with **OBSBOT › Go to
preset position**, **Preset** `2`, and run it from a deck button or hotkey.

**Camera to sleep at the end.** Add **OBSBOT › Wake / sleep camera** with **State** **Sleep** to your "stream ended"
action.

## On the OBSBOT side

- You need OBSBOT Center (free, from OBSBOT) on Windows or macOS, or a Tail 2 / Tail Air on your network.
- OBSBOT publishes its OSC commands as spreadsheets on the
  [OBSBOT Center OSC page](https://www.obsbot.com/explore/obsbot-center/osc): one for OBSBOT Center
  (revision 2026-05-08), one for the Tail 2 and one for the Tail Air. Cuebot follows them.
- A Tail reached directly takes UDP and TCP on port **57110** and sends its UDP replies from port **57120**. Over TCP it
  only speaks OSC 1.0.
- OBSBOT does not document OBSBOT Center's own default ports. `16284` is what version 2.0.18 uses, and `57120` is the
  reply port community setups use. Copy the numbers your OBSBOT Center shows.

## Something wrong?

| Cuebot says | What to do |
| --- | --- |
| **Sending to udp://…; waiting for OBSBOT Center to answer (OSC on? ports match?)** | UDP sends, but nothing comes back. Check OSC is on in OBSBOT Center and its **Host** is not empty, **Port** is its receive port and **Reply port (UDP)** is the port it sends to. |
| **OBSBOT Center stopped answering at …; still trying** | OBSBOT Center was closed or OSC was turned off. Cuebot keeps trying. |
| **tcp://… not reachable (…)**, often with **retrying in …** | OBSBOT Center is closed, or the port or the UDP/TCP choice is wrong. |
| **A Tail 2 reached directly has no … (it is an OBSBOT Center command). Connect through OBSBOT Center, or send raw OSC.** | That step needs OBSBOT Center. Connect through it, or use **Send OSC message (advanced)**. |
| **Only a Tail 2 reached directly can switch AI tracking on or off. Through OBSBOT Center, use Set AI mode.** | Use **Set AI mode** with 0 (no tracking), where your camera has it. |
| **AI mode … does not exist for this camera series (valid: …)** | Use one of the numbers in the message. |
| **Toggle cannot be used for camera 2 now: ...** | OBSBOT Center only tells if the selected camera is awake. Choose **Wake** or **Sleep**, or put a **Select camera** step first. |
| **OBSBOT Center did not tell if AI tracking of camera 2 is locked. ...** | Choose **Lock** or **Unlock** instead of **Toggle**. |
| **Camera must be a number ...** | Type 1, 2, 3 and so on in **Camera**, or leave it empty. |
| **OBSBOT Center can only select camera 1 to 4** | **Select camera** cannot reach a fifth camera. Type its number in **Camera** of the other steps instead. |
| **Could not send … to OBSBOT Center: …** | The message could not go out. Check the connection. |
| A step says it is done, but nothing happens | Over UDP Cuebot cannot see whether a message arrived. Check that the card says **OBSBOT Center answered**. |
| A control does nothing | Pick your camera family in the camera box instead of **Auto (from the camera name)**. |
| PC recording does nothing | Another app (like OBS) is using the camera. |
| The snapshot is not saved | Open OBSBOT Center's preview window. |

## How it works (for the curious)

Cuebot sends OSC messages to OBSBOT Center, or to the Tail's own OSC server on port 57110, over UDP or TCP. It asks
for the camera's state every **Poll every (s)** seconds and reads the answers to fill in the card and the variables.
