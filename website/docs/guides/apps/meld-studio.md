# Meld Studio

Meld Studio is a streaming app, like OBS Studio. Your stream is made of **scenes**, and each scene holds **layers**
(a camera, an image, a game capture, a browser page). Cuebot can switch scenes, show and hide layers, turn effects on
and off, mute audio tracks, start the stream and more. It also starts your actions when something changes in Meld.
For example: when you switch to your "Be right back" scene, Cuebot can mute your microphone for you.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **Meld & PolyPop** › card **Meld Studio**. Or press ++ctrl+k++
    and type "meld".

![The OBS & Stream Apps page with the Meld & PolyPop sub-page picked in the list on the left: the Meld Studio card on top, the PolyPop card below it](../../assets/shots/apps/connect-obs-stream-apps-meld-polypop.png)

## What you need

- Meld Studio. It can run on this computer or on another computer in your home network.
- Nothing else: Meld has no password or key for remote control.

## Set it up

**Meld runs on this computer?** You do not have to change anything in Meld. Meld always listens on this computer, at
`127.0.0.1` port `13376` (a **port** is the door number an app listens on).

**Meld runs on another computer?** Then Meld has to let other computers in:

1. In Meld Studio, open **Settings**.
2. Open **Advanced**.
3. Under **WebChannel Server**, switch on **Allow remote connections**.

Meld has no password, so only do this on networks you trust (like your home network). Meld's own help:
[Meld Studio settings](https://meldstudio.co/docs/settings/).

**In Cuebot:**

1. Click **Connect** in the left rail, then **OBS & Stream Apps**, then **Meld & PolyPop** in the list on the left.
2. Click the **Meld Studio** card to open it.
3. Leave **Host** at `127.0.0.1` if Meld runs on this computer. Otherwise type the other computer's address.
4. Leave **Port** at `13376`.
5. Tick **Connect automatically on startup** if you want Cuebot to connect every time it starts.
6. Click **Connect**.

**How to know it worked:** the status says something like **Connected to Meld Studio at 127.0.0.1:13376 (WebChannel
API v2, 5 scenes)**. The card shows the **Current scene** and lists your **Scenes**: click **Show** next to one to
switch to it. The buttons **Toggle stream**, **Toggle recording** and **Screenshot** work now too. Careful: **Toggle
stream** really goes live, or really ends your stream.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer where Meld runs. `127.0.0.1` means this computer. | `127.0.0.1` |
| **Port** | The door number Meld listens on. Meld always uses 13376 today. | `13376` |
| **Connect automatically on startup** | Connects to Meld as soon as Cuebot starts. | Off |
| **Reconnect when the connection drops (or Meld is not running yet)** | Keeps trying by itself when Meld closes or is not open yet. It waits a bit longer after each try. | On |

The buttons on the card:

| Button | What it does |
| --- | --- |
| **Connect** / **Disconnect** | Opens or closes the link to Meld. |
| **Toggle stream** | Goes live in Meld if you are not live, or ends the stream if you are. |
| **Toggle recording** | Starts or stops recording in Meld. |
| **Screenshot** | Asks Meld to take a picture of your stream. Meld saves it itself. |
| **Show** (next to a scene) | Switches Meld to that scene. |

## What Cuebot can do

### Triggers (when this happens...)

Add them on **Automation › Actions** with **+ Add trigger**, in the **Meld Studio** group. Most have a box to react only
to some names (**Scenes**, **Layers**, **Effects** or **Tracks**): type names (or Meld's ids) separated by commas, or
leave it empty for any. The "changed" triggers also have a **State** list, so you can react only to one side:

| Trigger | Runs when... | **State** choices | Useful variables |
| --- | --- | --- | --- |
| **Connected** / **Disconnected** | Cuebot connects to Meld, or loses it | | `%meldStudio.host%`, `%meldStudio.name%` |
| **Scene changed** | Meld shows another scene live | | `%meldStudio.sceneName%`, `%meldStudio.oldSceneName%` |
| **Scene staged** | You put a scene in the "up next" spot | | `%meldStudioEvent.sceneName%` |
| **Streaming started** / **Streaming stopped** | You go live, or end the stream | | |
| **Recording started** / **Recording stopped** | A recording starts or stops | | |
| **Layer visibility changed** | A layer is shown or hidden | Any, Visible, Hidden | `%meldStudioEvent.layerName%`, `%meldStudioEvent.visible%` |
| **Effect enabled state changed** | An effect on a layer is switched on or off | Any, Enabled, Disabled | `%meldStudioEvent.effectName%`, `%meldStudioEvent.enabled%` |
| **Track muted state changed** | An audio track is muted or unmuted | Any, Muted, Not muted | `%meldStudioEvent.trackName%`, `%meldStudioEvent.muted%` |
| **Track monitoring state changed** | You start or stop hearing a track in your headphones (monitoring) | Any, Monitoring, Not monitoring | `%meldStudioEvent.monitoring%` |
| **Track gain changed** | A track's volume changes | | `%meldStudioEvent.gain%` (0 is silent, 1 is full) |
| **Any Meld change (advanced)** | Anything in Meld changes. Pick the kind in **Event** | | `%meldStudioEvent.event%` |

Every variable is on the [Meld Studio triggers page](../../reference/triggers/meld-studio.md).

### Sub-actions (do this...)

A **sub-action** is one step inside an action. Add them with **+ Add step**, in the **Meld Studio** group. Most
layer steps have a **Scene** box: leave it empty and Cuebot looks in the live scene first, then in all scenes. A
layer's id works as well as its name.

| Sub-action | What it does |
| --- | --- |
| **Show scene** | Switches to another scene, live. |
| **Stage scene** / **Show staged scene** | Puts a scene "up next", then shows it later. Cuebot does not stage vertical scenes. |
| **Get current scene** / **Get scenes** | Keeps the live scene in `%currentScene%`, or all scene names in `%meldStudio.scenes%`. |
| **Set layer visibility state** | Shows, hides or flips (Toggle) a layer, like `Webcam`. |
| **Set effect enabled state** | Turns an effect on a layer on, off, or flips it. |
| **Set track muted state** / **Set layer track muted state** | Mutes, unmutes or flips an audio track, or one layer's sound. |
| **Set track monitoring state** | Turns listening to a track in your headphones on or off. |
| **Set track gain** | Sets a track's volume, from 0 (silent) to 1 (full). |
| **Set browser layer URL** | Makes a browser layer open another web page. |
| **Set image/media layer source** | Swaps the picture or video in an image or media layer. |
| **Media layer control** | Play, Pause, or Seek (jump to a time) in a video or sound layer. |
| **Streaming** / **Recording** | Start, Stop or Toggle. |
| **Record clip** | Saves the last moments as a clip, up to 90 seconds. Leave **Length** empty (or 0) for the longest clip Meld can make. Clipping must be on in Meld (see [below](#something-wrong)). |
| **Replay** | Shows or dismisses Meld's instant replay. |
| **Take screenshot** | Meld takes a picture and saves it itself. **Orientation** is Horizontal or Vertical. |
| **Take vertical screenshot** | The same, always vertical. Needs Meld's Multi Canvas. |
| **Toggle virtual camera** | Turns Meld's virtual camera on or off. |
| **Widget event** | Presses a button on a Meld widget, like `CONFETTIPOP_TRIGGER`, or adds time to a subathon timer. |
| **Get status** | Keeps `%meldStudio.isConnected%`, `%meldStudio.isStreaming%` and `%meldStudio.isRecording%`. |
| **Set item property** / **Send Meld command (advanced)** | For experts: change any setting by name, or send one of Meld's own commands. |

**A chapter marker in your recording?** There is no ready-made step yet. Use **Send Meld command (advanced)** with
**Command** `meld.insertRecordingChapterMarker`.

Every setting of every step is on the [Meld Studio sub-actions page](../../reference/sub-actions/meld-studio.md).
Scripts can use the [meldstudio functions](../../reference/script-functions/meldstudio.md).

## Examples

**Mute the microphone on the BRB scene.**

1. Make an action called `BRB mute`.
2. Add the trigger **Meld Studio › Scene changed** and type `Be right back` in **Scenes**.
3. Add **Meld Studio › Set track muted state** with **Track** `Microphone` and **State** **Muted**.

Make a second action for your other scenes with **State** **Not Muted**, or use **Toggle** if you only switch between
two scenes.

**Confetti for a big cheer.**

1. Make an action called `Confetti`, with the trigger for cheers (bits) from your platform.
2. Add **Meld Studio › Widget event** with **Event** `CONFETTIPOP_TRIGGER`. Your scene needs a confetti widget.

**Show the camera for 10 seconds.**

1. Make an action called `Camera peek`.
2. Add **Meld Studio › Set layer visibility state** with **Layer** `Webcam` and **State** **Visible**.
3. Add a 10 second delay (**Core › Delay**).
4. Add the same step again with **State** **Hidden**.

## On the Meld Studio side

- Meld Studio's remote control is called the **WebChannel API**. It is free and needs no account or key
  ([Meld's WebChannel API](https://github.com/MeldStudio/streamdeck/blob/main/WebChannelAPI.md)).
- Meld always listens on `127.0.0.1` port `13376` on its own computer.
- To reach Meld from another computer, switch on **Settings › Advanced › WebChannel Server › Allow remote
  connections** in Meld ([Meld Studio settings](https://meldstudio.co/docs/settings/)). Anyone on your network can then
  control Meld, because there is no password.

## Something wrong?

| Cuebot says | What to do |
| --- | --- |
| **127.0.0.1:13376 not reachable (...)**, often with **retrying in ...** | Meld is closed: open it. If Meld runs on another computer, **Allow remote connections** is off in Meld, or a firewall blocks port 13376. Check the **Host** and **Port**. |
| **The WebChannel server at this address does not publish Meld Studio's "meld" object.** | Something else answers on that port. Check the **Port** is Meld's. |
| **Meld Studio did not answer in time.** | Meld is busy. Try again. |
| **This Meld Studio version does not offer '...'. Update Meld Studio.** | Your Meld is too old for that step. Update Meld. |
| **Meld Studio has no scene '...'.** (or layer, effect, audio track) | Check the spelling. Type names as Meld shows them. |
| **Meld Studio cannot stage the vertical scene '...'.** | Cuebot does not stage vertical scenes. Use **Show scene** instead. |
| **Layer '...' is not a browser layer.** (or media layer) | The step does not fit this kind of layer. Pick another layer. |
| **The file '...' does not exist.** | Check the path in **File**. |
| **Record clip** says Completed, but there is no clip | Clipping is off in Meld. In Meld open **Settings › General › Clipping**, click **Edit** next to **Clipping Output** and switch on **Enable Clipping**. |
| A vertical screenshot is not saved | Meld makes one only with its Multi Canvas. |
| **Meld Studio is not connected.** | Click **Connect** on the card first. |

!!! warning "Partly tested"
    Cuebot was tried with Meld Studio 0.10.10 on Windows. Going live from Cuebot, its two triggers and the virtual camera
    were not tried yet. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Meld offers a "WebChannel" over a WebSocket (a live two-way link between two programs) on port 13376. Cuebot connects
to it, reads your scenes, layers, effects and tracks, and listens for changes. Settings are stored in
`streamapps.json`.
