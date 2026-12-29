# Elgato cameras and webcams (Linux only)

Cuebot can change a webcam's picture from an action, like brightness, zoom or focus, and start an action when one of
those settings changes. It works with Elgato's **Facecam** and any normal USB webcam, **on Linux only**. For example:
zoom in on your face when someone sends a big tip, and zoom back out after ten seconds. In Cuebot this is the
**Camera Hub (webcams)** card; the triggers and sub-actions are called **Elgato Camera Hub**, after Elgato's old app.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › **Lights & cameras** (listed under
    **Apps & devices** on the left) › card **Camera Hub (webcams)**. Below it is the **Elgato Studio** card. Or press
    ++ctrl+k++ and type "camera hub".

![Connect > Apps & devices > Lights & cameras, with the Camera Hub (webcams) and Elgato Studio cards](../../assets/shots/devices/connect-apps-devices-lights-cameras.png)

## Which systems work

| | Linux | Windows | macOS |
| --- | --- | --- | --- |
| **Webcam settings** (Facecam and other USB webcams) | Yes: Cuebot talks to the webcam itself | No | No |
| **Elgato Studio** and the older **Camera Hub** app | Elgato does not make them for Linux | Cuebot only sees whether they are running | Cuebot only sees whether they are running |

Elgato's app for its cameras is now **Elgato Studio**: Elgato says Studio 2.0 replaced Camera Hub (and 4K Capture
Utility), and Studio itself now changes Facecam settings and runs Prompter. Camera Hub can still be downloaded but gets
no more updates. Studio needs Windows 11 or macOS 15 or newer
([Elgato: where did Camera Hub go?](https://www.elgato.com/explorer/products/camera/where-did-camera-hub-go-meet-elgato-studio/)).

Why so little on Windows and macOS? Neither Elgato Studio nor Camera Hub has a public way for other programs to control
them (an **API**: a door that lets one app give orders to another). Elgato only documents its own Stream Deck plugin,
and Cuebot does not use private, undocumented doors. On Linux, Cuebot does not need an Elgato app at all: it talks to
the webcam directly, using the standard controls every USB webcam has, through Linux's own webcam layer (**V4L2**,
which is fully documented).

## What you need

- **Linux.**
- A **Facecam** (any model) or any normal USB webcam. They all use the same standard ("UVC").
- Permission to use the camera. On most Linux systems your user is already allowed; if not, your user must be in the
  `video` group (see [Something wrong?](#something-wrong)).
- No account and no Elgato app.

## Set it up (Linux)

1. Plug in your webcam.
2. In Cuebot click **Connect** on the left edge, then **Apps & devices**, then **Lights & cameras** in the list under it.
   Open the card **Camera Hub (webcams)**.
3. Optional: in **Only webcams named**, type part of a webcam's name, like `Elgato`, if Cuebot should leave your other
   webcams alone. Several words separated by commas work too. Empty means every webcam.
4. Click **Start**. Each webcam shows up with its name, a line with its current settings (brightness, contrast, zoom and
   so on), and where it lives on your computer with its ID (like `/dev/video0 · usb-0000:00:14.0-1`).
5. Tick **Start on startup** if Cuebot should watch your webcams every time it opens.

![The Camera Hub (webcams) card](../../assets/screens/card-camera-hub-webcams.png)

**How you know it worked:** the status line says **Connected** and the names of your webcams, and each webcam is listed
with its settings. While it runs, Cuebot checks every 2 seconds, so a webcam you plug in later shows up by itself.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Start on startup** | Cuebot starts watching your webcams by itself when it opens. | Unticked |
| **Only webcams named** | Only webcams whose name contains one of these words (commas between them) are used. | Empty (every webcam) |
| **Start** / **Stop** | Starts or stops watching your webcams. Their settings stay as they are. | |

On Windows and macOS the card shows **Not available on this system: Elgato Camera Hub has no public control API, and
direct webcam control is only implemented for Linux (V4L2).** and hides these controls.

## What Cuebot can do

### Sub-actions (do this)

In an action, click **+ Add step** and search for **Elgato Camera Hub**.

| Sub-action | What it does | Setting (default) |
| --- | --- | --- |
| **Webcam Set Brightness**, **Webcam Set Contrast**, **Webcam Set Saturation** (colour strength) | 0 to 100 % of what the webcam can do. | 50 |
| **Webcam Set Sharpness** | In the webcam's own steps (for example, a Facecam has 0 to 4). | 2 |
| **Webcam Set Focus** | Moves the focus nearer or farther, 0 to 100 %. Turn auto focus off first. | 50 |
| **Webcam Set Pan** / **Webcam Set Tilt** | Moves the picture left-right or up-down, 0 to 100 %. Only moves while zoomed in. | 50 |
| **Webcam Set Zoom** | **Zoom (100-400 %)**: 100 is the widest. | 100 |
| **Webcam Set White Balance** | How warm (orange) or cool (blue) the colours look, in Kelvin (for example 2800 to 12500 on a Facecam). Turn auto white balance off first. | 5000 |
| **Webcam Set Auto Focus**, **Webcam Set Auto White Balance**, **Webcam Set Auto Exposure** | Lets the camera choose by itself, or not. **Mode**: Enabled, Disabled or Toggle. | Toggle |
| **Webcam Set Anti Flicker** | Stops room lamps from flickering on camera: **Off**, **50 Hz**, **60 Hz** or **Auto**. In Europe and most of Asia and Africa pick **50 Hz**. | 60 Hz |
| **Webcam Get Settings** | Reads a webcam's settings into variables for later steps. | |

The number steps have **Add to current value** (unticked by default): tick it to go up or down by an amount, like `-10`.

Each step has a **Webcam** box: a webcam's name, its path (like `/dev/video0`) or its ID (like `usb-0000:00:14.0-1`),
several with commas, or **All**. Empty means the first webcam Cuebot found.

Every **Set** step puts the new value of the first webcam it changed in `%webcamValue%`.

**Webcam Get Settings** reads one webcam (with **All**, only the first one). It gives `%deviceName%`, `%deviceId%`,
`%devicePath%`, `%brightness%`, `%contrast%`, `%saturation%`, `%sharpness%`, `%focus%`, `%pan%`, `%tilt%`,
`%whiteBalance%`, `%zoomValue%`, `%zoomPercent%`, `%maximumZoom%`, `%autoFocus%`, `%autoWhiteBalance%`,
`%autoExposure%`, `%shutterSpeed%`, `%antiFlicker%`, `%mirrored%` and `%flipped%` (only the ones your webcam has).

Full details: [Elgato Camera Hub sub-actions](../../reference/sub-actions/elgato-camera-hub.md).

### Triggers (when this happens)

In an action, click **+ Add trigger** and search for **Elgato Camera Hub**. Cuebot checks your webcams about every 2
seconds, so it also notices changes made in other programs (like `v4l2-ctl` or guvcview), a moment later. Each webcam
trigger has a **Webcams** box: leave it empty for any webcam, or type names with commas between them.

| Trigger | Runs when | Variables |
| --- | --- | --- |
| **Webcam Brightness Changed**, **Webcam Contrast Changed**, **Webcam Saturation Changed**, **Webcam Sharpness Changed**, **Webcam Focus Changed**, **Webcam Pan Changed**, **Webcam Tilt Changed** | That setting changes. | The new and the old value, like `%brightness%` and `%oldBrightness%` (`%focus%`/`%oldFocus%` and so on). |
| **Webcam Zoom Changed** | The zoom changes. | `%zoomValue%`, `%zoomPercent%`, `%oldZoomValue%`, `%oldZoomPercent%`, `%maximumZoom%` |
| **Webcam White Balance Changed** / **Webcam Shutter Speed Changed** | You change it by hand. | `%whiteBalance%`, `%oldWhiteBalance%`; `%shutterSpeed%` (like `1/60`), `%oldShutterSpeed%`, `%exposure%`, `%oldExposure%` |
| **Webcam Live White Balance Changed** / **Webcam Live Shutter Speed Changed** | The camera changes it by itself, because an automatic mode is on. | As above |
| **Webcam Auto Focus Enabled** / **Disabled**, **Webcam Auto White Balance Enabled** / **Disabled**, **Webcam Auto Exposure Enabled** / **Disabled** | An automatic mode is turned on or off. | `%autoFocus%`, `%autoWhiteBalance%` or `%autoExposure%` |
| **Webcam Anti Flicker Changed** | The anti-flicker setting changes. | `%antiFlicker%`, `%oldAntiFlicker%` |
| **Webcam Mirrored**, **Webcam Flipped**, **Webcam Device Orientation Changed** | Mirroring or flipping is switched **on or off** (in another program: Cuebot has no step to do it). | `%mirrored%`, `%flipped%` (true or false), to tell which |
| **Webcam Connected** / **Webcam Disconnected** | You plug a webcam in, or out. | |
| **Connected** / **Disconnected** | Cuebot starts or stops watching your webcams (you click **Start** or **Stop**). | |

Every webcam trigger also gives you `%deviceName%`, `%deviceId%` and `%devicePath%`.

Full details: [Elgato Camera Hub triggers](../../reference/triggers/elgato-camera-hub.md).

Scripts can use `elgato.cameraHub.set`, `elgato.cameraHub.webcams` and the other functions in
[Elgato script functions](../../reference/script-functions/elgato.md).

## Examples

**Zoom in on a big tip.** Make an action called *Close-up*. Add a tip trigger, for example **Ko-fi > Donation**. Add
these sub-actions: **Webcam Set Zoom** with **Zoom (100-400 %)** `200`; **Delay** with **Milliseconds** `10000`;
**Webcam Set Zoom** with **Zoom (100-400 %)** `100`.

**Warmer picture in the evening.** Make an action called *Evening look*. Add **Webcam Set Auto White Balance** with
**Mode** `Disabled`, then **Webcam Set White Balance** with `3500`. Run it from a [deck button](decks.md) or a
[timer](../actions/timers.md).

**Tell chat when the camera was unplugged.** Make an action with the trigger **Webcam Disconnected** and the
sub-action **Send chat message (any platform)** with `Oops, %deviceName% fell off. Back in a moment!`.

## What is not possible (yet)

- **Windows and macOS:** the **Camera Hub (webcams)** card shows **Not available on this system: …** and, under it,
  **The Camera Hub app is running on this PC, but it has no public control API.** (or **…is not running on this
  PC.**). Nothing else works there for now.
- **Prompter and EpocCam:** they live inside Elgato's apps (Prompter is now in Elgato Studio), so they cannot be
  controlled.
- **Settings that are not standard webcam controls:** ISO, HDR (dynamic range), noise reduction, white balance tint and
  similar Facecam extras.
- **Elgato Studio:** the **Elgato Studio** card only says **Elgato Studio is running on this PC.** or **…is not
  running on this PC.** Recording, preview, snapshot and Prompter triggers and sub-actions are not available.

![The Elgato Studio card](../../assets/screens/card-elgato-studio.png)

## Something wrong?

| You see | What to do |
| --- | --- |
| **Not available on this system: …** | You are on Windows or macOS. Webcam control only works on Linux. |
| **No webcam found (V4L2); checking again** | Cuebot sees no webcam. Plug it in; Cuebot looks again every 2 seconds by itself, so you do not need to click **Start** again. Check **Only webcams named**: if it holds a word, only webcams with that word in their name count. Still nothing? Your user may not be allowed to use the camera: see the next row. |
| **Found /dev/video\* but may not open them: add your user to the 'video' group and log in again.** | Your user may not use the camera. Add it to the `video` group (`sudo usermod -aG video $USER`), then log out and in again. |
| **No webcam found.** | A step ran while no webcam is there. Plug the webcam in. |
| **Camera Hub (webcam control) is not started.** | A step ran before you started webcam control. Click **Start** on the card, or tick **Start on startup**. |
| **Cannot open /dev/video0 (… is the user in the 'video' group?)** | The camera was found, but now Cuebot may not use it. Add your user to the `video` group as above, or check that no other program took the camera for itself. |
| **Setting … failed (… is an automatic mode on?)** | The camera ignores manual focus, white balance or shutter while its automatic mode is on. Add **Webcam Set Auto Focus** (or **Auto White Balance**, **Auto Exposure**) with **Mode** `Disabled` first. |
| **… has no … control.** | That webcam does not have this setting (for example no zoom). Use another step, or another webcam. |
| **No webcam matches '…'.** | The **Webcam** box in a step has a name no webcam has. Use the name shown on the card, or leave it empty. |

!!! warning "Not tried yet"
    Webcam controls have only been checked by Cuebot's own tests, with a pretend webcam. Nobody has tried a real
    webcam yet. Spotting the Camera Hub app was tried on Windows, spotting Elgato Studio was not (the name Elgato
    Studio 2.0 runs under was not checked). Please try it before you rely on it on stream. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

On Linux, Cuebot uses **V4L2**, Linux's own way of talking to video devices (the same one `v4l2-ctl` uses). It reads
and sets the webcam's standard controls every 2 seconds and turns differences into triggers. On Windows and macOS it
only checks whether a program called Elgato Studio or Camera Hub is running. Settings are stored in `elgato.json` in
Cuebot's data folder, next to the [Elgato lights](elgato-lights.md).
