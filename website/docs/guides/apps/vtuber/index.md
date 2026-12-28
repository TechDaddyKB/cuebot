# VTuber apps

Cuebot can talk to the apps that move your avatar. A viewer redeems a reward, and your model changes outfit, throws a
prop, or shows a new face.

!!! note "Looking for VTube Studio?"
    VTube Studio's card is not on this page. It is on **Connect** › **Apps & devices** › **Apps & services**. See
    [VTube Studio](vtube-studio.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › **VTuber apps** (in the list on the
    left, under **OBS & Stream Apps**). Or press ++ctrl+k++ and type the app's name, like "vnyan".

![Connect > OBS & Stream Apps > VTuber apps with every card folded: veadotube, PNGTuber Remix, RahiTuber, VNyan, VRChat, Warudo, nizima LIVE, Animaze and VMC](../../../assets/shots/start/cards-folded.png)

## The basics

1. Open the VTuber app first.
2. In Cuebot open **Connect** › **OBS & Stream Apps** › **VTuber apps**. Every card starts folded to one line. Click the card's
   title to open it.
3. Press **Connect**. RahiTuber has **Check connection** instead, and VNyan needs no connecting at all: type a name and
   press **Send test**.
4. In an action, add a step from the app's group in the sub-action list, like **veadotube** › **Change avatar state**.

None of these apps needs a password. The settings of the cards on this page are kept in Cuebot's `streamapps.json` file.

The quickest way to a card is the jump box: press ++ctrl+k++ and type the app's name. It shows the card as
"Stream apps › VTuber apps › VNyan", and a click opens it.

![The Ctrl+K jump box with "vnyan" typed, showing OBS & Stream Apps › VTuber apps › VNyan](../../../assets/shots/vtuber/search-ctrl-k-vnyan.png)

The cards are called, from top to bottom: **veadotube (mini or full)**, **PNGTuber Remix**, **RahiTuber**, **VNyan**,
**VRChat (OSC)**, **Warudo**, **nizima LIVE**, **Animaze** and **VMC (VSeeFace, VMagicMirror and other 3D apps)**.

## How well tested

- Tried with the real apps: VTube Studio, veadotube mini, PNGTuber Remix, RahiTuber, Warudo, and VNyan's
  **Send to VNyan** step (API Message nodes).
- Not tried with the real app yet: the full veadotube's number nodes and its own nodes, VNyan messages sent to Cuebot,
  and VNyan parameters (OSC).
- Animaze was tried with the real app, except quickscenes, and nizima LIVE on Windows with one model.
- VRChat was only checked by Cuebot's own tests (the card says **Untested**). VMC is
  **Experimental**: a real try could not confirm it.

The full list is on [What's experimental](../../help/experimental.md).

## Which app does what

| App | Runs on | What Cuebot can do | What you switch on in the app |
| --- | --- | --- | --- |
| [**VTube Studio**](vtube-studio.md) | Windows, macOS | Hotkeys, expressions, models, tints, throwing things, pinning items, visual effects, physics, custom tracking values; most can undo themselves after some seconds. Starts actions on clicks, hotkeys, tracking, animations and more. | **Start API (allow plugins)**, then **Allow** the Cuebot popup. Its card is on **Connect** › **Apps & devices** › **Apps & services**. |
| [**veadotube mini** and **veadotube**](veadotube.md) | Windows, macOS, Linux | Change your avatar state, turn push-to-talk on or off, set number nodes (full veadotube). Starts actions when the state, push-to-talk or a number changes. | Its WebSocket server must be on. Cuebot finds veadotube by itself while it is open. |
| [**PNGTuber Remix**](pngtuber-remix.md) | Windows, Linux | Change your avatar state, show or hide sprites, shake, bounce, move or stretch them, press key binds, throw things at your avatar, load another model. Starts actions when your avatar state changes. | The **WebSocket** tab: tick **Auto-Start** and press **Start**. |
| [**RahiTuber**](rahituber.md) | Windows, Linux (beta) | Press your states, like their hotkeys: tap them, let go, or hold them for some seconds. | **Preferences** › **Integration** › **Control States via HTTP**. |
| [**VNyan**](vnyan.md) | Windows | Run your node graph (API Message and WebSocket nodes), set parameters. Starts actions when VNyan's Websocket Message node sends text. | Nothing for API Message nodes. **Settings** › **Misc**: **Start Receiver** for WebSocket nodes, the OSC port for parameters. |
| [**VRChat**](vrchat.md) | Windows (VRChat on PC) | Set avatar parameters, write in your chatbox, show the typing bubble. Starts actions when you change avatar or a parameter changes. | Turn on OSC in VRChat's Action Menu. |
| [**Warudo**](warudo.md) | Windows | Run blueprints, flip and read toggles, send text (also to On WebSocket Raw Message nodes). Starts actions when a toggle changes. | Add an **On Stream Deck Trigger**, **Toggle** or **Message** node to a blueprint. |
| [**nizima LIVE**](nizima-live.md) | Windows, macOS | Turn expressions on and off, play motions, press the model's hotkeys, show and hide items, swap models, switch effects. Starts actions when you select another model. | **Plugin Manager**: switch plug-ins on, then switch **Cuebot** on after the first Connect. |
| [**Animaze**](animaze.md) | Windows | Change avatar, background or quickscene, play emotes, special actions, poses and idles, turn the virtual camera on or off. | **Settings** › **Animaze API**: switch it on. |
| [**VSeeFace**, **VMagicMirror** and other 3D apps (VMC)](vmc.md) | Depends on the app (VSeeFace and VMagicMirror: Windows) | Show expressions like a smile or an angry face, for a few seconds or until you change them. | The app's **VMC receiver** (VMC is a shared language many 3D apps speak). |

"Runs on" is where the VTuber app itself runs; see each app's page. Cuebot runs on Windows, macOS and Linux and talks to
the app over your network connection, usually on the same computer.

These apps publish how other programs may control them, and Cuebot uses those official, documented ways. One
exception: Warudo's Stream Deck connection is only shown in Warudo's example code, not described in its documentation
(see [Warudo](warudo.md)). Each app's page says which way it uses and links the app's documentation.

## Something wrong?

- **Cannot find the card**: press ++ctrl+k++ and type the app's name. VTube Studio is on **Apps & devices**, not here.
- **"Not connected" and nothing happens on Connect**: open the app first and switch on the setting in the last column
  of the table above. Most cards have a **Keep trying…** box, so Cuebot connects by itself once the app is ready.
- **A step does nothing**: check the name you typed. Most apps care about capital letters (`Hat` is not `hat`).
