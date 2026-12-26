# Buttons and controllers

Buttons are the quickest way to run an action on stream: press one, and the action runs. Cuebot can use many kinds of
buttons: a Stream Deck, buttons in a web page on your phone, music gear with pads and knobs, a game controller, keys on
your keyboard, and even your voice. Pick the one you have below to read how to set it up.

!!! tip "Where to find it"
    Most of them are in the **Input** section: click **Input** on the left edge (the list next to it then says
    **Decks & Input**). It has **Decks**, **Stream Deck** and **Input**. The **Input** page has **MIDI** and **Game
    controllers** listed under it. Keyboard shortcuts are under **Buttons** › **Hotkeys**, and your voice under
    **Audio** › **Voice Control**. Or press ++ctrl+k++ and type the name.

![The Decks & Input section: Decks, Stream Deck, and Input with MIDI and Game controllers under it](../../assets/shots/devices/input-input-game-controllers.png)

| Thing | What it does | Where in Cuebot | Works on | Guide |
| --- | --- | --- | --- | --- |
| **Stream Deck** | Elgato's button boxes: each key runs an action and can show a picture or text. | **Buttons** › **Stream Deck** | Windows and macOS with Elgato's Stream Deck app; Linux and macOS without it (direct USB) | [Stream Deck](stream-deck.md) |
| **StreamController** | A Stream Deck app for Linux, with a Cuebot plugin, so your Cuebot keys sit next to your other plugins. | **Buttons** › **Stream Deck** | Linux | [StreamController](streamcontroller.md) |
| **Decks** (buttons in a browser) | Your own button pages, on a phone, tablet or second screen. | **Buttons** › **Phone & Web Decks** | Any device with a web browser | [Decks](decks.md) |
| **MIDI devices** (pads, keyboards, knob and fader boxes) | Pads and knobs start the **MIDI Message** trigger; **Learn** fills in the details for you. Actions can send MIDI back, for example to light a pad. | **Buttons** › **MIDI & Controllers** › **MIDI** | Windows, Linux and macOS | [MIDI](midi.md) |
| **Game controllers** (Xbox, PlayStation, Switch Pro, Joy-Con, joysticks) | Buttons, button combos, sticks and the D-pad become triggers. Rumble and lights on pads that have them. | **Buttons** › **MIDI & Controllers** › **Game controllers** | Windows and Linux (on a Mac it has not been tried) | [Game controllers](game-controllers.md) |
| **Keyboard shortcuts** | A key or key combination runs an action, even while another window is in front. | **Buttons** › **Hotkeys** | See its guide | [Hotkeys](../actions/hotkeys.md) |
| **Your voice** | Say "Hey Cuebot" and ask, or say a phrase and an action runs. | **Audio** › **Voice Control** | See its guide | [Voice control](../sound/voice-control.md) |

A GoXLR's buttons can be hotkeys too: see [GoXLR](goxlr.md).

!!! warning "Partly checked"
    **MIDI:** sending MIDI was tried on Windows and Linux. On a Mac, only an automated test with Cuebot's own pretend
    MIDI ports ran. Pressing keys on a real MIDI controller was not tried yet. **Game controllers:** Cuebot's
    controller part starts on Windows and Linux, but nobody has pressed a real controller yet. See
    [What's experimental](../help/experimental.md).

**On Linux**, PlayStation and Switch pads need extra permission for rumble and lights: install your distribution's
`steam-devices` package (on Arch it is in the **multilib** repository) or `game-devices-udev` (Arch, from the AUR).
See [Game controllers](game-controllers.md#what-you-need).
