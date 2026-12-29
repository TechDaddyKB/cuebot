# T.I.T.S.

T.I.T.S. (Twitch Integrated Throwing System, made by Remasuri) is an app that throws things at your VTuber avatar:
balls, plushies, tomatoes. Cuebot can throw items and start T.I.T.S. triggers from any action, and it starts your
actions when an item hits you. For example: when a viewer redeems "Throw a tomato", Cuebot throws 10 tomatoes, and
every hit plays an "ouch" sound.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **T.I.T.S.** › cards **Connection** and **Items and triggers**.
    Or press ++ctrl+k++ and type "items and triggers".

![T.I.T.S. with the Connection and Items and triggers cards open](../../assets/shots/apps/connect-obs-stream-apps-t-i-t-s.png)

## What you need

- T.I.T.S., on this computer or another computer in your home network.
- Nothing else: the T.I.T.S. API has no password or key.

## Set it up

**In T.I.T.S.:**

1. Click the gear at the bottom right.
2. Scroll down to **API** and switch on **Enabled**. It is off at first.

T.I.T.S. then listens on port `42069`. A **port** is the door number an app listens on.

!!! note "Other computers can reach it too"
    With the API on, T.I.T.S. listens to your whole network, not only this computer, and it has no password. Only
    switch it on in a network you trust.

**In Cuebot:**

1. Click **Connect** in the left rail, then **OBS & Stream Apps**, then **T.I.T.S.** in the list on the left.
2. Click the **Connection** card to open it.
3. Leave **Host** at `127.0.0.1` if T.I.T.S. runs on this computer, and **Port** at `42069`.
4. Tick **Connect automatically on startup** if you want Cuebot to connect every time it starts.
5. Click **Connect**.

**How to know it worked:** the status says **Connected to T.I.T.S. at 127.0.0.1:42069 (events connected; 12 items, 3
triggers)**. Below it, the card says **Requests (/websocket) connected · events (/events) connected**. Open the
**Items and triggers** card: the item list shows every item T.I.T.S. can throw, and **Triggers** shows your T.I.T.S.
triggers. Click **Throw** next to an item to throw it at your avatar as a test, or **Activate** next to a trigger.

Added something new in T.I.T.S.? Click **Reload items and triggers** on the **Connection** card.

## Every setting

**Connection** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer where T.I.T.S. runs. `127.0.0.1` means this computer. | `127.0.0.1` |
| **Port** | The door number T.I.T.S. listens on. Only change it if you changed it in T.I.T.S. too. | `42069` |
| **Connect automatically on startup** | Connects to T.I.T.S. as soon as Cuebot starts. | Off |
| **Reconnect when the connection drops (or T.I.T.S. is not running yet)** | Keeps trying by itself when T.I.T.S. closes or is not open yet. It waits a bit longer after each try. | On |

Buttons: **Connect**, **Disconnect**, and **Reload items and triggers** (asks T.I.T.S. for its newest lists).

**Items and triggers** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Throw** | How many of an item one press of an item's button throws (1 to 500). | `1` |

## What Cuebot can do

### Triggers (when this happens...)

Add them on **Automation › Actions** with **+ Add trigger**, in the **T.I.T.S.** group. "T.I.T.S. trigger" below means
the triggers you made inside T.I.T.S., which decide when items get thrown.

| Trigger | Runs when... | Useful variables |
| --- | --- | --- |
| **Item hit** | A thrown item hits your avatar. Filter by **Items**, **T.I.T.S. triggers** or **Minimum strength** (leave them empty for any) | `%itemName%`, `%triggerName%`, `%strength%` |
| **Trigger activated** / **Trigger ended** | A T.I.T.S. trigger starts or finishes. Filter by **T.I.T.S. triggers** | `%triggerName%`, `%triggerId%` |
| **Connected** / **Disconnected** | Both of Cuebot's links to T.I.T.S. are working, or one of them drops | `%tits.host%`, `%tits.port%` |
| **Websocket connected** / **Websocket disconnected** | The link Cuebot uses to send commands comes up or drops | `%reason%` |
| **Events connected** / **Events disconnected** | The link Cuebot uses to hear hits and triggers comes up or drops | `%reason%` |

!!! warning "Throwing from Trigger activated or Trigger ended"
    Cuebot's throw steps start these two triggers as well, with an empty `%triggerName%`. An action that throws
    something could then start itself again and again. Fill in **T.I.T.S. triggers** to avoid that.

When T.I.T.S. starts while Cuebot is waiting for it, **Connected** and **Disconnected** can run twice.

Every variable is on the [T.I.T.S. triggers page](../../reference/triggers/t-i-t-s.md).

### Sub-actions (do this...)

Add them with **+ Add step**, in the **T.I.T.S.** group. Each throw step has **Amount** (how many in total, 1 if
empty) and **Delay between throws (seconds)** (0.05 if empty, the same as T.I.T.S.).

| Sub-action | What it does |
| --- | --- |
| **Throw item** / **Throw item by name** | Throws one kind of item, one or more times. |
| **Throw items** / **Throw items by name** | Throws random items from your list (one per line, or separated by commas). Each throw picks one. |
| **Activate trigger** / **Activate trigger by name** | Starts a T.I.T.S. trigger, which throws whatever you set up in T.I.T.S. |
| **Get items** / **Get triggers** | Keeps the lists in `%tits.items%` and `%tits.triggers%`, and the counts in `%tits.itemCount%` and `%tits.triggerCount%`. |

**Names or ids?** Every step takes a name or an id, and capitals do not matter. The "by name" steps are there so
Streamer.bot imports keep working; they work the same, with one difference: **Activate trigger by name** also tries a
name T.I.T.S. has not listed yet, and lets T.I.T.S. look it up.

**The lists from Get items / Get triggers** are not plain comma lists. Each entry has an id and a name, written like
`[{"id":"...","name":"Tomato"}]`.

After a throw, `%tits.thrownItems%` says how many items T.I.T.S. threw.

See the [T.I.T.S. sub-actions page](../../reference/sub-actions/t-i-t-s.md). Scripts can use the
[tits functions](../../reference/script-functions/tits.md).

## Examples

**Throw tomatoes for a channel point reward.**

1. Make an action called `Tomatoes`, with your platform's reward trigger.
2. Add **T.I.T.S. › Throw item** with **Item** `Tomato` and **Amount** `10`.

**A sound on every hard hit.**

1. Make an action called `Ouch`.
2. Add the trigger **T.I.T.S. › Item hit** and type a number in **Minimum strength**. To find a good number, write
   `%strength%` to the log for a few hits first (**Core › Write to log**).
3. Add a step that plays your "ouch" sound.

**Throw the bits amount.**

1. Make an action with the trigger for cheers (bits).
2. Add **T.I.T.S. › Throw items** with a few items in **Items** (like `Ball, Plushie, Cube`) and the bits variable in
   **Amount**.

## On the T.I.T.S. side

- The API is free and has no password. Switch it on in T.I.T.S.'s settings; it is off at first.
- It listens on port `42069`, with two addresses: `/websocket` for requests and `/events` for hits and triggers.
- T.I.T.S.'s own API description: [TITSAPI on GitHub](https://github.com/Remasuri/TITSAPI).

## Something wrong?

| Cuebot says | What to do |
| --- | --- |
| **127.0.0.1:42069 not reachable (...)**, often with **retrying in ...** | T.I.T.S. is closed, or its API is off. Open T.I.T.S. and switch the API on. |
| **... events socket not connected yet ...** | Commands work, but Cuebot cannot hear hits yet. Wait a moment; if it stays, click **Disconnect** and **Connect**. |
| **T.I.T.S. has no item '...'.** | Check the spelling, or click **Reload items and triggers** after adding the item. |
| **T.I.T.S. refused the request: ...** | T.I.T.S. said no, with its own reason. Check the item or trigger exists. |
| **T.I.T.S. did not answer in time.** | T.I.T.S. is busy. Try again. |
| **T.I.T.S. is not connected.** | Click **Connect** first. |

!!! warning "Partly tested"
    Every step and trigger was tried with a real T.I.T.S. 1.2.3 on Windows, on the same computer as Cuebot. T.I.T.S. on
    another computer was not tried yet. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot opens two WebSocket links (live two-way links between two programs) to T.I.T.S. on port 42069: `/websocket` to
send requests, and `/events` to hear about hits and triggers. Settings are stored in `streamapps.json`.
