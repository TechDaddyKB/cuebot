# veadotube

veadotube mini and veadotube are PNGTuber apps: your avatar is a set of pictures (states) that change when you talk.
Cuebot can change your avatar state (also for a few seconds, or to a random one), turn push-to-talk on or off, and set
number nodes in the full veadotube. It also starts actions when the state, push-to-talk or a number changes. For
example: someone raids, and your avatar shows its *surprised* state for 5 seconds.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › **VTuber apps** (in the list on the
    left) › card **veadotube (mini or full)**. Or press ++ctrl+k++ and type "veadotube".

![Connect > OBS & Stream Apps > VTuber apps with every card folded; veadotube (mini or full) is the first card](../../../assets/shots/start/cards-folded.png)

!!! warning "Partly untested"
    Everything with veadotube mini was tried with the real app. The full veadotube was not tried yet: its **number
    nodes** (**Set number node**, **Get number node**, **Number node changed**) and nodes you exposed yourself were only
    checked by Cuebot's own tests, because veadotube mini has none of them. See
    [What's experimental](../../help/experimental.md).

**What you need:** veadotube mini or veadotube, on Windows, macOS or Linux (the same as Cuebot). Cuebot uses
veadotube's official, documented [WebSocket API](https://veado.tube/docs/tech/api); no password, no account.

## Set it up

![The veadotube card: Which veadotube, Connect automatically on startup, Keep looking when veadotube closes, Connect, Disconnect, Which are open? and Toggle push-to-talk](../../../assets/shots/vtuber/card-stream-apps-veadotube-mini-or-full.png)

1. Open veadotube mini (or veadotube). Check that its WebSocket server is on: in veadotube mini it is in the program
   settings ("websocket server activated"); in veadotube it is the **websocket server** panel.
2. For push-to-talk from Cuebot: in veadotube mini click the microphone, and in the push-to-talk part tick **use
   websocket**.
3. In Cuebot open the **veadotube (mini or full)** card and press **Connect**. Your avatar states appear in a list with
   their pictures.
4. Press **Show** next to a state to test it.
5. Tick **Connect automatically on startup**, so you never have to press **Connect** again.
6. In an action, add **veadotube** › **Change avatar state** and type the state's name, or **Push-to-talk on/off**.

Cuebot reads veadotube's address by itself (veadotube writes it into a small file in your user folder, `.veadotube`), so
there is nothing to type in.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Which veadotube** | Leave it empty for the first veadotube that is open. If you run more than one, type its name, like `veadotube mini`. | Empty |
| **Connect automatically on startup** | Connects as soon as Cuebot starts. | Off |
| **Keep looking when veadotube closes (or is not open yet)** | Tries again by itself, so you can open veadotube before or after Cuebot. | On |
| **Connect** / **Disconnect** | Connects now, or closes the connection. | |
| **Which are open?** | Lists the veadotube programs open on this computer right now. | |
| **Toggle push-to-talk** | Turns push-to-talk on or off, as a test. Only works while connected. | |
| State list › **Show** | Shows that state now, as a test. | |

The settings are kept in Cuebot's `streamapps.json` file.

## How to change the state

**Change avatar state** has a **How** list with six choices:

| How | What it does |
| --- | --- |
| **Switch to this state** | Just shows it. |
| **Show on top (remember the one before)** | Shows it, but remembers the state before, so a later "Take this state off" goes back. |
| **Take this state off (go back)** | Goes back to the state before "Show on top". |
| **Show on top, or take off if it is already on** | Like a light switch: shows it on top, or takes it off when it is already on, also when another state is on top of it. |
| **Switch to a random state (from the list, or any)** | Leave **State** empty for any state, or type a few names separated by commas. It never picks the state already showing (unless it is the only one). |
| **Forget the states below** | Keeps showing the state on top and forgets the ones it remembered, so "Take this state off" has nothing to go back to. In full veadotube, an avatar that may have no state shows none. To go back to your normal look, use **Switch to this state**. |

That is handy for a short reaction: show *surprised* on top, wait 5 seconds, take it off.

**Only for a while.** **For (seconds)** puts things back by themselves: a state shown on top is taken off again, a
switched state goes back to the one before, push-to-talk is set back. One step instead of three: *surprised* on top for
5 seconds. Changing the same state again before the time is up starts the time over.

**More than one veadotube.** Every step has **Which veadotube**. Leave it empty for the one Cuebot is connected to; type
another one's name (like `veadotube mini`) to control it too, for example your own mini and a collab partner's mini on
the same computer. Triggers only come from the connected one.
Do two have the same name, like two minis? Cuebot then takes the connected one, or the
one opened first, and says so in the log. Type the address
instead: **Which are open?** shows it, like `127.0.0.1:40657`. It changes each time that veadotube starts.

**veadotube on another computer.** You can type an address and port like `192.168.1.20:2424` into **Which veadotube**.
veadotube's documentation only shows the same computer, so you must set veadotube's server address so other computers
can reach it. This was not tried.

## Full veadotube nodes

In full veadotube you expose nodes yourself in the scene editor (**Websocket** nodes). **Set number node** sets a number
node (or adds to it, with **Add to the current number instead**). Give **Lowest value** and **Highest value** together
to set its range; left empty, the range it has stays. **Get number node** reads one, the trigger **Number node changed**
runs when one changes, and **Reset node** clears an on/off or number node back to no value.

## Triggers and variables

| Trigger | Runs when | Gives |
| --- | --- | --- |
| **Connected** | Cuebot connects to veadotube. | `%veadotube.instance%` |
| **Disconnected** | The connection drops, for example because you closed veadotube. | `%veadotube.instance%`, `%reason%` |
| **Avatar state changed** | The state changes, also when you click it in veadotube yourself. Set **States** to only some. | `%state%`, `%previousState%`, `%stateId%` |
| **Push-to-talk (on/off node) changed** | Push-to-talk (or another on/off node in full veadotube) turns on or off. **Turned**: Any, On or Off. | `%state%`, `%value%`, `%nodeName%` |
| **Number node changed** | A number node in full veadotube changes. | `%value%`, `%previousValue%`, `%min%`, `%max%` |

Steps that give variables: **Change avatar state** gives `%veadotube.state%`, **Push-to-talk on/off** gives
`%veadotube.value%`. **Get avatar state** gives `%veadotube.state%`, `%veadotube.states%` (all of them),
`%veadotube.stateCount%`, `%veadotube.pushToTalk%` and `%veadotube.stateImage%`, the picture of the state showing now,
which an overlay can show. **Get number node** gives `%veadotube.number%`, `%veadotube.numberMin%` and
`%veadotube.numberMax%`.

Full details: [veadotube triggers](../../../reference/triggers/veadotube.md),
[veadotube sub-actions](../../../reference/sub-actions/veadotube.md),
[veadotube script functions](../../../reference/script-functions/veadotube.md).

## Something wrong?

- **Connect does nothing:** open veadotube first and check its WebSocket server is on. Press **Which are open?** to see
  whether Cuebot sees it at all.
- **Push-to-talk does nothing:** tick **use websocket** in veadotube mini's push-to-talk settings.
- **A state does not change:** type the state's name exactly as in veadotube. The name box suggests them while
  connected.
- **"Give both the lowest and the highest value, or neither."**: **Set number node** needs both range boxes, or none.
