# VTube Studio

Cuebot can do almost everything a VTube Studio plugin can: press hotkeys, switch expressions and models, tint your
model, throw things at it, pin hats on it, change the visual effects, bounce the physics, and feed your own tracking
values in. It also starts actions when something happens in VTube Studio, like a click on your model's head. For
example: a viewer redeems "Bonk" and ten hammers fly at your model's face.

!!! note "Its card is not with the other VTuber apps"
    The other VTuber apps are on **Connect** › **OBS & Stream Apps** › **VTuber apps**. VTube Studio has its card on
    **Apps & devices** instead.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › **Apps & services** (in the list
    on the left) › card **VTube Studio**. Or press ++ctrl+k++ and type "vtube".

![The VTube Studio card connected to VTube Studio 1.35.10, with the current model and its hotkeys](../../../assets/shots/vtuber/connect-apps-devices-apps-services.png)

**What you need:** VTube Studio for Windows or macOS (from Steam). Cuebot itself can run on Windows, macOS or Linux;
with **Host** it can also reach VTube Studio on another computer. Cuebot uses VTube Studio's official, documented
[plugin API](https://github.com/DenchiSoft/VTubeStudio), the same one every VTube Studio plugin uses.

## Set it up

![The VTube Studio card: Host, Port, Connect automatically on startup, Connect, Disconnect, Forget plugin token, Current model and Hotkeys](../../../assets/shots/vtuber/card-apps-devices-vtube-studio.png)

1. In VTube Studio open the settings and switch on **Start API (allow plugins)**. Leave the port at 8001.
2. In Cuebot open the **VTube Studio** card (click its title).
3. Press **Connect**.
4. VTube Studio shows a popup with the Cuebot logo: click **Allow**. You have two minutes (that is Cuebot's wait, not
   VTube Studio's). Cuebot saves the pass it gets (a token), so you only do this once.
5. Tick **Connect automatically on startup** so Cuebot connects by itself every time it starts.
6. Under **Hotkeys** you now see your model's hotkeys. Press **Test** next to one to see what it does.

**How you know it worked:** under **Host** it says **Authorized (plugin token ••••)** with the last few characters of
the pass (before you click **Allow** it says "Not authorized yet"). The status line says **Connected to VTube Studio**
with its version, and **Current model** shows your model's name.

Do this before you go live: if the popup is denied or nobody clicks it, Cuebot stops asking until you press
**Connect** again.

Cuebot also listens for VTube Studio's network announcements (VTube Studio sends them every two seconds, even with the
API off), so it finds VTube Studio by itself on another port too, for example a second VTube Studio window (port 8002).
There is no switch for this on the card; Cuebot does it by itself. If you take Cuebot's access away in VTube Studio's
plugin list, Cuebot notices and shows the **Allow** popup again.

Some things need one more **Allow** in VTube Studio the first time: loading pictures (like a viewer's profile picture)
as items, and, on the VTube Studio beta, turning NDI output on or off. Cuebot asks when it first needs it; you can also
ask ahead of time with the step **Ask VTube Studio for a permission**.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer where VTube Studio runs. `localhost` is this computer. | `localhost` |
| **Port** | The door number VTube Studio listens on. Change it only if you changed it in VTube Studio. | 8001 |
| **Connect automatically on startup** | Cuebot connects by itself every time it starts. | Off |
| **Connect** / **Disconnect** | Connects now, or disconnects. Your settings stay. | |
| **Forget plugin token** | Throws away the saved pass. Next time you connect, VTube Studio asks you to **Allow** Cuebot again. | |
| **Current model** + model list + **Load model** | Shows the model VTube Studio shows; pick another one and press **Load model** to switch. | |
| **Refresh** | Asks VTube Studio again for the current model and its hotkeys. | |
| **Hotkeys** › **Test** | Presses that VTube Studio hotkey now, so you can see what it does. | |

The card's settings are kept in Cuebot's `integrations.json` file.

## Things that go back by themselves

Many steps have **Undo after (seconds)**: the change goes back after that time. This works for **Set expression
state**, **Load model**, **Change model (next, random, unload)**, **Move model**, **Color tint** and the visual effects
steps; **Load item** has **Unload after (seconds)** instead.

If the same thing is changed again before the time is up, the timer starts over, and it still goes back to how it was
before the first change. A change without a timer cancels the pending undo.

**Visual effects** go back to your own settings too, also the ones you set by hand in VTube Studio. **Turn visual
effects on or off** never touches the settings. Two cases cannot go back fully, and then Cuebot's log says so: when
VTube Studio does not tell Cuebot the settings (only on or off goes back), and when restricted effects were in use but
are not allowed in VTube Studio (only the other effects go back).

## Ideas

- **Hat for a channel point reward:** **Load item** with your hat, **Pin to the model** on **The middle of an ArtMesh**
  with your head ArtMesh, and **Unload after** 300 seconds.
- **Throw the chatter at the model (Twitch):** first add Twitch's **Get user info** step and leave **User** empty (that means the person who triggered the
  action).
  Then add **Throw items at the model** with **Or images** set to `%targetUserProfileImageUrl%`. (Kick's own "get user
  info" step fills the same variable.)
- **Bonk volley on a raid:** **Throw items at the model** with your item files, **How many** `%viewers%` (up to 50).
  **From** starts at **Random: left or right**. Pick **Random: any direction** so they come from every side, or **Top**
  to make them rain down. **Front** throws them from the camera: they start big and shrink onto the face.
- **Sub tint:** **Color tint** with your sub color, only the **ArtMesh groups** you set up in VTube Studio (like `Hair`),
  and **Undo after** 30 seconds. Or **Rainbow color tint** for 10 seconds.
- **Raid weather:** **Load visual effects preset** with your rain preset and **Undo after** 60 seconds.
- **Headpats:** trigger **Model clicked** with **Clicked ArtMeshes** set to your head ArtMeshes, then **Set expression
  state** `Happy` with **Undo after** 5 seconds.
- **Wind for gifted subs:** **Physics and wind boost** with **Wind** 80 for 10 seconds.
- **Heart rate on your model:** **Create custom parameter** `CuebotHeartRate` once, then on every heart rate update
  **Set parameter (keep it)** with `%heartRate%`. In VTube Studio, use `CuebotHeartRate` as the input of a parameter,
  like a blush or breathing speed. Cuebot creates the parameter again every time it connects.
- **Off camera:** triggers **Face tracking lost** and **Hand tracking lost** run when VTube Studio stops seeing you.
- **Sounds at an exact moment of an animation:** add an event in the Cubism Animator, then trigger **Model animation**
  on **Custom** with that event's text.

## Triggers and steps

VTube Studio has 22 triggers and 42 steps in Cuebot. The ones not named above include:

- **Triggers:** **Connected**, **Disconnected**, **Model loaded**, **Model unloaded**, **Hotkey triggered** (tick
  **Ignore hotkeys triggered by plugins** to skip the ones Cuebot or other plugins pressed), **Background changed**,
  **Item event**, **Item added**, **Item removed**, **Visual effects changed**, **Model moved**, **Expression toggled**,
  and **Any VTube Studio message (advanced)**.
- **Steps:** **Trigger hotkey**, **Remove all expressions**, **Reset all color tints**, **Move item**, **Put item
  between model layers**, **Item look and animation**, **Pick ArtMeshes in VTube Studio**, **Move model parts
  (advanced)**, and "Get" steps that read things into variables (current model, hotkeys, expressions, items,
  statistics, tracking status, scene lighting color, physics).

Two things to know about the item triggers:

- A picture of your own (a file or web address) gets a made-up name in VTube Studio, like `api_temp_item_….png`. So a
  trigger that only reacts to `star.png` does not run for your own `star.png` file. Leave **Item files** empty instead.
- **Item added** always says position 0, 0, also when the picture is placed somewhere else.

Every trigger's variables and every step's settings: [VTube Studio triggers](../../../reference/triggers/vtube-studio.md),
[VTube Studio sub-actions](../../../reference/sub-actions/vtube-studio.md). From a script:
[VTube Studio script functions](../../../reference/script-functions/vtubestudio.md).

## Good to know

- **Color tints** are kept by Cuebot and put back after a reconnect (VTube Studio clears a plugin's tints when it
  disconnects).
- Items Cuebot loads disappear when Cuebot disconnects, unless you untick **Unload when Cuebot disconnects**. **Unload
  item** has two boxes: **Unload every item Cuebot loaded** clears only Cuebot's items, **Unload every item in the
  scene** clears all of them.
- **Expression toggled** ignores the list of every expression VTube Studio sends when a model loads; untick **Ignore the
  list sent when a model loads** to react to it.
- **Expression toggled** only runs on the VTube Studio beta; on the normal version Cuebot's log says so.
- **Send VTube Studio request (advanced)** sends anything else in the
  [VTube Studio API](https://github.com/DenchiSoft/VTubeStudio).

## Something wrong?

- **The Allow popup never came, or was denied:** press **Connect** again and click **Allow** within two minutes. If it
  still does not come, press **Forget plugin token** and then **Connect**.
- **"The plugin request was denied in VTube Studio. Click Connect to ask again."**: somebody clicked **Deny**. Press
  **Connect** and click **Allow** this time.
- **Not connected, VTube Studio is open:** check that **Start API (allow plugins)** is on and the **Port** matches.
- **VTube Studio refuses a step:** Cuebot's error says what to do, for example closing a settings window in VTube Studio
  or using **add** mode when another plugin controls a parameter.
- **A picture does not load:** the first time, VTube Studio asks you to allow Cuebot to load pictures. Check that the
  variable really has an address in it (it is only filled after a step like **Get user info**).
