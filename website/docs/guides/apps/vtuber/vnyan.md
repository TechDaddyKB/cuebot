# VNyan

Cuebot can run your VNyan node graph, set VNyan parameters, and start Cuebot actions from VNyan. For example: a viewer
redeems "Wave" and your 3D avatar waves, or a prop hits your avatar in VNyan and Cuebot plays a sound.

!!! tip "Where to find it"
    **Apps** (left rail; the list then says **Integrations**) › **Stream apps** › **VTuber apps** (in the list on the
    left) › card **VNyan**. Or press ++ctrl+k++ and type "vnyan".

![Connect > OBS & Stream Apps > VTuber apps with every card folded; VNyan is the fourth card](../../../assets/shots/vtuber/cards-folded.png)

!!! warning "Partly untested"
    **Send to VNyan** (API Message nodes) was tried with a real VNyan. Two parts were not tried yet and were only
    checked by Cuebot's own tests: **messages from VNyan to Cuebot** (the **VNyan message** trigger), and **setting
    parameters over OSC** (**Set parameter**, **Set several parameters**, **Set avatar parameter (VRChat style)**). See
    [What's experimental](../../help/experimental.md).

**What you need:** [VNyan](https://suvidriel.itch.io/vnyan), which runs on **Windows**. Cuebot uses VNyan's official,
documented ways in: its API Message node, its WebSocket receiver and its OSC parameters (all described in the
[VNyan wiki](https://github.com/Suvidriel/VNyanDoc/wiki)). No password, no account.

![The VNyan card: Host, Port, Test name with Send test, WebSocket port, OSC port, Test command with Send, and Listen for VNyan on port](../../../assets/shots/vtuber/card-stream-apps-vnyan.png)

## Run a node graph (API Message)

Nothing needs switching on in VNyan for this. There is no **Connect** button: Cuebot sends each message on its own.

1. In VNyan's node graph, add an **API Message** node and type a name into it, for example `Wave`. Connect whatever
   should happen after it.
2. In Cuebot open the **VNyan** card, type `Wave` into **Test name** and press **Send test**. Your avatar should wave.
3. In an action, add the step **VNyan** › **Send to VNyan** and type the same name.
4. Optional: under **Values** add lines like `user=%user%`. The node passes them on; if you type a dictionary name into
   the node, VNyan also stores the values there for other nodes to read.

VNyan only says it got the message, not whether a node used it, so check that your node's name matches exactly
(capital letters matter). The card lists the names your actions use and warns when two differ only in capital letters.

**Chat messages in values.** Variables are filled in after Cuebot has read your lines, so a chat message with quotes,
`=` or line breaks stays inside its own value. That also works in the JSON form, for example
`{"msg":"%message%"}`.

**Numbers.** VNyan's dictionaries hold text, so Cuebot sends every value as text by default (`"100"`). If your graph
reads the node's **json** output and needs real numbers, set **Numbers** to **As numbers**: values written like `100`,
`-3` or `2.5` then go as numbers (`100`), while `007` or `1,5` stay text. Use a dot for decimals. Values you write as
a JSON object keep the type you gave them (`{"bits":100}` is a number, `{"bits":"100"}` text).

## WebSocket nodes (graphs made for Stream Deck, Streamer.bot or Mix It Up)

Many shared VNyan graphs start with a **WebSocket** node instead of an API Message node. They keep working:

1. In VNyan open **Settings** › **Misc** › **Websockets** and tick **Start Receiver**. Note the port.
2. Type that port into **WebSocket port** on Cuebot's VNyan card (VNyan's docs use 8000).
3. Type the node's **Command Text** into **Test command** and press **Send** to test it.
4. In an action, add **VNyan** › **Send WebSocket command** and type the node's **Command Text**, for example `Throw`.

**Value** must be a number, like `5`. It is sent after the command (`Throw 5`), and the node gives it on as **Value** and
`[message]`. VNyan's Value is a whole number, so decimals may be dropped. Text in **Value** is refused; put text into
the command instead.

Cuebot keeps this connection open after the first command and opens it again if VNyan was restarted.

## Set VNyan parameters

**VNyan** › **Set parameter** puts a value straight into a VNyan parameter, with no node needed. Pick the **Type**:

- **Number** (the default) sets `[name]`. The value must be a number, like `2.5` (a dot, not a comma).
- **Text** sets `<name>`. Use it for text, for example the latest donor's name on a text prop. With **Number**, a name
  like `CozyCass` fails with "Value must be a number".

**Set several parameters** sends many at once (one `name=value` per line). Its **Type** is **Number when it is one**
(numbers set `[name]`, everything else `<name>`) or **Text** (every value sets `<name>`). **Set avatar parameter
(VRChat style)** sends `/avatar/parameters/<name>` with a number, which VNyan also understands.

These steps use OSC (a simple way apps send values to each other). Look up the **OSC Receiver Port** under
**Settings** › **Misc** in VNyan and type it into **OSC port** on the VNyan card; the box is empty until you do. VNyan's
**Monitor** window shows the parameters arriving.

## Start Cuebot actions from VNyan

VNyan's **Websocket Message** node (an action node) sends text to a WebSocket address. Cuebot can listen for it, so a
prop hitting you, an avatar loading, a gesture or a VNyan hotkey can run Cuebot actions (a scene change, a sound, a
chat reply).

1. On the VNyan card tick **Listen for VNyan on port** (8070 unless you change it; change it before you tick the box).
   The card then shows "In VNyan, put ws://127.0.0.1:8070/ into the Websocket Message node."
2. In VNyan add a **Websocket Message** node where something should happen, put that address in, and type the text,
   for example `Hit 5` or `{"event":"Hit","user":"<lastHitter>"}`.
3. VNyan's wiki says this node needs VNyan's **WebSockets Receiver** on: tick **Settings** › **Misc** › **Websockets**
   › **Start Receiver** in VNyan too.
4. In Cuebot add the trigger **VNyan** › **VNyan message** to an action. Type `Hit` under **Commands** to react only to
   that one.

The action gets:

| Variable | What it holds |
| --- | --- |
| `%message%` | The whole text. |
| `%vnyanCommand%` | The first word. For JSON: the `command`, `event`, `action` or `name` key (the first one there). |
| `%vnyanValue%` | The rest of the text (a number when it is one). For JSON: the `value` key. |
| `%vnyanJson%` | `True` when the text was JSON, otherwise `False`. |
| `%user%` and so on | For JSON, every key becomes a variable of its own. |

Cuebot only listens on this computer.

Prefer a server you already have? A [custom WebSocket server](../../../reference/triggers/websocket.md) works too: point
the node at it and use its message trigger.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer where VNyan runs. `127.0.0.1` is this computer. | `127.0.0.1` |
| **Port** | VNyan's API port (for API Message nodes). Change it only if you changed it in VNyan. | 8069 |
| **Test name** + **Send test** | Sends this name to VNyan's API Message nodes now. | |
| **WebSocket port** | The port of VNyan's WebSocket receiver (**Settings** › **Misc** › **Websockets**). | 8000 |
| **OSC port** | VNyan's **OSC Receiver Port** (**Settings** › **Misc**). Needed by the parameter steps. | Empty |
| **Test command** + **Send** | Sends this command to VNyan's WebSocket receiver now. | |
| **Listen for VNyan on port** | Lets VNyan's Websocket Message node start Cuebot actions. The box next to it is the port. | Off, 8070 |

The settings are kept in Cuebot's `streamapps.json` file.

Full details: [VNyan triggers](../../../reference/triggers/vnyan.md),
[VNyan sub-actions](../../../reference/sub-actions/vnyan.md),
[VNyan script functions](../../../reference/script-functions/vnyan.md).

## VNyan on another computer

Type its address under **Host**. VNyan's documentation only talks about the same computer, so this may not work; if
Cuebot says VNyan is not reachable, run Cuebot on the VNyan PC.

## Something wrong?

- **"VNyan is not reachable at … Is VNyan open?"**: open VNyan. Check that **Port** is 8069 unless you changed it.
- **Send test works but nothing happens:** the API Message node's name must match exactly, capital letters too.
- **"VNyan's WebSocket receiver is not reachable…"**: in VNyan tick **Settings** › **Misc** › **Websockets** ›
  **Start Receiver**, and check **WebSocket port** matches.
- **"Set VNyan's OSC port on the VNyan card first…"**: type VNyan's **OSC Receiver Port** into **OSC port**.
- **"Value must be a number"**: on **Set parameter**, pick **Type** **Text** for text. On **Send WebSocket command**,
  put the text into the command.
- **Parameters do not arrive** (look in VNyan's **Monitor** window): this part was not tried with a real VNyan yet.
  Check the **OSC port**, and please tell us what you see.
- **The VNyan message trigger never runs:** tick **Listen for VNyan on port**, copy the address the card shows into the
  Websocket Message node, and turn on **Start Receiver** in VNyan.
