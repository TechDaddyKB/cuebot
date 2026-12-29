# GoXLR

The **GoXLR** and **GoXLR Mini** from TC-Helicon are mixers for streamers: faders, mute buttons, voice effects and a
sampler. Cuebot can move faders, mute channels, switch effects and profiles, play samples and change the lights. Any
GoXLR button can also start a Cuebot action. For example: a channel point reward turns on the **Robot** voice for 30
seconds.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › **GoXLR** (listed under **Apps &
    devices** on the left). Cards: **Connection** and **Device**. Or press ++ctrl+k++ and type "GoXLR".

![GoXLR before connecting, with the Connection and Device cards open](../../assets/shots/devices/connect-apps-devices-goxlr.png)

Cuebot talks to the GoXLR through the free **GoXLR Utility**, an open-source program that replaces TC-Helicon's own
GoXLR app. It is made by fans, not by TC-Helicon. TC-Helicon's app has no public way for other programs to control it,
so you need the GoXLR Utility for this. The Utility's connection for other programs is **documented by the Utility's
makers** ([The GoXLR Utility API](https://github.com/GoXLR-on-Linux/goxlr-utility/wiki/The-GoXLR-Utility-API)), so this
is an official way in to the Utility.

## What you need

- A GoXLR or GoXLR Mini.
- The **GoXLR Utility**, from [github.com/GoXLR-on-Linux/goxlr-utility](https://github.com/GoXLR-on-Linux/goxlr-utility).
  It runs on **Windows, Linux and macOS**, and so does this part of Cuebot. TC-Helicon's GoXLR app must be closed: the
  two cannot run at the same time. The Utility's makers say it is now in "maintenance mode", so new versions are rare.
- No account, key or password.

## Set it up

1. Install and start the GoXLR Utility, and check your GoXLR works in it.
2. In Cuebot click **Connect** on the left edge, then **Apps & devices**, then **GoXLR** in the list under it. Open the
   **Connection** card.
3. Leave **Host** on `localhost` (this computer) and **Port** on `14564`. (A **port** is the door number an app listens
   on. 14564 is the GoXLR Utility's.)
4. Leave **Device serial** empty, unless you have more than one GoXLR: then type the serial number of the one to use.
5. Click **Connect**.
6. Tick **Connect automatically on startup**. **Keep trying while the GoXLR Utility is not running, and reconnect when
   it closes** is ticked already, so Cuebot finds the Utility by itself when you start it later.

**How you know it worked:** the status says **Connected to GoXLR Utility …** with its version, and **Detected:** shows
your GoXLR and its serial number. Open the **Device** card: it now shows your faders with a volume slider and a **Mute**
button each, your **Profile** and **Mic profile** (pick one and click **Load**), a **Mute mic (cough)** button and
buttons for the voice effects. **Test** checks that the Utility answers and says how fast.

### GoXLR on another computer

If the GoXLR is plugged into a different computer (for example a gaming PC, with Cuebot on a streaming PC):

1. In the GoXLR Utility on that computer, open **System** › **Utility Settings**.
2. Tick **Allow UI Network Access (requires restart)**.
3. Restart the GoXLR Utility.
4. In Cuebot type that computer's address in **Host**, like `192.168.1.30`, and click **Connect**.

Without this, the Utility only listens on its own computer.

## Every setting

| Setting | Card | What it does | Default |
| --- | --- | --- | --- |
| **Host** | Connection | The computer the GoXLR Utility runs on. | `localhost` |
| **Port** | Connection | The Utility's port. | 14564 |
| **Device serial** | Connection | Which GoXLR to use when you have more than one. Empty: the first one. | Empty |
| **Connect automatically on startup** | Connection | Connects when Cuebot opens. | Unticked |
| **Keep trying while the GoXLR Utility is not running, and reconnect when it closes** | Connection | Keeps trying until the Utility answers, and reconnects after it closes. | Ticked |
| **Connect** / **Disconnect** / **Test** | Connection | Connects, disconnects, or checks that the Utility answers. | |
| Faders, **Mute**, **Profile** + **Load**, **Mic profile** + **Load**, **Mute mic (cough)**, effect buttons | Device | Try things on your GoXLR right from Cuebot. | |

## What Cuebot can do

In an action, click **+ Add step** or **+ Add trigger** and search for **GoXLR**. Channels are Mic, Line In, Console,
System, Game, Chat, Sample, Music, Headphones, Mic Monitor and Line Out. Faders are A, B, C and D. Volumes are 0 to
100.

### Sub-actions (do this)

| Sub-action | What it does |
| --- | --- |
| **Set volume** | Sets a channel's volume (**Volume (0-100)**, default 100), or moves it up or down (tick **Add to current value**; a negative number lowers it). |
| **Mute fader** | Mutes, unmutes or toggles a fader. **Fader or channel**: a fader A to D, or the channel on a fader, like `Music`. **State**: **Mute** uses the button's own setting (for example only on stream), **Mute to all** silences it everywhere, **Unmute**, **Toggle** (the default). |
| **Cough / mic mute** | Mutes or unmutes your microphone, like the Cough button. |
| **Set effect on/off** | Turns **FX** (the main effects switch), **Megaphone**, **Robot** or **Hard Tune** on, off or toggle. |
| **Select effect preset** / **Load effect preset from library** | Picks one of the six effect presets (1 to 6, or its name), or loads a saved one into the active preset. |
| **Load profile** / **Load mic profile** | Switches to a saved profile (all mixer settings) or mic profile (microphone sound). **Remember** (ticked by default) makes the Utility load it again next time it starts. |
| **Play sample** | Plays or stops a sampler sound. **Bank**: Active (the default), A, B or C. **Button**: Top Left, Top Right, Bottom Left or Bottom Right. **Mode**: Play next, Play by index or Stop. **Sample index**: for Play by index, 1 is the button's first sample. |
| **Select sampler bank** | Switches bank A, B or C. |
| **Set fader channel** | Changes which channel a fader controls, like Music on fader B. |
| **Set fader mute function** | Where a fader's mute button silences the sound: All, To Stream, To Voice Chat, To Phones, To Line Out, To Stream 2 or To Streams. |
| **Set routing** | Sends a sound to an output, or keeps it out, like Music not on stream. |
| **Set global colour**, **Set fader colours**, **Set button colours**, **Set lighting animation** | The GoXLR's lights. Colours are hex, like `#FF8800`. Animations need a GoXLR whose firmware supports them. |
| **Set scribble strip text** | Writes a short text on a fader's little screen. |
| **Get status** | Reads volumes, mutes, effects and the sampler into variables for later steps. |
| **Send raw command** | For experts: any command the GoXLR Utility understands, as JSON. Tick **Raw request** to send a whole request. The answer is in `%goXlrResponse%`. |

The GoXLR Mini has no effects, effect presets, sampler or scribble strips, so those steps (and the matching **Get
status** variables) need a full-size GoXLR.

Full details: [GoXLR sub-actions](../../reference/sub-actions/goxlr.md).

### Triggers (when this happens)

They run for changes made anywhere: on the GoXLR itself, in the GoXLR Utility, or by Cuebot. Every trigger (except
**Utility connected** and **Utility disconnected**) has a **Devices** box for the GoXLR's serial number: leave it empty
for any GoXLR.

| Trigger | Runs when | Settings |
| --- | --- | --- |
| **Button pressed** / **Button released** | You press or let go of any GoXLR button. Turns every button into a Cuebot hotkey. | **Buttons** |
| **Volume changed** | A channel's volume changes. `%goXlrVolume%` and `%goXlrPreviousVolume%` hold the new and old value. | **Channels** |
| **Fader mute changed** | A fader is muted or unmuted. `%goXlrMuted%` is true or false. | **Faders**, **Channels**, **State** (Any, Muted, Unmuted) |
| **Cough / mic mute changed** | The Cough button mutes or unmutes your mic. | **State** (Any, Muted, Unmuted) |
| **Effect turned on/off** | A voice effect is switched on or off. | **Effects**, **State** (Any, On, Off) |
| **Effect preset changed** | Another effect preset is picked. | **Presets** |
| **Profile changed**, **Mic profile changed** | Another profile is loaded. | **Profiles** / **Mic profiles** |
| **Fader channel changed** | A fader gets another channel. | **Faders**, **Channels** |
| **Routing changed** | A sound is sent to or cut from an output. | **Inputs**, **Outputs**, **State** (Any, Routed, Not routed) |
| **Sample started/stopped** | The sampler plays or stops. | **Banks**, **Sampler buttons**, **State** (Any, Playing, Stopped) |
| **Sampler bank changed** | The sampler switches bank. | **Banks** |
| **Device connected** / **Device disconnected** | A GoXLR is plugged in or out. | |
| **Utility connected** / **Utility disconnected** | Cuebot connects to the GoXLR Utility, or loses it. | |

Leave a box empty for any; type names with commas between them to pick some. **Buttons** takes names like `Cough`,
`Bleep`, `Fader 1 Mute`, `Effect Select 1` or `Sampler Top Left`. `%goXlrButtonName%` tells you which one it was.

!!! note "Moving a fader by hand"
    Sliding a fader on the GoXLR sends many **Volume changed** events, one for each little step. Keep actions on that
    trigger short.

Full details: [GoXLR triggers](../../reference/triggers/goxlr.md).

## Examples

**Robot voice reward.** Make an action called *Robot voice*. Add the trigger **Twitch > Channel point reward** for your
reward. Add **Set effect on/off** with **Effect** `Robot` and **State** `On`; then **Delay** with **Milliseconds**
`30000`; then **Set effect on/off** with **Effect** `Robot` and **State** `Off`.

**Show "mic muted" on stream.** Make an action with the trigger **Cough / mic mute changed**. Add an **If** step with
**Value** `%goXlrMuted%`, **Operator** `equals`, **Compare to** `true`, and under **True** and **False** the OBS step
**Set source visibility** to show or hide your "muted" picture.

**Spare button as a hotkey.** Make an action with the trigger **Button pressed** and **Buttons** `Bleep`. Add whatever
you like, for example **Play sound** or a scene switch.

## Something wrong?

| You see | What to do |
| --- | --- |
| **Connecting to the GoXLR Utility at …** then **…; retrying in …** | The GoXLR Utility is not running, or not on that address. Start it. Check **Host** and **Port**. |
| **the GoXLR Utility closed the connection** | The Utility was closed or restarted. Cuebot reconnects if **Keep trying…** is ticked. |
| **GoXLR Utility … · no GoXLR plugged in** | The Utility runs, but sees no GoXLR. Plug it in, and close TC-Helicon's own GoXLR app. |
| **the server did not answer GetStatus like the GoXLR Utility** | Something else listens on that port. Check **Port** matches the GoXLR Utility's settings. |
| Cuebot on another computer cannot connect | In the GoXLR Utility open **System** › **Utility Settings**, tick **Allow UI Network Access (requires restart)** and restart the Utility. Allow port 14564 in that computer's firewall. |
| A step about effects, the sampler or the scribble strip does nothing | You have a GoXLR Mini, which has none of those. |
| **Cannot Set state when Mute button is in 'Hold' Mode** | The GoXLR Utility does not let other programs set the cough button while it is on **Hold**. Set the button to **Toggle** in the Utility. |
| **Set lighting animation** does nothing | Your GoXLR's firmware has no lighting animations. |

!!! note "Tried with a real GoXLR"
    The GoXLR was tried for real, with the GoXLR Utility on Linux. See [What's experimental](../help/experimental.md)
    for what has been checked.

## How it works (for the curious)

The GoXLR Utility runs a small web server on `localhost:14564`. Cuebot opens a **WebSocket** to it (a connection that
stays open both ways) at `/api/websocket`, asks for the full state once, and then gets a short message after every
change, so triggers are instant. Nothing needs a password. The Utility only listens on this computer unless you turn on
**Allow UI Network Access**. Settings are stored in `goxlr.json` in Cuebot's data folder (see
[Where Cuebot keeps your things](../help/your-data.md#where-cuebot-keeps-your-things)).
