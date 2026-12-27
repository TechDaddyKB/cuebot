# Warudo

Cuebot can start Warudo blueprints, switch toggles on and off, read a toggle and send text into Warudo. It can also
start an action when a toggle changes. Example: a channel point reward "Throw" makes Warudo throw a prop at your
avatar, with the viewer's name. New to this? See [VTuber apps](index.md) for what Cuebot can do with each app.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › **VTuber apps** (in the list on the left) › card **Warudo**. Or press
    ++ctrl+k++ and type "warudo".

![The Warudo card: Host localhost, Port 19069, WebSocket port 19190, Connect, Reload receivers and Test WebSocket](../../../assets/shots/vtuber/card-stream-apps-warudo.png)

**What you need**

- **Warudo** on the same PC as Cuebot. Warudo is a Windows program (its Steam page lists Windows 10 as the minimum).
  Cuebot was tried with Warudo 0.15.1 running under Proton on Linux, so Cuebot itself can be on Windows or Linux, as
  long as it runs on the PC where Warudo runs.
- No mod, account or key.

!!! info "How Cuebot talks to Warudo"
    Cuebot uses the same connection as Warudo's built-in Stream Deck support (port **19069**). Warudo does **not**
    document this connection for other apps: Cuebot copied how it works from Hakuya Labs' example code for their Stream
    Deck plugin. It was tested with Warudo 0.15.1 (31 October 2026) and could change in a later Warudo. The second way
    in, Warudo's own WebSocket port **19190** (see [WebSocket messages](#websocket-messages-no-stream-deck-node-needed)),
    *is* documented by Warudo.

## Set it up

1. In Warudo, open a blueprint and add one of these nodes. Type a **Receiver Name** into it, for example `Confetti`:
    - **On Stream Deck Trigger**: runs its **Exit** path once each time Cuebot sends it.
    - **On Stream Deck Toggle**: runs its **If Yes** path when it turns on and its **If No** path when it turns off,
      for things like showing a hat.
    - **On Stream Deck Message**: sets its **Message** output to the text Cuebot sends, for example a viewer's name,
      then runs **Exit**.
    Warudo's own page about these nodes: [Stream Deck integration](https://docs.warudo.app/docs/blueprints/miscellaneous/streamdeck-integration).
2. In Cuebot open the **Warudo** card and press **Connect**. The status line shows "Connected to Warudo at
   localhost:19069: 1 trigger, 0 toggle and 0 message receivers".
3. Your receivers appear in a list, each with a test button:
    - "Confetti (trigger)" with **Trigger**: runs that node now.
    - "Hat (toggle, on)" (or "off", or "state unknown") with **Toggle**: flips that node now.
    - "Throw (message)" with **Send test**: sends "Hello from Cuebot" to that node.
4. In an action, use the steps under **Warudo** (see below).

Warudo only opens this connection while the open scene has at least one of these nodes. If you switch to a scene
without one, or remove the last one, Warudo closes it. With **Keep trying…** ticked, Cuebot connects again by itself
once a node is back.

Receiver names are case-sensitive: `Confetti` is not `confetti`. Cuebot reads them again when you connect, when you
press **Reload receivers**, when a step's suggestion list is opened (at most every 10 seconds), and when Warudo reports
a toggle Cuebot has not seen.

## Every setting on the card

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | Leave it as `localhost`. Warudo only listens on its own PC, and under Proton it may only listen on the IPv6 address, which `127.0.0.1` would miss. | `localhost` |
| **Port** | Warudo's Stream Deck port. You should not need to change it. | `19069` |
| **WebSocket port** | Warudo's own WebSocket port, used by **Send WebSocket message to Warudo**. | `19190` |
| **Connect automatically on startup** | Connects to Warudo as soon as Cuebot starts. | Off |
| **Keep trying when Warudo closes (or is not listening yet)** | Tries again by itself, so you can open Warudo before or after Cuebot. | On |
| **Connect** / **Disconnect** | Opens or closes the connection. | |
| **Reload receivers** | Asks Warudo again for the Receiver Names in your scene. Use it after you add a node. | |
| **Test WebSocket** | Sends "Hello from Cuebot" to Warudo's **On WebSocket Message Received** nodes. | |

## Steps (sub-actions)

| Step | What it does | Settings |
| --- | --- | --- |
| **Trigger Warudo blueprint** | Runs every **On Stream Deck Trigger** node with this Receiver Name. | **Receiver name** |
| **Warudo toggle on/off** | Turns an **On Stream Deck Toggle** on or off, or flips it. | **Receiver name**; **State**: On, Off or Toggle (default Toggle) |
| **Get Warudo toggle state** | Asks Warudo whether a toggle is on, and runs its **On** or **Off** branch. | **Receiver name** |
| **Send message to Warudo** | Sends text to every **On Stream Deck Message** node with this Receiver Name. | **Receiver name**; **Message**, like `%user%` |
| **Send WebSocket message to Warudo** | Sends text to Warudo's **On WebSocket Message Received** nodes (no Stream Deck node needed). | **Message** |

Full details: [Warudo sub-actions](../../../reference/sub-actions/warudo.md). Scripts can do the same with the
`warudo.*` functions: [Warudo script functions](../../../reference/script-functions/warudo.md).

### Toggles

Warudo can only *flip* a toggle. For **On** and **Off**, Cuebot first asks Warudo for the toggle's state when it does
not know it (for example right after you added the node), and only flips it when it is not already right. Then it
waits up to 2 seconds for Warudo to report the new state. Afterwards `%warudo.toggle%` holds that state: `True` (on),
`False` (off), or empty when Warudo did not report one. Empty usually means no node has that Receiver Name.

**Get Warudo toggle state** puts the answer in `%warudo.toggle%` and runs its **On** or **Off** branch. When Warudo
does not know the toggle (no node with that name), it runs **Off**. Use it for things like "only throw the hat if the
hat is on".

## Triggers

| Trigger | Runs when | Settings | Variables |
| --- | --- | --- | --- |
| **Warudo › Connected** | Cuebot connects to Warudo. | | `%warudo.host%`, `%warudo.port%` |
| **Warudo › Disconnected** | The connection ends (Warudo closed, or the scene lost its last Stream Deck node). | | `%warudo.host%`, `%warudo.port%`, `%reason%` |
| **Warudo › Toggle changed** | A toggle turns on or off, whoever flipped it: Cuebot, a Stream Deck, or you in Warudo. | **Receiver names**: names separated by commas, empty = any; **Turned**: Any, On or Off | `%receiver%`, `%state%` (On or Off), `%value%` (True or False) |

Full details: [Warudo triggers](../../../reference/triggers/warudo.md).

## WebSocket messages (no Stream Deck node needed)

Warudo also has its own WebSocket port, **19190**, which is open whenever Warudo runs. Text sent there starts every
**On WebSocket Message Received** node in the open scene, with the text as its message. Warudo documents this port
([External callbacks](https://docs.warudo.app/docs/scripting/api/external-callbacks)), and its own tutorials say you
can use a third-party integration such as Streamer.bot that sends a WebSocket message to Warudo.

1. In a Warudo blueprint, add an **On WebSocket Message Received** node and connect what should happen.
2. In Cuebot, use the step **Send WebSocket message to Warudo** with your text, for example `%user%`. It can be JSON
   if your blueprint reads JSON.
3. To check it, press **Test WebSocket** on the Warudo card. It sends `Hello from Cuebot`.

This step does not need the Stream Deck connection: it connects to port 19190 on the first message, and connects again
when Warudo was restarted. Every On WebSocket Message Received node gets every message, so if you have several, check
the text in the blueprint. Warudo's **On WebSocket Action** node expects a format Warudo does not document yet, so
Cuebot has no step for it.

## Warudo and the Streamer.bot plugin

The community **StreamerBot Integration** plugin for Warudo
([Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3260939914),
[source](https://github.com/dbqt/WarudoStreamerBot)) gives Warudo a **Do StreamerBot Action** node, which also works
with Cuebot. It runs Cuebot actions from Warudo.

1. Turn on Cuebot's Streamer.bot-compatible WebSocket server: **Connect** › **Servers** › card **WebSocket server
   (Streamer.bot API)** (see [WebSocket API](../../developers/websocket-api.md)).
2. On that card untick **Require a password (Streamer.bot authentication)** (Cuebot ticks it when you first turn the
   server on) and click **Apply and restart servers**. The plugin cannot log in, so with the password on every **Do
   StreamerBot Action** is refused, and the plugin ignores the refusal: the node silently does nothing. Cuebot writes
   a warning to the log when this happens. The server listens on 127.0.0.1 by default, so other computers cannot
   reach it anyway.
3. In Warudo, set the plugin's StreamerBot asset: **IP Address** `127.0.0.1` and **Port** the Cuebot server's port
   (8080 unless you changed it). Plugin releases from July 2026 on default to 8080; older ones may not.
4. The node's **Action** list shows your Cuebot actions. Its **Args** dictionary arrives in the action as variables,
   so an entry `user` = `Kitsune` becomes `%user%`. The plugin suggests the "StringPair & Dictionary" Workshop plugin for
   building Args.

The plugin only runs actions. It does not receive Cuebot events: its "On StreamerBot Event" node is switched off in the
published version. To react in Warudo to things that happen in Cuebot, use the Stream Deck nodes or the WebSocket
messages above.

## Ready-made: channel point redeems that throw props or launch liquid

Warudo's own Interaction Setup can react to Twitch, YouTube and Bilibili. With Cuebot, the same props and liquid can come
from anything Cuebot sees: Kick, TikTok, tips, counters, commands or chat.

1. Download [warudo-redeem-examples.cuebot](warudo-redeem-examples.cuebot) and open it on **Settings** › **Import /
   Export**, tab **Import**. It adds two actions in the group **Warudo**:
    - **Warudo: throw a prop on redeem**: the Twitch reward **Throw** sends the viewer's name (`%user%`) to the
      receiver `Throw`.
    - **Warudo: launch liquid on redeem**: the Twitch reward **Water** fires the receiver `Water`.
2. Change the reward titles in the triggers to your own rewards, or add other triggers.
3. In a Warudo blueprint:
    - **On Stream Deck Message** (Receiver Name `Throw`) → **Throw Prop At Character**. Its **Message** output is the
      viewer's name, if you want to show it.
    - **On Stream Deck Trigger** (Receiver Name `Water`) → **Launch Liquid At Character**.

## Expressions over VMC

Warudo can also receive VMC on port **39539** ([Warudo: VMC](https://docs.warudo.app/docs/mocap/vmc)), which is where
Cuebot's [VMC](vmc.md) steps send by default. In Warudo this is a motion capture source: add a VMC receiver in the
setup. Warudo's page only talks about body and pose data from VMC, so whether Cuebot's expressions show is not
confirmed. Test it, and check that they do not fight your tracked face.

## Something wrong?

| What you see | What to do |
| --- | --- |
| "Warudo is running, but the open scene has no On Stream Deck node. Add an On Stream Deck Trigger, Toggle or Message node to a blueprint, then press Connect" | Warudo only opens port 19069 while the scene has such a node. Add one, then press **Connect**. |
| "Connect to list the receivers in your Warudo scene." stays after connecting, or a new node is missing | Press **Reload receivers** after adding a node. |
| Log: "No On Stream Deck Trigger node named 'confetti' in the open Warudo scene (did you mean 'Confetti'? Capital letters matter). Sent anyway; press Reload receivers after adding the node." | The Receiver Name in the step does not match a node. Fix the spelling and capital letters. |
| Log: "Warudo did not report the new state of toggle '…'. Is there an On Stream Deck Toggle node with that Receiver Name?" | No toggle node has that name in the open scene. `%warudo.toggle%` is then empty. |
| Cuebot cannot connect, although Warudo runs | Leave **Host** as `localhost`, not `127.0.0.1`. |
| The Streamer.bot plugin's node does nothing | Untick **Require a password** on the WebSocket server card (see above). |
