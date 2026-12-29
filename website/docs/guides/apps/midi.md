# MIDI

**MIDI** is how music gear talks to a computer: keyboards, drum pads, knob boxes and fader boxes. Cuebot can listen to
that gear, so a pad or a knob starts an action, like a big hotkey board. It can also send MIDI back, for example to
light up a pad or move a motorised fader. For example: pad 1 on your pad controller plays your "hype" sound and switches
to your Hype scene.

!!! tip "Where to find it"
    **Buttons** (left rail) › **MIDI & Controllers** › **MIDI** (listed under
    **MIDI & Controllers** on the left). Or press ++ctrl+k++ and type "MIDI".

![Buttons > MIDI & Controllers > MIDI with the New device settings, MIDI In, Events and MIDI Out cards](../../assets/shots/devices/buttons-midi-controllers-midi.png)

Two words you will see:

- **MIDI In** is gear that sends to Cuebot (you press it, Cuebot hears it).
- **MIDI Out** is gear (or a program) that Cuebot sends to. The same device can be both.

## What you need

- A MIDI device: plugged in by USB, or through a MIDI interface. Programs that make virtual MIDI ports also work.
- **Windows, Linux or macOS.** MIDI works on all three. Cuebot uses each system's own MIDI layer, so there is nothing to
  install on Windows and macOS. On Linux it uses the **ALSA sequencer** (the `alsa-lib` / `libasound2` package), which
  every desktop Linux already has.
- No account and no extra program. MIDI is an open standard, so there is no vendor API involved.

## Set it up

### 1. Add your device

1. Plug in your device.
2. In Cuebot click **Buttons** on the left edge, then **MIDI & Controllers**, then **MIDI** in the list under it.
3. Open the **MIDI In** card and pick your device in the **Device** list. If it is not there, open the **New device
   settings** card and click **Refresh device list**.
4. Optional: type a short name of your own in **Name (optional)**, like `Pads`. Your actions use this name. Left empty,
   the device's own name is used.
5. Click **Add MIDI In**. The device gets a row with its state. Click **Open** if it is not open yet.

![The MIDI In card with Name, Device and Add MIDI In](../../assets/screens/card-midi-in.png)

The line at the top of the page shows how many devices are open (like **Connected  1 of 1 MIDI device open**) and
which **Backend** Cuebot uses: **WinMM** on Windows, **ALSA sequencer** on Linux, **CoreMIDI** on macOS.

Each device row has:

| Box | What it does | Default |
| --- | --- | --- |
| Name | Your own name for the device. Actions use it. | What you typed, or the device's name |
| Device | Which MIDI device this row uses. | The one you picked |
| **Auto open** | Opens the device by itself when Cuebot starts. | Ticked |
| **Reopen** | If the device goes away (cable pulled), Cuebot keeps trying to open it again. | Ticked |
| The number box | How many seconds Cuebot waits between tries to open it again (1 to 3600). | 5 |
| **Open** / **Close** | Starts or stops using the device now. It stays in the list. | |
| **Delete** | Removes the device from the list. | |

Under each row, its state and the last message are shown, like **Open**. Cuebot looks at the list of devices every
2 seconds, so it notices quickly when you unplug or plug in a device.

![The New device settings card with Auto open on startup, Reopen on close and Refresh device list](../../assets/screens/card-new-device-settings.png)

The **New device settings** card holds the starting values for devices you add later:

| Setting | What it does | Default |
| --- | --- | --- |
| **Auto open on startup** | New devices get **Auto open** ticked. | Ticked |
| **Reopen on close** | New devices get **Reopen** ticked. | Ticked |
| **Retry every … seconds** | New devices wait this long between tries (1 to 3600). | 5 |
| **Refresh device list** | Looks again for MIDI devices, for example after you plugged one in. | |

### 2. Teach Cuebot your keys and knobs (Learn)

An **event** is one key, pad, knob or button on your device, with a name you choose, like `Pad 1` or `Volume knob`. The
**MIDI Message** trigger can then start only for that one. Without events, the trigger still starts for every key and
knob (with **Event** set to `Any`).

![The Events card before a device is picked](../../assets/screens/card-events-select-a-midi-in-device.png)

1. In the **MIDI In** card, click your device's row. The card below it is now called **Events of Pads** (your device's
   name). Before you pick a device it says **Events (select a MIDI In device)** and its buttons are greyed out.
2. Click **Learn new event**.
3. Press the pad, or turn the knob, on your device. Cuebot adds an event and fills in **Command** (the kind of message,
   like **NoteOn** for a key or **ControlChange** for a knob), **Ch** (the MIDI channel, 1 to 16) and **Data** (which
   key or knob, 0 to 127). It also gives the event a name by itself, like `NoteOn C4 (ch 1)` or
   `ControlChange Volume (ch 1)`.
4. Give it a better name, like `Pad 1`.
5. Repeat for each pad or knob you want to use.

Cuebot waits 60 seconds for you to press something. After that it says **Learning stopped.** Click **Stop learning** to
stop waiting sooner.

To change which key an event you already have listens to, click **Learn** on its row and press the new key.

**Add event** adds an empty event that you fill in by hand, if you know the numbers from your device's manual.

The **Events of …** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Ignore NoteOff while learning** (top of the card) | While learning, letting go of a key is skipped, so the key press is what gets learned. Events you learn this way also get **Ignore NoteOff** ticked. | Ticked |
| The switch at the start of a row | Switches the event on or off. Off: it matches nothing. | On |
| Name | Your name for the event. Actions use it. | Made by Learn |
| **Command** | The kind of message: **NoteOn** (key pressed), **NoteOff** (key let go), **ControlChange** (knob or fader), **PatchChange**, **PitchWheelChange**, **KeyAfterTouch**, **ChannelAfterTouch**, **Sysex** and a few rarer ones. | NoteOn |
| **Ch** | The MIDI channel, 1 to 16. | 1 |
| **Any** next to **Ch** | Any channel counts. | Unticked |
| **Data** | Which key or knob, 0 to 127. | 0 |
| **Any** next to **Data** | Any key or knob counts. | Unticked |
| **Ignore NoteOff** | Letting go of a key does not count, only pressing it. | Unticked (ticked by Learn, see above) |
| The grey numbers | The exact numbers the device sent for this event (the "raw message"). For a SysEx event, these are what must match. | |
| **Learn** / **Delete** | Learns this event again, or removes it. | |

The **Incoming messages** card at the bottom of the page lists everything your devices send, as it happens. Handy to
see what a knob really sends. **Clear** empties the list. Timing clock and "active sensing" messages are left out:
some gear sends them many times a second.

### 3. Add a MIDI Out device (only to send MIDI)

![The MIDI Out card and Test send](../../assets/screens/card-midi-out.png)

1. Open the **MIDI Out** card, pick the device in the **Device** list, optionally give it a name, and click
   **Add MIDI Out**. Its row has the same boxes as a MIDI In row.
2. Try it with **Test send**: pick the device, the kind of message (like **NoteOn**), the channel and two numbers (like
   `60` for the key and `127` for how hard), and click **Send**. Many pad controllers light up a pad this way.
3. **Send SysEx** sends an advanced device-specific message, typed as hex numbers like `F0 7E 7F 06 01 F7`. Only for
   gear whose manual tells you to.

## What Cuebot can do

### The trigger (when this happens)

In an action, click **+ Add trigger** and search for **MIDI Message** (category **MIDI**).

| Setting | What to put in | Default |
| --- | --- | --- |
| **Device** | Your name for the MIDI In device (like `Pads`), or its system name as the device list shows it, or `Any`. | `Any` |
| **Event** | The name of an event you learned, like `Pad 1`. `Any` means every message from the device, also ones that match no event. | `Any` |

!!! note "Any really means any"
    With **Event** `Any`, the trigger runs for every message: pressing a key **and** letting go of it, and every small
    turn of a knob. **Ignore NoteOff** only helps when **Event** is set to that one event.

Variables the trigger gives your action:

| Variable | What it holds |
| --- | --- |
| `%name%` | Your name for the device, like `Pads`. |
| `%deviceName%` | The system's name for the device. |
| `%eventName%` | The first event that matched, like `Pad 1` (empty when none matched). |
| `%eventNames%` | All events that matched, one per line. |
| `%commandCode%` / `%commandCodeNum%` | The kind of message, like `NoteOn`, and its number. |
| `%channel%` | The MIDI channel, 1 to 16. |
| `%noteNumber%`, `%noteName%` | For keys: the key number and its name, like `C4`. |
| `%velocity%`, `%velocityNormal%` | For keys: how hard, 0 to 127, and the same from 0 to 1. |
| `%controllerNumber%`, `%controllerName%` | For knobs: the knob number and its standard MIDI name, like `MainVolume`. This is a MIDI knob name, not a game controller. |
| `%value%`, `%valueNormal%` | The key velocity or knob position, and the same from 0 to 1. |
| `%rawMessage%`, `%rawBytes%` | The exact message the device sent. |
| `%timestamp%` | When it arrived. |

Full details: [MIDI trigger](../../reference/triggers/midi.md).

### Sub-actions (send MIDI)

In an action, click **+ Add step** and search for **MIDI**. Each one has:

- **Name**: a label for you; it is not sent.
- **Device**: your MIDI Out name. Empty means the first MIDI Out device. A closed device is opened for you.
- **Channel** (not on SysEx): 1 to 16. Default `1`. Empty sends on all 16 channels.

| Sub-action | Settings | Defaults |
| --- | --- | --- |
| **Note On** | Plays a note, or lights a pad. **Note** (0 to 127, or a name like `C4`), **Velocity** (0 to 127), **Duration (ms)** (how long it is held), **Send Note Off** (let the note go when the time is up). Untick **Send Note Off** to keep a pad lit. | Note 60, Velocity 127, Duration 500, Send Note Off ticked |
| **Control Change** | Moves a knob or fader. **Controller** (0 to 127; 7 is volume, 10 is pan) and **Value** (0 to 127). | 0 and 0 |
| **Send any MIDI message (advanced)** | Any basic message. **Command** (NoteOn, NoteOff, ControlChange, PatchChange, ChannelAfterTouch, PitchWheelChange), **Data1** and **Data2**. For the pitch wheel, **Data1** can hold the whole value (0 to 16383) when **Data2** is empty. | NoteOn, 0, 0 |
| **Send SysEx message (advanced)** | A device-specific message in hex, like `F0 7E 7F 06 01 F7`. `F0` and `F7` are added for you when missing. `%variables%` work. | |

Full details: [MIDI sub-actions](../../reference/sub-actions/midi.md).

### Use it from a script

Scripts can send MIDI and open or close devices too, with functions like `midi.sendNoteOn`, `midi.sendControlChange`,
`midi.sendSysex`, `midi.open`, `midi.close` and `midi.status`. See [MIDI script functions](../../reference/script-functions/midi.md).

## Examples

**A pad as a hotkey.** Learn pad 1 as an event called `Pad 1`. Make an action called *Hype*. Add the trigger **MIDI
Message** with **Device** `Pads` and **Event** `Pad 1`. Add **Play sound** and an OBS scene switch.

**A knob as a volume control.** Learn a knob as `Music knob`. Make an action with the trigger **MIDI Message**,
**Event** `Music knob`. Add a volume step, like Wave Link **Set channel volume** or GoXLR **Set volume**, with a
volume worked out from `%value%` (0 to 127). The trigger runs on every little turn, so keep the action short.

**Light a pad when you go live.** Add your pad controller as **MIDI Out** too. Make an action with the trigger
**Twitch > Stream online** and the sub-action **Note On** with the pad's note, **Velocity** `127` and **Send Note
Off** unticked, so the pad stays lit. Which note and velocity give which colour is in your controller's manual.

## Something wrong?

| You see | What to do |
| --- | --- |
| **No MIDI devices configured** | Add a device in **MIDI In** or **MIDI Out**. |
| **No MIDI device open** | Click **Open** on the device's row. Check the message under the row. |
| **Not started** | MIDI has not started yet. Wait a moment, or restart Cuebot. |
| My device is not in the list | Click **Refresh device list**. Check it is plugged in and shows up in other music programs. |
| **…the device is in use by another program** (Windows) | Another program (often a music program or the maker's own app) has the device open, and on Windows only one program can. Close the other program, then click **Open**. |
| **The device was unplugged** / **The device closed (unplugged?)** | Plug it back in. With **Reopen** ticked, Cuebot opens it again by itself. |
| **The ALSA sequencer could not be opened (…)** (Linux) | Load the `snd-seq` kernel module: `sudo modprobe snd-seq`. The Flatpak already has device access; if you took it away (for example in Flatseal), give it back. |
| **libasound.so.2 (ALSA) was not found. Install alsa-lib (alsa-lib / libasound2) to use MIDI.** (Linux) | Install your distribution's `alsa-lib` (Arch, Fedora) or `libasound2` (Debian, Ubuntu) package. |
| **MIDI is implemented for Windows (WinMM), Linux (ALSA sequencer) and macOS (CoreMIDI) only.** | You run Cuebot on another system. MIDI is not available there. |
| The trigger never runs | Is the device **Open**? Is the event switched on? Open the **Incoming messages** card: if nothing shows up there when you press a key, Cuebot gets nothing from the device. |
| The trigger runs twice per key | You get the key press and the release. Tick **Ignore NoteOff** on the event (events you learned already have it), **and** set **Event** in the trigger to that event, not `Any`. |
| **No MIDI Out device is configured (add one on the MIDI page).** | A MIDI step ran, but there is no MIDI Out device. Add one in the **MIDI Out** card. |
| **No MIDI Out device named '…'.** | The **Device** in a step has a name that is not on the MIDI page. Use the name from the **MIDI Out** list. |

!!! warning "Partly checked"
    Sending MIDI was tried on Windows and Linux. On a Mac, only an automated test with Cuebot's own pretend MIDI ports
    ran. Pressing keys on a real MIDI controller was not tried yet. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot uses each system's own MIDI layer: **WinMM** on Windows, the **ALSA sequencer** on Linux (where it shows up as
a client called "Cuebot") and **CoreMIDI** on macOS. Devices are opened by name, because their numbers can change
when you plug things in. Timing clock and active-sensing messages are dropped, since gear sends them many times a
second. Settings, devices and events are stored in `midi.json` in Cuebot's data folder (see
[Where Cuebot keeps your things](../help/your-data.md#where-cuebot-keeps-your-things)).
