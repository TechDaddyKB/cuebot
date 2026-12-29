# Lumia Stream

Lumia Stream is an app that makes your smart lights react to your stream: flash on a follow, change colour on a
command. Cuebot can tell Lumia to set a colour, run one of your Lumia commands, play an alert, speak a message or post
in chat. Lumia can also start your Cuebot actions when it sees an alert, a chat message or a command. For example:
when someone raids you, Cuebot can turn your lights red for five seconds.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **Lumia Stream** › cards **Connection** and **Commands**. Or
    press ++ctrl+k++ and type "lumia".

![The Lumia Stream sub-page: the Connection card with Host, Port, Token, the two connect boxes, Connect, Lights and the test colour box, and the Commands card below](../../assets/shots/apps/connect-obs-stream-apps-lumia-stream.png)

## What you need

- Lumia Stream, on this computer or another computer in your home network.
- Lumia's **token**: a long secret code that lets Cuebot control Lumia. You copy it in the steps below.

## Set it up

**In Lumia Stream** ([Lumia's guide to the token](https://dev.lumiastream.com/docs/get-a-token)):

1. Click **Settings** in the sidebar.
2. Scroll down to the **API** part at the bottom.
3. Turn the API on.
4. Copy the token.

**In Cuebot:**

1. Click **Connect** in the left rail, then **OBS & Stream Apps**, then **Lumia Stream** in the list on the left.
2. Click the **Connection** card to open it.
3. Leave **Host** at `127.0.0.1` if Lumia runs on this computer, and **Port** at `39231`. A **port** is the door
   number an app listens on.
4. Paste the token into **Token**. It is shown as dots. Keep it private.
5. Tick **Connect automatically on startup** if you want Cuebot to connect every time it starts.
6. Click **Connect**.

**How to know it worked:** the status says **Connected to Lumia Stream at 127.0.0.1:39231 (8 commands, 3 lights)**,
and **Lights:** lists your lights. To test, type a colour like `#FF0000` in the colour box and click **Set colour**;
**Back to default** puts your lights back. Then open the **Commands** card and click **Run** next to a command to run
it in Lumia.

Added or renamed something in Lumia? Click **Reload commands and lights**.

## Every setting

**Connection** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer where Lumia runs. `127.0.0.1` means this computer. | `127.0.0.1` |
| **Port** | The door number Lumia listens on. Only change it if you changed it in Lumia too. | `39231` |
| **Token** | The secret code from Lumia's settings. Cuebot cannot connect without it, and never writes it to its log. | empty |
| **Connect automatically on startup** | Connects to Lumia as soon as Cuebot starts. | Off |
| **Reconnect when the connection drops (or Lumia is not running yet)** | Keeps trying by itself when Lumia closes or is not open yet. It waits a bit longer after each try. | On |
| Colour box, **Set colour**, **Back to default** | Try a colour on your lights (written as `#` and six letters or numbers), or send them back to normal. | `#FF4076` |

Buttons: **Connect**, **Disconnect**, and **Reload commands and lights**.

**Commands** card: one line per Lumia chat command, each with a **Run** button that runs it in Lumia right now.

## What Cuebot can do

### Triggers (when this happens...)

Add them on **Automation › Actions** with **+ Add trigger**, in the **Lumia Stream** group. Filters take names separated
by commas; leave them empty for any.

| Trigger | Runs when... | Filters | Useful variables |
| --- | --- | --- | --- |
| **Alert** | Lumia shows an alert, like a new follower | **Alerts** (like `twitch-follower`); **Replays**: Include, Ignore or Only (alerts shown again) | `%lumia.alert%`, `%user%`, `%lumia.origin%`, `%lumia.replay%` |
| **Chat message** | Lumia sees a chat message | **Platforms** (like `twitch, youtube`) | `%user%`, `%message%`, `%lumia.origin%` |
| **Chat message deleted** | A chat message is deleted | **Platforms** | `%messageId%`, `%lumia.origin%` |
| **Command used** | A chat command Lumia knows is used | **Commands**, **Platforms** | `%command%`, `%user%` |
| **States changed** | Lumia is turned on or off, or stream mode switches | | `%lumia.on%`, `%lumia.streamMode%` |
| **Connected** / **Disconnected** | Cuebot connects to Lumia, or loses it | | `%service%`; `%reason%` when it disconnects |
| **Other event** | Any other message from Lumia | **Event types** | `%lumia.type%`, `%lumia.data%` |

Every variable is on the [Lumia Stream triggers page](../../reference/triggers/lumia-stream.md).

### Sub-actions (do this...)

Add them with **+ Add step**, in the **Lumia Stream** group.

| Sub-action | What it does |
| --- | --- |
| **Set colour** | Changes your lights to a colour, like `#FF0000` or `255,0,0`. Optional: **Brightness (0-100)** (100 if empty), **Duration (ms)** (how long before the lights go back; 4000 if empty, 1000 is one second), **Transition (ms)** (fade time; 0 if empty) and **Lights** (only some lights; empty for all). **Reset to default instead** ignores all that and puts the lights back to normal. |
| **Set to default** | Puts your lights back to their normal look. |
| **Send command** | Runs one of your Lumia commands, such as a light show. **Command type** says what kind it is, see below. |
| **Send alert** | Makes Lumia play one of its alerts as if it really happened, like `twitch-follower`. |
| **Chat bot message** | Sends a chat message through Lumia's chat bot. **Platform**: twitch, youtube, facebook, kick, discord or all. Tick **Send as the streamer** to post from your own account instead of the bot. |
| **Text to speech** | Makes Lumia read a message out loud. **Voice** (empty for Lumia's default) and **Volume (0-100)** (Windows only) are optional. |
| **Set Lumia on/off** / **Set stream mode** | Turns Lumia, or its stream mode, On, Off or Toggle. |
| **Get variable** / **Set variable** | Reads or changes one of Lumia's variables. A read value goes into `%lumia.variableValue%`. |
| **Send a raw Lumia request (advanced)** | For experts: any Lumia request type with JSON details. The reply is in `%lumia.response%`. |

**Command type** in **Send command**:

| Choice | Means |
| --- | --- |
| `chat-command` | A chat command in Lumia (the default). |
| `chatbot-command` | A chat bot command. |
| `twitch-points` | A Twitch channel point reward. |
| `twitch-extension` | A command from Lumia's Twitch extension. |
| `kick-points` | A Kick reward. |

**Keep this look afterwards** keeps the colour or command until you change it. **Skip queue** runs it right away
instead of waiting behind other light changes. **Extra settings** (one per line as `name=value`) can be used in Lumia's
own texts as `{{name}}`.

Every setting of every step is on the [Lumia Stream sub-actions page](../../reference/sub-actions/lumia-stream.md).
Scripts can use the [lumia functions](../../reference/script-functions/lumia.md).

## Examples

**Red lights for a raid.**

1. Make an action called `Raid lights`, with your platform's raid trigger.
2. Add **Lumia Stream › Set colour** with **Colour** `#FF0000` and **Duration (ms)** `5000`.

**Run a Lumia light show from a Cuebot command.**

1. Make an action called `Party`, with a Cuebot chat command trigger like `!party`.
2. Add **Lumia Stream › Send command** with **Command** set to your Lumia command's name.

**Lights off at the end of the stream.**

1. Make an action called `Lights off`, with your "stream ended" trigger.
2. Add **Lumia Stream › Set Lumia on/off** with **State** **Off**.

## On the Lumia Stream side

- Cuebot uses Lumia's **Developer API**: [Lumia Stream developer docs](https://dev.lumiastream.com/docs/get-a-token).
  You need the API turned on and its token (see [Set it up](#set-it-up)).
- Lumia listens on port `39231`. Lumia also offers a secure (`wss`) port, 39232; Cuebot uses only the plain one.
- What a command, alert or light does is set up in Lumia itself. Cuebot only asks Lumia to run it.
- Lumia only tells Cuebot about an alert that is switched on in Lumia. Unless that alert is set to ignore Stream Mode, it
  also needs Lumia's **Stream Mode** to be on.
- **Toggle** in **Set Lumia on/off** and **Skip queue** follow Lumia's docs, but were not tried with a real Lumia yet.

## Something wrong?

| Cuebot says | What to do |
| --- | --- |
| **A token is required before Cuebot can connect.** / **no token: copy it from Lumia's Settings → API** | Copy the token from the **API** part of Lumia's settings and paste it into **Token**. |
| **127.0.0.1:39231 not reachable (...)**, often with **retrying in ...** | Lumia is closed, or its API is off. Check **Host** and **Port**. |
| **Lumia Stream refused the request: ...** | Lumia said no, with its own reason. Check the command, alert or light name. If every request fails, copy the token again. |
| **Lumia Stream did not answer in time.** | Lumia is busy. Try again. |
| **Lumia Stream is not connected.** | Click **Connect** first. |
| Nothing, but the **Alert** trigger does not run | Switch the alert on in Lumia, and turn on Lumia's **Stream Mode** (or set the alert to ignore it). |

!!! warning "Experimental"
    Lumia Stream support is built from Lumia's own instructions and checked by Cuebot's tests, but not yet with a real
    Lumia Stream. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot connects to Lumia's developer API on port 39231: a WebSocket (a live two-way link between two programs) to hear
events, and web requests to send commands. The token goes along with every request. Settings are stored in
`streamapps.json`; the token is kept as a secret and never written to Cuebot's log.
