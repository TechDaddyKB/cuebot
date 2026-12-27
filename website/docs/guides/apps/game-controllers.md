# Game controllers

Your game controller can be a set of extra hotkeys. Cuebot hears its buttons, sticks, triggers and D-pad, even while
another window (like your game) is in front, and starts your actions. It can also make the controller rumble and
change its light. For example: hold both bumpers to start a clip, or make your controller buzz when someone follows.

!!! tip "Where to find it"
    **Buttons** (left rail) › **MIDI & Controllers** › **Game controllers** (listed under
    **MIDI & Controllers** on the left). The cards are **Status**, **Learn an input** and **Connected controllers**. Or press
    ++ctrl+k++ and type "game controllers".

![Buttons > MIDI & Controllers > Game controllers with Status, Learn an input and Connected controllers](../../assets/shots/devices/buttons-midi-controllers-game-controllers.png)

It works with **Xbox**, **PlayStation** (DualShock 4, DualSense), **Switch Pro** and **Joy-Con**, and normal USB or
Bluetooth joysticks, including flight sticks, wheels and button boxes.

## What you need

- A game controller, plugged in by USB or paired over Bluetooth.
- **Windows or Linux.** Nothing to install on Windows.
- **macOS: not tried.** The controller library Cuebot uses (SDL3) comes with the Mac version too, so the page and the
  triggers are there, but nobody has tried them on a Mac yet. It may not start, or only half work.
- **Linux, PlayStation and Switch controllers:** the buttons work as they are, but rumble and the lights need one extra
  package that gives your user access to them. These are **udev rules**: small files that tell Linux which devices
  your user may use.
    - Debian, Fedora: `steam-devices`.
    - Ubuntu: `steam-devices`, from the **multiverse** software source (turn that on first in **Software & Updates**).
    - Arch: `steam-devices` from the **multilib** repository, or `game-devices-udev` from the AUR.

    Unplug the controller and plug it in again afterwards. The Flatpak version of Cuebot already has device access; it
    still needs this package on your system for rumble and lights.
- No account and no other program. Cuebot talks to the controller itself.

## Set it up

1. Plug in or pair your controller.
2. In Cuebot click **Buttons** on the left edge, then **MIDI & Controllers**, then **Game controllers** in the list under it.
3. Open the **Connected controllers** card: your controller is listed with its number (`#1` is the first), its name and
   kind, its battery, and the buttons and sticks you press, live.
4. Open the **Learn an input** card and click **Learn** (the button turns into **Cancel** while it waits), then press a
   button, or move a stick or trigger past half way, or push the D-pad. Cuebot shows which trigger and settings match
   it. You do not need to remember button names. It waits 30 seconds; after that it says **Nothing was pressed within
   30 seconds.**

![The Connected controllers card](../../assets/screens/card-connected-controllers.png)

![The Learn an input card](../../assets/screens/card-learn-an-input.png)

**How you know it worked:** the **Status** card says how many controllers it sees, like **1 controller: #1 DualSense
Wireless Controller**, and the buttons light up in **Connected controllers** when you press them.

## What Cuebot can do

### Triggers (when this happens)

In an action, click **+ Add trigger** and search for **Game Controller**. Every trigger has a **Controller** box. Leave it
empty for any controller, or type one or more of these, separated by commas: its number like `#1`, part of its name
like `DualSense`, its kind like `PS5`, `Xbox One` or `Joystick`, or its GUID (a long ID; the **Connected controllers**
card shows the controllers you have).

| Trigger | Runs when | Settings (default) |
| --- | --- | --- |
| **Controller Button** | You press or release a button. | **Button** (`Any`, or names separated by commas); **When**: Pressed, Released or Both (Pressed). |
| **Controller Button Combo** | You hold several buttons together, like both bumpers. Runs once, when the last one goes down. | **Buttons** joined with `+` (`LeftShoulder+RightShoulder`); **No other buttons held** (unticked). |
| **Controller stick or trigger** | A stick or trigger is pushed far enough (or moves at all). | **Axis** (`Any`); **Direction**: Either, Positive or Negative (Either); **Threshold (%)** (50); **Fire** (Enter). |
| **Controller D-pad** | You press the D-pad. | **Hat** (`Any`; `Hat1` is a gamepad's D-pad); **Direction**: Any, Up, Down, Left, Right, UpLeft, UpRight, DownLeft, DownRight, or Centered when you let go (Any). |
| **Controller Connected** / **Controller Disconnected** | A controller is plugged in or switched on, or goes away. | Only **Controller**. |

**Button names are positions,** so they work on every controller: **South**, **East**, **West** and **North** are the
bottom, right, left and top face buttons. South is **A** on Xbox and **Cross** on PlayStation. The names printed on
your controller (`A`, `Cross`, `Options`, `Plus`…) and short names like `LB`, `RB`, `L3` and `Select` work too.
Joysticks without a gamepad layout use `Button1`, `Button2` and so on. `%buttonLabel%` gives the name printed on your
controller, like `Cross`.

**Axis names:** `LeftX`, `LeftY`, `RightX`, `RightY`, `LeftTrigger`, `RightTrigger` (`LT`, `RT`, `L2`, `R2` work
too). Joysticks use `Axis1`, `Axis2` and so on. **Y is positive when you push the stick down**, so "stick up" is
**Direction** `Negative` on `LeftY`.

**Fire** on the stick trigger: **Enter** runs once when the stick passes the threshold, **Exit** once when it comes
back, **While beyond** keeps running while it stays past it, and **Any movement** runs on every move (threshold and
direction are ignored then).

Variables the triggers give your action:

| Variable | What it holds |
| --- | --- |
| `%controllerName%`, `%controllerIndex%`, `%controllerType%` | The controller's name, its number (1 for `#1`) and its kind. |
| `%batteryPercent%`, `%batteryState%` | Its battery level and state. |
| `%controllerCanRumble%`, `%controllerHasLed%` | Whether it can rumble, and whether it has a colour light. |
| `%button%`, `%buttonLabel%`, `%pressed%`, `%buttonState%` | Buttons: the position name, the printed name, `True`/`False`, and `Pressed`/`Released`. |
| `%holdDurationMs%` | How long a button was held, in milliseconds (on release). |
| `%heldButtons%`, `%heldButtonCount%` | The buttons held right now, and how many. |
| `%axis%`, `%axisValue%`, `%axisPercent%`, `%axisDirection%` | Sticks and triggers: which one, its position from -1 to 1, the same from -100 to 100, and the direction. |
| `%hat%`, `%hatDirection%`, `%isDPad%` | D-pad: which hat, the direction, and whether it is a gamepad's D-pad. |
| `%controllerCount%` | How many controllers are connected (on Connected and Disconnected). |

Full details: [Game Controller triggers](../../reference/triggers/game-controller.md).

### Sub-actions (do this)

In an action, click **+ Add step** and search for **Game Controller**. Most have a **Controller** box like the
triggers; here `Any` (the default) means every connected controller.

| Sub-action | What it does | Settings (default) |
| --- | --- | --- |
| **Rumble** | Makes the controller vibrate. | **Low-frequency motor (%)** (the big, heavy motor; 50), **High-frequency motor (%)** (the small, buzzy motor; 50), **Duration (ms)** (500, at most 60000). Set **Duration (ms)** to `0` to stop rumbling. |
| **Set LED Colour** | Changes the colour of the light, on controllers that have one (like PS4 and PS5 pads). | **Colour** (`#0080FF`); also `#RGB`, `RRGGBB` or `0,128,255`. |
| **Get Controller State** | Reads held buttons, stick positions and battery into variables for later steps. | **Controller** (`#1`). With several matches, only the first is read. |
| **Get Controllers** | Reads the list of connected controllers into variables. | None. |

**Rumble** and **Set LED Colour** put how many controllers they reached in `%controllersAffected%`.

**Get Controllers** gives `%controllerCount%`, `%controllerNames%` and, for each controller, `%controller0Name%`,
`%controller0Index%`, `%controller0Type%`, `%controller0Guid%`, then `%controller1Name%` and so on. Careful: these
count from **0**, while the controllers are numbered from **#1**. So `%controller0Name%` is the name of controller
`#1` (and `%controller0Index%` is `1`).

Full details: [Game Controller sub-actions](../../reference/sub-actions/game-controller.md).

### Use it from a script

Scripts can use `controllers.rumble`, `controllers.setLed`, `controllers.list`, `controllers.get`,
`controllers.learn`, `controllers.status` and `controllers.reloadMappings`. See
[Controller script functions](../../reference/script-functions/controllers.md).

## Examples

**Secret combo.** Make an action called *Clip it*. Add the trigger **Controller Button Combo** with **Buttons**
`LeftShoulder+RightShoulder` and tick **No other buttons held**. Add your clip or replay step.

**Buzz on a new follower.** Make an action with the trigger **Twitch > Follow**. Add **Rumble** with both motors `60`
and **Duration (ms)** `400`.

**Light shows the scene.** In the action that switches to your BRB scene, add **Set LED Colour** with `#FF0000`; in
the one that switches back, `#00FF00`.

**Long press.** Make an action with **Controller Button**, **Button** `North`, **When** `Released`. Add an **If** step:
**Value** `%holdDurationMs%`, **Operator** `greater than`, **Compare to** `1000`. Put the long-press steps under
**True** and the short-press steps under **False**.

## Every setting (the Status card)

Most people never change these. They are in the **Status** card at the top of the page.

![The Status card with Watch controllers, deadzones and the mappings file](../../assets/screens/card-status.png)

| Setting | What it does | Default |
| --- | --- | --- |
| **Watch controllers** | **Automatic**: Cuebot only listens while an action uses a controller trigger, this page is open, or a sub-action or script used a controller in the last 5 minutes. **Always**: it listens from startup. **Off**: it never listens. | Automatic |
| **Stick deadzone (%)** | How far you must push a stick before Cuebot notices (0 to 95). Raise it if a stick drifts on its own. | 15 |
| **Trigger deadzone (%)** | The same for the shoulder triggers (0 to 95). | 5 |
| **Axis events at most every (ms)** | Stick and trigger movement is reported at most this often (0 to 5000), so actions do not run hundreds of times. | 50 |
| **ignoring changes under … %** | Tiny movements smaller than this are ignored (0.1 to 50). | 2.0 |
| **Mappings file** | Optional. A community file (`gamecontrollerdb.txt`) that names the buttons of unusual controllers. Type a path, or a file name in Cuebot's data folder. Empty: Cuebot uses `gamecontrollerdb.txt` (or `gamecontroller.txt`) from its data folder when one is there. Click **Reload** after changing it. | Empty |
| **Report the D-pad as Hat1 too** | The D-pad is also reported as a "hat", so one D-pad trigger works for both gamepads and joysticks. | Ticked |
| **Include joysticks without a gamepad mapping** | Also listen to flight sticks, wheels and button boxes. | Ticked |

**Retry** only shows when the controller part could not start.

## Something wrong?

| You see | What to do |
| --- | --- |
| **Idle: no enabled action uses a controller trigger** | Normal with **Watch controllers** on **Automatic**: Cuebot listens as soon as an action uses a controller trigger, or while this page is open. |
| **Turned off in the controller settings** | **Watch controllers** is **Off**. Set it to **Automatic**. |
| **Controller input is turned off (Buttons > MIDI & Controllers > Game controllers → Watch controllers).** | A step or script tried to use a controller while **Watch controllers** is **Off**. Set it to **Automatic** or **Always**. |
| **Starting controller input...** | Wait a moment. |
| **No controllers connected** | Plug the controller in or pair it. On Linux, check another program (like Steam) sees it. |
| **Controller input is unavailable: …** | The controller part could not start. Click **Retry**. If it keeps failing, use **Settings > Support** to report it, with the message. |
| **…the SDL3 library was not found (libSDL3.so next to Cuebot, or the system package sdl3 / libsdl3-0)** (Linux) | The controller library is missing. Install your distribution's `sdl3` or `libsdl3-0` package, or reinstall Cuebot. On Windows the message names `SDL3.dll`, on a Mac `libSDL3.dylib`: reinstall Cuebot. |
| A stick runs actions on its own | Raise **Stick deadzone (%)**. |
| Rumble or the light does nothing (Linux, PlayStation or Switch) | Install the udev package (see [What you need](#what-you-need)), then plug the controller in again. |
| A controller has odd button names | Put the community `gamecontrollerdb.txt` from [SDL_GameControllerDB](https://github.com/mdqinc/SDL_GameControllerDB) in Cuebot's data folder (or type its path in **Mappings file**) and click **Reload**. |

!!! warning "Partly checked"
    Cuebot's controller part starts on Windows and Linux, but nobody has pressed a real controller yet, and nobody has
    tried it on a Mac. Please try it before you rely on it on stream. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot uses **SDL3**, the same free library many games use for controllers, which comes with Cuebot. It reads the
controller in the background, without a window, so it never stops your screen saver. On Linux it reads controllers
through the normal input devices, plus the `hidraw` devices for PlayStation and Switch extras (that is why those need
the udev rules). Settings are stored in `controllers.json` in Cuebot's data folder (see
[Where Cuebot keeps your things](../help/your-data.md#where-cuebot-keeps-your-things)).
