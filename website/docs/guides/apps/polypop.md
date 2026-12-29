# PolyPop

PolyPop is an app for animated stream scenes, alerts and effects. Cuebot talks to it through a community **WebSocket
plugin** for PolyPop (a WebSocket is a live two-way link between two programs). Cuebot can make PolyPop play an alert
with your own values. For example: when someone follows, Cuebot can make PolyPop play a "New follower" animation with
the follower's name.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **Meld & PolyPop** › card **PolyPop**. Or press ++ctrl+k++ and
    type "polypop".

![The PolyPop card: the "Cuebot listens (plugin connects)" list, Address, Port 38031, Endpoint, Start and Stop, and the Test alert boxes](../../assets/shots/apps/card-stream-apps-polypop.png)

## What you need

- PolyPop, **on the same computer as Cuebot**. The published WebSocket plugin always connects to this computer
  (`127.0.0.1`), so it cannot reach Cuebot on another computer.
- The community **WebSocket plugin** installed in PolyPop
  ([PolyPop WebSocket plugin](https://github.com/JustinBacher/PolyPopWebsocketPlugin)).

## Set it up

There are two sides: Cuebot opens a "door" (a **port**: the door number an app listens on), and the PolyPop plugin
comes in through it. Both sides need the same number.

Both start with `38031`, so you do not have to change anything.

!!! note "Did you use Streamer.bot with PolyPop?"
    Then the plugin's **Port** is probably `9652`. Type `9652` in Cuebot's **Port** too. Did you set up PolyPop in an
    older Cuebot? Your number stays as it was.

**In Cuebot:**

1. Click **Connect** in the left rail, then **OBS & Stream Apps**, then **Meld & PolyPop** in the list on the left.
2. Click the **PolyPop** card to open it.
3. Leave the list at the top on **Cuebot listens (plugin connects)**.
4. Leave **Address** at `127.0.0.1` and **Endpoint** at `/`.
5. Leave **Port** at `38031` (or type the number you set in PolyPop).
6. Tick **Start automatically on startup** if you want the link to start with Cuebot.
7. Click **Start**. The status says **Waiting for PolyPop on ws://127.0.0.1:38031/ (the WebSocket plugin's Port must
   be 38031; restart PolyPop after you change it)**.

**In PolyPop:**

1. Add a **WebSocket** source (it comes with the plugin).
2. Check its **Port** is the same number as in Cuebot. If you change it, **restart PolyPop**: until then the plugin
   disconnects and connects again every 5 seconds.
3. For each alert you want Cuebot to play, add a **WebSocket Alert** to that source and give it a name, like `Follow`.
4. For each value you want to send, add a **Text Variable** to the alert with the same name Cuebot sends, like `user`.
5. Connect the alert to your scene: drag its red **on Action** ring to a socket, like the one beside **Text** of a 2D
   Text. An alert that is connected to nothing does nothing.

**How to know it worked:** Cuebot's status changes to **PolyPop connected (...)**. In the card's **Test alert** row,
type an alert name in the first box, values like `user=CozyCass` in the second, and click **Send**. PolyPop plays the
alert, and Cuebot says **Alert "Follow" sent to 1 PolyPop plugin.** When PolyPop sends something to Cuebot, it shows
under **Last message from PolyPop**.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| Who opens the link (the list at the top) | **Cuebot listens (plugin connects)**: Cuebot waits for the plugin. Use this one. **Cuebot connects (custom plugin builds only)**: Cuebot reaches out to the plugin; the published plugin cannot do that. | Cuebot listens |
| **Address** | The address Cuebot listens on. `127.0.0.1` means this computer only, which is what the plugin needs. | `127.0.0.1` |
| **Port** | The door number. Must be the same as the **Port** of the WebSocket source in PolyPop. | `38031` |
| **Endpoint** | The path at the end of the web address. Most setups use `/`. | `/` |
| **Start automatically on startup** | Starts the PolyPop link as soon as Cuebot starts. | Off |
| **Test alert** (two boxes and **Send**) | Plays an alert in PolyPop now: its name, and values as `name=value`. | |

**Start** opens the link with these settings, **Stop** closes it.

## What Cuebot can do

### Triggers (when this happens...)

Add them on **Automation › Actions** with **+ Add trigger**, in the **PolyPop** group.

| Trigger | Runs when... | Useful variables |
| --- | --- | --- |
| **Plugin connected** | The first PolyPop plugin connects to Cuebot | `%polypop.remote%` |
| **Plugin disconnected** | The last PolyPop plugin connection closes | `%polypop.remote%`, `%reason%` |
| **Message from PolyPop** | PolyPop sends Cuebot a message. **Message types** (like `TRIGGER`) and **Names** filter which ones; leave them empty for any | `%polypop.type%`, `%polypop.name%`, `%polypop.data%`, `%polypop.sourceId%` (which plugin sent it) |

Every variable is on the [PolyPop triggers page](../../reference/triggers/polypop.md).

### Sub-actions (do this...)

| Sub-action | What it does |
| --- | --- |
| **PolyPop › Trigger alert** | Plays a WebSocket Alert in PolyPop. **Alert name** is the name you gave it in PolyPop, exactly. **Variables** are values for the alert, one per line as `name=value`, like `user=%user%` (a JSON object works too). Afterwards `%polypopClients%` says how many plugins got it. |

See the [PolyPop sub-actions page](../../reference/sub-actions/polypop.md). Scripts can use the
[polypop functions](../../reference/script-functions/polypop.md).

## Examples

**A follower animation.**

1. In PolyPop, add a WebSocket Alert called `Follow`, give it a Text Variable called `user`, and show that variable
   in your animation's text.
2. In Cuebot, make an action called `PolyPop follow` with your platform's follow trigger.
3. Add **PolyPop › Trigger alert** with **Alert name** `Follow` and **Variables** `user=%user%`.

!!! warning "PolyPop cannot start your actions with plugin 1.1"
    The plugin's **Trigger** button is broken: PolyPop shows an error with "AlertName" and sends nothing. So the trigger
    **Message from PolyPop** does not run with this version of the plugin. Alerts from Cuebot to PolyPop work.

## On the PolyPop side

- The WebSocket plugin is a free community plugin, not made by PolyPop itself:
  [PolyPop WebSocket plugin](https://github.com/JustinBacher/PolyPopWebsocketPlugin). Follow its own install steps.
- The plugin always connects out to `ws://127.0.0.1:<Port>`. It never listens, and it never connects to another
  computer. That is why Cuebot must listen, on the same computer.
- Its **Port** starts at `38031`.

## Something wrong?

| Cuebot says | What to do |
| --- | --- |
| **Waiting for PolyPop on ws://...** and it stays that way | The plugin is not connecting. Check the WebSocket source's **Port** in PolyPop is the same as in Cuebot, and that PolyPop runs on this computer. |
| **cannot listen on 127.0.0.1:38031 (...)** | Another program already uses that port. Pick another port in Cuebot and in PolyPop. |
| **N PolyPop plugin instances connected** | More than one PolyPop plugin is connected, and an alert goes to all of them. Do you have only one WebSocket source? Then each alert is sent twice: restart PolyPop. |
| PolyPop connects and disconnects every few seconds | The plugin does this after its **Port** was changed. Restart PolyPop. |
| **PolyPop not reachable at ...; retrying in ...** or **PolyPop disconnected; reconnecting in ...** | You picked **Cuebot connects (custom plugin builds only)**. The published plugin cannot be reached that way: pick **Cuebot listens (plugin connects)**. |
| **PolyPop is not connected.** (when a step runs) | No plugin is connected right now. Open PolyPop and check the status on the card. |
| The alert does not play | The **Alert name** must match the WebSocket Alert in PolyPop exactly (PolyPop does not say when it has no such alert), and its **on Action** ring must be connected. |

!!! warning "Partly tested"
    Alerts from Cuebot were tried with PolyPop 1.01 and the WebSocket plugin 1.1 on Windows. Messages from PolyPop do not
    come with that plugin. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

In the normal setup Cuebot runs a small WebSocket server at `ws://address:port/endpoint`, and the PolyPop plugin
connects to it. More than one plugin may connect; an alert goes to all of them. Settings are stored in
`streamapps.json`.
