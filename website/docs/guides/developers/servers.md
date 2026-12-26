# Cuebot's servers

A **server** is a part of Cuebot that other programs can connect to. Your OBS overlays use one. The Stream Deck
plugin, the phone app and AI apps use one. Tools made for Streamer.bot or Speaker.bot use one. This page shows how to
turn them on, which one you need, and how to keep them safe.

Most people only need the **overlay server**, and it is on from the start. Turn the others on only when a guide or a
tool asks for it.

!!! tip "Where to find it"
    **Connect** (left rail) › **Servers**. Or press ++ctrl+k++ and type the server's name, like "REST API".

![Connect > Servers: the list of servers with their state on the left, the Apply and restart servers button under it, and the server cards on the right](../../assets/shots/developers/apps-servers.png)

## Turning a server on

1. Go to **Connect** › **Servers**.
2. Click the server's card to open it, and switch it **On**.
3. Click **Apply and restart servers** (under the list of servers). Nothing changes until you click it.

The page says "Settings changed: press Apply to restart the servers." while you have changes that are not applied yet.
Applying restarts the servers that are on, so connected tools drop off for a moment. The **Servers** list next to the
cards shows each server's state, like "Off" or "Listening on 127.0.0.1:7475".

## The servers, one by one

| Server | What it is for | Door number (port) at the start | On at the start? |
| --- | --- | --- | --- |
| **Overlay server** | Your [overlays](../overlays/overlays.md) in OBS. Widgets get their own second door (**Widget port**), so a widget cannot reach Cuebot itself. | 7476 (widgets 7477) | Yes |
| **[HTTP server](http-server.md)** | [Decks](../apps/decks.md), the OBS chat and event docks, your own files, and simple web requests that run actions | 7474 | No |
| **[WebSocket server (Streamer.bot API)](websocket-api.md)** | Overlays, decks and tools made for Streamer.bot | 8080 | No |
| **[UDP server](udp-server.md)** | Older tools that send a short "run this action" message | 4242 | No |
| **[Speaker.bot API](speakerbot-api.md)** | Tools made for Speaker.bot, to make Cuebot speak | 7580 (WebSocket), 6669 (UDP) | No |
| **[REST API](rest-api.md)** | The [Stream Deck plugin](../apps/stream-deck.md), the [phone app](../mods/phone-app.md), scripts, and [other Cuebots](linking-two-cuebots.md) | 7475 | No |
| **MCP server (AI assistants)** | AI apps on your computer, like Claude Desktop, and the AI apps the [Assistant](../ai/assistant.md) uses. See [Using your own AI app with Cuebot](../ai/ai-apps.md). | 7475 (shared with the REST API) | Yes |

**Port** is the door number other programs use. Change it only when another program already uses that number. Then
change it in that other program too. The MCP server has no port box of its own: it uses the Phone app and REST API card's **Port
(shared with MCP)**.

Every server card has an **Address** box (where it listens) next to its **Port**. `127.0.0.1` means only this computer.

The page also has [your own WebSocket servers and clients](websocket-clients.md) and
[Remote instances](linking-two-cuebots.md), for linking two Cuebots.

## Which door should I use?

| I want to… | Use | Port at the start |
| --- | --- | --- |
| Run actions and change almost anything, from a script or app | [REST API](rest-api.md) | 7475 |
| Hear about events (follows, chat, …) as they happen, from a script | [REST API events](rest-api.md#hearing-about-events) | 7475 |
| Use an overlay, deck or tool made for Streamer.bot | [Streamer.bot WebSocket API](websocket-api.md) | 8080 |
| Run an action from a simple web link or button | [HTTP server](http-server.md) | 7474 |
| Run an action from an old tool that sends tiny messages | [UDP server](udp-server.md) | 4242 |
| Make Cuebot speak, from a tool made for Speaker.bot | [Speaker.bot API](speakerbot-api.md) | 7580 and 6669 |
| Let an AI app build actions for me | [MCP server](../ai/ai-apps.md) | 7475 |
| Build my own WebSocket server or client inside Cuebot | [Custom WebSockets](websocket-clients.md) | you pick |
| Send signals between two Cuebots | [Linking two Cuebots](linking-two-cuebots.md) | 7475 (the REST API) |

## Keeping it safe

![The Network and security card: Allow LAN connections, the allowed websites box and Allow file:// pages and local overlay files](../../assets/shots/developers/card-servers-network-and-security.png)

The **Network and security** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Allow LAN connections (servers may listen on 0.0.0.0 or a LAN address)** | Lets other devices on your home network reach the servers whose **Address** you change. Unticked, every server listens on this computer only, whatever its **Address** says. | Unticked |
| Allowed websites (the box) | Other websites whose pages may use your servers, one address per line, like `https://my-overlays.example`. `*` allows every website. | Empty |
| **Allow file:// pages and local overlay files** | Lets overlays opened from a file on your computer connect. See [Overlays opened from a file](#overlays-opened-from-a-file). | Unticked |
| **Make a password** | Shows only while files are allowed and the WebSocket server has no password. Makes one. | |

- Every server only listens on **this computer** (the address `127.0.0.1`). Other devices cannot reach it.
- To let your phone, tablet or a second computer reach Cuebot, open the **Network and security** card and tick **Allow
  LAN connections**. Then set the server's **Address** to `0.0.0.0` (every network) or to this computer's home-network
  address. Only do this on a home network you trust: anyone on it could try to use your servers. While **Allow LAN
  connections** is unticked, Cuebot ignores `0.0.0.0` and other addresses and listens on `127.0.0.1` only.
- Web pages from other websites are not allowed in. Pages this computer serves (like `http://127.0.0.1`) and apps always
  are. To allow one website, open the **Network and security** card and type its address in the box, one per line, like
  `https://my-overlays.example`. Leave it empty if you do not know you need it. A `*` lets every website in, which is
  risky. The list counts for every server, the REST API too. On the WebSocket server, a website you allow can read
  things, but needs the password to run actions.
- Overlays opened from a **file** on your computer are not allowed in either. See
  [Overlays opened from a file](#overlays-opened-from-a-file).
- When you turn on the **WebSocket server**, Cuebot makes a password for it. If yours was already on without one, the
  page shows a warning and a **Require a password** button. See [Passwords](websocket-api.md#passwords).
- The **HTTP** and **UDP** servers have no password. Any program on this computer can run your actions through them.
- The REST API and MCP server need a **token** (a secret code), and decks on other devices need a **deck token**. See
  [REST API](rest-api.md#turning-it-on) and [HTTP server](http-server.md#deck-token).
- Your Twitch, YouTube and other platform sign-ins are never available through any server.

## Overlays opened from a file

Some overlays are a file on your computer: a browser source in OBS with **Local file** ticked, or a page whose address
starts with `file://`. A website can pretend to be such a file, so Cuebot does not let them in by themselves. Pick one
of these:

**Best: let Cuebot serve the file.** Nothing becomes less safe.

1. On **Connect > Servers**, open the **HTTP server** card and turn it on. Click **+ Folder**, type `/overlays`, and pick
   the overlay's folder. Click **Apply and restart servers**.
2. In OBS, untick **Local file** on the browser source and type `http://127.0.0.1:7474/overlays/` plus the file's name.

**Or: allow files.**

1. Open the **Network and security** card and tick **Allow file:// pages and local overlay files**.
2. If Cuebot says the WebSocket server has no password, click **Make a password**. Copy it from the WebSocket server's
   card into the overlay's settings.

With files allowed, an overlay must send the password before it can do anything on the WebSocket server. The overlay
needs a place to type that password; if it has none, use the first way. The Speaker.bot API and your own WebSocket
servers have no password, so a website you visit could use those while the box is ticked. The HTTP server and Decks
never let files in.

## Inside Cuebot instead

The servers are for *other* programs (a website, a script on another computer, your own app) that control Cuebot
from outside. Want the code to run *inside* Cuebot, as a step of an action? See
[Writing code (C# and Python)](writing-code.md).
