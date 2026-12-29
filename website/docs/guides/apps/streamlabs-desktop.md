# Streamlabs Desktop

Streamlabs Desktop is a streaming app, like OBS Studio: it holds your scenes, sends your stream to Twitch or YouTube
and records it. Cuebot can remote-control it: switch scenes, show and hide sources, mute your microphone, start the
stream, save a replay and more. It also starts your actions when something happens in Streamlabs Desktop. For
example: when your stream drops and Streamlabs Desktop is reconnecting, Cuebot can post "Technical difficulties, back
in a moment!" in chat.

This page is about the **app** on your computer. Streamlabs donations, alerts and the Streamlabs website are a
different connection: see [Streamlabs](../services/streamlabs.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **OBS & Streamlabs Desktop** › card **Streamlabs Desktop** (below
    the OBS cards). Or press ++ctrl+k++, type "Streamlabs" and pick **OBS & Stream Apps › OBS & Streamlabs Desktop ›
    Streamlabs Desktop**.

![The Streamlabs Desktop card: Host, Port, API token, Connect automatically and reconnect, and the Connect and Disconnect buttons](../../assets/shots/apps/card-stream-apps-streamlabs-desktop.png)

## What you need

- Streamlabs Desktop, best on the same computer as Cuebot.
- Its **API token**. A token is a long secret code that proves Cuebot may control the app. You copy it from
  Streamlabs Desktop in the steps below.

## On the Streamlabs Desktop side

Streamlabs' own guide: [Streamlabs Desktop API: Remote Control](https://streamlabs.github.io/streamlabs-desktop-api-docs/docs/index.html).

1. In Streamlabs Desktop, open **Settings** and click **Remote Control**.
2. Click the QR code.
3. Click **Show details**.
4. Copy the **port** and the **API token**. A **port** is the door number an app listens on. Streamlabs Desktop
   usually uses `59650`.

**Streamlabs Desktop on another computer?** This was not tried with Cuebot. Streamlabs Desktop's remote control may
only accept programs on its own computer until you allow remote connections in its **Remote Control** settings.

## Set it up in Cuebot

1. Click **Connect** in the left rail, then **OBS & Stream Apps**, then **OBS & Streamlabs Desktop** in the list on the left.
2. Scroll past the OBS cards and click the **Streamlabs Desktop** card to open it.
3. Leave **Host** at `127.0.0.1` if Streamlabs Desktop runs on this computer. Otherwise type the other computer's
   address.
4. Check that **Port** is the number you copied.
5. Paste the token into **API token**. It is shown as dots.
6. Tick **Connect automatically and reconnect** if you want Cuebot to connect when it starts, and again by itself
   when you restart Streamlabs Desktop.
7. Click **Connect**.

**How to know it worked:** the dot turns green and the status says **Connected to 127.0.0.1:59650** (with your host
and port). The card then shows the **Current scene** and a button for each scene: click one to switch to it. Two more
buttons appear: **Start / stop stream** (click it, then click **Click again to start / stop stream** within 5
seconds, so you do not go live by accident) and **Start / stop recording**.

When the link drops, Cuebot tries again every 5 seconds while **Connect automatically and reconnect** is ticked, and
the status ends in "Reconnecting...".

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer where Streamlabs Desktop runs. `127.0.0.1` (or `localhost`) is this computer. | `127.0.0.1` |
| **Port** | The door number shown in Streamlabs Desktop under **Remote Control**. | `59650` |
| **API token** | The secret code from **Remote Control > Show details**. It stays hidden. | empty |
| **Connect automatically and reconnect** | Ticked: Cuebot connects when it starts, and again by itself if Streamlabs Desktop is restarted. | off |

Buttons: **Connect**, **Disconnect** (stops, and does not reconnect until you click **Connect**), and, while
connected, **Start / stop stream**, **Start / stop recording** and one button per scene.

## What Cuebot can do

### Triggers (when this happens...)

Add them on **Automation > Actions** with **+ Add trigger**, in the **Streamlabs Desktop** group.

| Trigger | Runs when... | Useful variables |
| --- | --- | --- |
| **Connected** / **Disconnected** | Cuebot connects to Streamlabs Desktop, or loses it (for example you close it) | `%reason%` (Disconnected) |
| **Scene changed** | Streamlabs Desktop switches to another scene. Type a scene in **Scene** to react to only that one | `%sceneName%`, `%previousScene%` |
| **Streaming started** / **Streaming stopped** | You go live, or end the stream. A short connection loss (reconnecting) does not count as a new start | |
| **Stream reconnecting** | Your stream dropped and Streamlabs Desktop is trying to reconnect | |
| **Stream error** | Streamlabs Desktop reports a streaming error, like losing the server | `%errorMessage%` |
| **Recording started** / **Recording stopped** | A recording starts or stops | |
| **Replay buffer started** / **Replay buffer stopped** | The replay buffer (it keeps the last moments of your stream, ready to save) turns on or off | |
| **Replay buffer saved** | A replay clip was saved to a file | `%savedReplayPath%` |
| **Studio mode changed** | Studio mode is turned on or off | `%studioMode%` (true or false) |
| **Scene collection changed** | You switch to another scene collection (a whole set of scenes) | `%sceneCollectionName%` |

The full list with every setting is on the [Streamlabs Desktop triggers page](../../reference/triggers/streamlabs-desktop.md).

### Sub-actions (do this...)

A **sub-action** is one step inside an action. Add them with **+ Add step**, in the **Streamlabs Desktop** group.
Type scene, source and filter names exactly as Streamlabs Desktop shows them.

| Sub-action | What it does |
| --- | --- |
| **Set active scene** | Switches to another scene. |
| **Get current scene** | Keeps the scene that is showing now in `%slobsScene%` (and `%currentScene%`). |
| **Set source visibility state** | Shows, hides or flips (Toggle) one source in a scene, like your camera. |
| **Hide all scene sources** / **Hide group's sources** | Hides every source in a scene, or in a group (a folder of sources). |
| **Set random group source visible** | Shows one random source from a group and hides the others. The pick is in `%randomSource%`. |
| **Set source mute state** | Mutes, unmutes or flips an audio source, like `Mic/Aux`. |
| **Set text** | Changes the words of a text source. `%variables%` work here. |
| **Set browser source URL** | Makes a browser source open another web page. |
| **Flip source** / **Rotate source** | Mirrors a source (**Axis**: Horizontal or Vertical), or turns it to an angle (90 is a quarter turn). |
| **Set source filter state** | Turns a filter (an effect, like Color Correction) on a source or scene on or off. **State** is **Enable** or **Disable** (no Toggle). |
| **Set scene filter state** | Turns a filter on a scene on or off. **State** is **Visible**, **Hidden** or **Toggle**. |
| **Set state of a random filter** / **Hide source's filters** | Changes one random filter, or turns all filters on a source off. |
| **Streaming** / **Recording** | Start, stop or toggle the stream or the recording. |
| **Replay buffer** | Start, stop or toggle the replay buffer, or **Save** the last moments as a clip. |
| **Studio mode** | **Enable**, **Disable** or **Toggle** studio mode, or **Transition** (send the preview scene live). |
| **Set scene collection** | Switches to another scene collection. It takes a moment, because every scene reloads. |
| **Get stream health** | Reads `%slobsCpu%`, `%slobsFps%`, `%slobsDroppedFrames%`, `%slobsDroppedPercent%` and `%slobsBandwidth%`. |
| **Show a Streamlabs Desktop notification** | Shows a message inside Streamlabs Desktop that only you see. Pick **Info**, **Warning** or **Success**. Tick **Play a sound** to hear it too. |
| **Send Streamlabs command (advanced)** | Sends one remote-control command of your own. The answer is in `%slobsResult%`. |

The full list with every setting is on the [Streamlabs Desktop sub-actions page](../../reference/sub-actions/streamlabs-desktop.md).
Scripts can use the [slobs functions](../../reference/script-functions/slobs.md).

!!! note "Some steps use hidden parts of Streamlabs Desktop"
    The filter steps, the **Replay buffer saved** trigger and the **Stream error** trigger use parts of Streamlabs
    Desktop that its own API documentation does not list. A Streamlabs Desktop update may break them. Cuebot still
    connects when one of them is missing.

## Examples

**A `!health` chat command.**

1. Go to **Chat > Chat Commands**, click **+**, name it `health` and type `!health` under **Commands**.
2. Go to **Automation > Actions** and make an action called `Stream health`.
3. Add the trigger **Commands › Command triggered** and choose `health`.
4. Add the sub-action **Streamlabs Desktop › Get stream health**.
5. Add **Chat (all platforms) › Send chat message (any platform)** with:
   `CPU %slobsCpu% percent, %slobsFps% FPS, %slobsDroppedFrames% dropped frames`.

**Warn when the stream drops.**

1. Make an action called `Stream dropped`.
2. Add the trigger **Streamlabs Desktop › Stream reconnecting**.
3. Add **Send chat message (any platform)** with: `My stream dropped, it will be back in a moment!`
4. Add **Streamlabs Desktop › Show a Streamlabs Desktop notification** with **Type** set to **Warning** and the
   message `Stream is reconnecting`.

**Save a replay with a hotkey or deck button.**

1. Make an action called `Save replay`.
2. Add the sub-action **Streamlabs Desktop › Replay buffer** with **Mode** set to **Save**.
3. Run the action from a hotkey or a [deck](decks.md) button. The replay buffer must be running in Streamlabs
   Desktop.

## Something wrong?

These are the texts Cuebot shows on the card, and what to do.

| Cuebot says | What to do |
| --- | --- |
| **Streamlabs Desktop needs its API token (Settings → Remote Control → Show details).** | Paste the token into **API token**. |
| **Streamlabs Desktop rejected the API token (...)** | The token is wrong or old. Copy it again from **Settings > Remote Control** and paste it. |
| **Could not reach Streamlabs Desktop at 127.0.0.1:59650. Is it running with Remote Control enabled?** | Start Streamlabs Desktop. Check the **Host** and **Port** match **Settings > Remote Control**. |
| **Streamlabs Desktop did not answer in time.** | Streamlabs Desktop is busy or stuck. Wait a moment and click **Connect** again. |
| **... has no ... named '...'.** For example "Streamlabs Desktop has no scene named 'BRB'." or "Scene 'Gaming' has no source named 'Cam'." (also for filters, groups and scene collections) | Check the spelling in your step. Capitals do not matter, but spaces do. |
| **Streamlabs Desktop is not connected.** | A step ran while Cuebot was not connected. Click **Connect** on the card, or tick **Connect automatically and reconnect**. |
| A **Streaming** or **Recording** step fails with a message from Streamlabs | Streamlabs Desktop could not start, for example because it has no stream key. The step shows Streamlabs' own reason. Fix it in Streamlabs Desktop. |

!!! warning "Partly checked"
    Connecting, scenes, sources, streaming and recording were tried with a real Streamlabs Desktop. The newer extras
    (studio mode, scene collections, stream health, notifications, the **Stream reconnecting** and **Stream error**
    triggers, and a failed start being reported) were only checked with a pretend Streamlabs Desktop. See
    [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot connects to Streamlabs Desktop's remote-control API with a WebSocket (a live two-way link between two
programs) at `ws://host:port/api`, and logs in with your token. It then listens for events like scene switches and
stream status. Settings are stored in `streamlabs-desktop.json`.
