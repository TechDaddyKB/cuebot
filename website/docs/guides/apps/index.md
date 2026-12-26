# Stream apps and devices

Cuebot can work with the other programs and gadgets on your desk: OBS, your Stream Deck, your VTuber app, lights,
mixers and controllers. Each connection gives you two things:

- **triggers**: the app or device can *start* your actions (a button press, a scene change);
- **sub-actions**: your actions can *control* the app or device (switch a scene, change a light).

Nothing connects by itself until you set it up, and most pages have a box to connect automatically next time.

!!! tip "Where to find it"
    These live in two places in the app:

    - **Connect** (left rail) › **OBS & Stream Apps**: OBS, Streamlabs Desktop, Meld, PolyPop, T.I.T.S., Lumia Stream, OBSBOT,
      mtion, VTuber apps and StreamFog. Each app is a sub-page in the list under **OBS & Stream Apps**.
    - **Buttons** (left rail) › **Phone & Web Decks**, **Stream Deck** and **MIDI & Controllers** (MIDI and game controllers).

    Or press ++ctrl+k++ and type the page or card name, like "stream apps" or "stream deck".

![The Stream apps page: the list on the left shows OBS & Streamlabs Desktop, Meld & PolyPop, T.I.T.S., Lumia Stream, OBSBOT, mtion, VTuber apps and StreamFog](../../assets/shots/apps/apps-stream-apps-obs-streamlabs-desktop.png)

## What's in here

**On Connect › OBS & Stream Apps**

- [OBS Studio](obs.md): connect OBS, switch scenes and react to stream events.
- [Other stream apps](other-stream-apps.md): an overview of the rest.
  - [Streamlabs Desktop](streamlabs-desktop.md), [Meld Studio](meld-studio.md), [PolyPop](polypop.md),
    [T.I.T.S.](tits.md), [Lumia Stream](lumia-stream.md), [OBSBOT cameras](obsbot.md), [mtion studio](mtion-studio.md)
    and [StreamFog](streamfog.md).
- [VTuber apps](vtuber/index.md): make your avatar react, in veadotube, VNyan, VRChat, Warudo and others.

**On Input**

- [Stream Deck](stream-deck.md): run actions from an Elgato Stream Deck.
  - [StreamController](streamcontroller.md): Cuebot keys in StreamController on Linux.
- [Decks](decks.md): buttons on your phone or tablet, in a web browser or the Cuebot phone app.
- [Controllers and MIDI](controllers.md): an overview of buttons, pads and knobs.
  - [MIDI](midi.md) and [Game controllers](game-controllers.md).

**On Connect › Apps & devices**

- [Lights, mixers and other apps](lights-and-mixers.md): an overview of the apps and devices on your desk.
  - [Elgato lights](elgato-lights.md), [Elgato cameras](elgato-cameras.md), [Wave Link](wave-link.md),
    [GoXLR](goxlr.md) and [Voicemod](voicemod.md).

## On Linux

- **Game controllers:** PlayStation and Switch pads need extra permission for rumble and lights. Install your
  distribution's `steam-devices` or `game-devices-udev` package.
- **Stream Deck:** the Elgato Stream Deck app does not run on Linux. You have three ways instead:
  - [StreamController](streamcontroller.md) with Cuebot's plugin;
  - [OpenDeck](stream-deck.md#on-linux-opendeck) with Cuebot's Stream Deck plugin;
  - Cuebot's own [direct USB](stream-deck.md#way-2-direct-usb) mode, which needs a
    [permission rule](stream-deck.md#linux-the-permission-rule).
