# Your own WebSocket servers and clients

A WebSocket is a live, two-way connection between two programs. Cuebot can run WebSocket servers of your own, and
connect to other programs' WebSocket servers, so your actions can talk to tools you build yourself. For example, a
little game you wrote can tell Cuebot "the boss is down", and an action posts it in chat. This is for people who build
their own tools. Most streamers can skip it.

!!! tip "Where to find it"
    **Connect** (left rail) › **Servers** › cards **Custom WebSocket servers** and **WebSocket clients**. Or press
    ++ctrl+k++ and type "WebSocket".

Each server and client has its own start or connect button. After you change one, stop and start it again.

## Your own server

Other programs connect to it, and your actions answer.

![The Custom WebSocket servers card](../../assets/screens/card-custom-websocket-servers.png)

1. Open the **Custom WebSocket servers** card and click **+ Server**.
2. Give it a **Name**. Actions use the name to pick the server.
3. Check the address, **Port** and endpoint. Programs then connect to `ws://127.0.0.1:9000/`.
4. Click **Start / stop** to start it now. Tick **Start with Cuebot** to start it by itself next time.

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | A name for this server. Actions use it to pick the server. | New server |
| Address | Where it listens. `127.0.0.1` is this computer only; `0.0.0.0` lets other devices in (needs [Allow LAN connections](servers.md#keeping-it-safe)). | `127.0.0.1` |
| Port | The door number programs connect to. | 9000 |
| Endpoint | The last part of the address. `/` is fine for most. | `/` |
| **Start with Cuebot** | Starts this server by itself when Cuebot starts. | Unticked |
| **Start / stop** | Starts it if it is stopped, or stops it if it runs. | |
| **Remove** | Deletes this server from your list. | |

Your own servers have **no password**: any program on this computer can connect.

## Connecting to someone else's server

Cuebot connects to another program's WebSocket server, and your actions hear what it sends.

![The WebSocket clients card with the + Client button](../../assets/screens/card-websocket-clients.png)

1. Open the **WebSocket clients** card and click **+ Client**.
2. Give it a **Name**, and type its address, like `ws://127.0.0.1:9000/`. It starts with `ws://` or `wss://`.
3. Click **Connect / disconnect**. Tick **Connect with Cuebot** to connect by itself next time.

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | A name for this connection. Actions use it to pick the connection. | New client |
| Address | The server to connect to, starting with `ws://` or `wss://`. | `ws://127.0.0.1:9000/` |
| **Connect with Cuebot** | Connects by itself when Cuebot starts. | Unticked |
| **Reconnect** | When the connection drops, Cuebot tries again every 5 seconds. | Ticked |
| **Connect / disconnect** | Connects if it is disconnected, or disconnects if it is connected. | |
| **Remove** | Deletes this connection from your list. | |

## Triggers and steps

Triggers (all in the **WebSocket** group). Each has a **Server** or **Client** box: the name of the one to listen to,
or empty for any.

- **Custom server: connection opened**, **Custom server: message**, **Custom server: connection closed**: a program
  connected to, sent something to, or left one of your servers. The variable `%serverName%` holds the server's name.
- **Client: connected**, **Client: message**, **Client: disconnected**: the same for your clients. `%clientName%`
  holds the client's name.

Both message triggers give the text that was sent in `%message%`.

Steps (sub-actions):

- **Custom server: send message**: answers the programs connected to one of your servers.
- **Custom server: start / stop**: starts or stops one of your servers.
- **Client: send message**: sends to the server a client is connected to.
- **Client: connect / disconnect**: connects or disconnects a client.
- **WebSocket server: broadcast**: sends a message to every tool connected to Cuebot's
  [Streamer.bot WebSocket server](websocket-api.md) (as a `General` › `Custom` event). `%sentCount%` says how many got it.

Every setting and variable is on the [WebSocket triggers](../../reference/triggers/websocket.md) and
[WebSocket sub-actions](../../reference/sub-actions/websocket.md) pages.

## Something wrong?

| What you see | What to do |
| --- | --- |
| A program cannot connect to your server | Check that it shows as started (click **Start / stop**), and that the program uses the same port and endpoint. From another device, tick **Allow LAN connections** and set the address to `0.0.0.0`. |
| The client does not connect | Check the address starts with `ws://` or `wss://` and that the other program is running. With **Reconnect** ticked, Cuebot keeps trying every 5 seconds. |
| The trigger does not run | Check its **Server** or **Client** box: it must be the exact name, or empty for any. |
