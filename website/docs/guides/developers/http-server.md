# HTTP server

The HTTP server is the simplest door into Cuebot: plain web addresses, no token. Use it to run an action from a web
link or button, to put Cuebot's chat and event docks in OBS, to show your own files, and for
[Decks](../apps/decks.md), buttons on your phone.

!!! tip "Where to find it"
    **Connect** (left rail) › **Servers** › card **HTTP server**. Or press ++ctrl+k++ and type "HTTP server".

![The HTTP server card with the OBS dock addresses](../../assets/screens/card-http-server.png)

## Turning it on

1. Go to **Connect** › **Servers** and open the **HTTP server** card.
2. Switch it **On** and click **Apply and restart servers**.

It listens on `http://127.0.0.1:7474`, the same as Streamer.bot's
[HTTP server](https://docs.streamer.bot/api/http/guide/configuration). Other devices need
[Allow LAN connections](servers.md#keeping-it-safe).

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** | Turns the server on after you click **Apply and restart servers**. | Off |
| **Address** | Where it listens. `127.0.0.1` is this computer only. | `127.0.0.1` |
| **Port** | The door number. | 7474 |
| **OBS docks** + **Copy** | Links for the chat dock and the event dock (below). | |
| **Static files (URL path → folder or file)**: **+ Folder**, **Remove** | Your own folders or files, shown at a web address (below). | None |

## Run an action

Send a `POST` to `/DoAction` (or `/api/DoAction`):

=== "Windows (PowerShell)"

    ```powershell
    Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:7474/DoAction" -ContentType "application/json" `
      -Body '{"action": {"name": "Hello"}, "args": {"user": "Bob"}}'
    ```

=== "curl"

    ```bash
    curl -X POST -H "Content-Type: application/json" \
      -d '{"action": {"name": "Hello"}, "args": {"user": "Bob"}}' "http://127.0.0.1:7474/DoAction"
    ```

Cuebot answers `204` (done, nothing to say), `404` when there is no such action, or `400` when the request is wrong
(like broken JSON: "Invalid JSON"). It must be a `POST`: a plain link (a `GET`) is refused with `405` ("DoAction needs
POST"), so a web page cannot run your actions by accident. The same goes for `ExecuteCodeTrigger`.
A web page has to send `Content-Type: application/json`, also for `ClearCredits` and `ClearFirstWordsCache` sent as a
`POST`; Cuebot answers `415` ("… needs Content-Type: application/json") without it. Scripts and programs such as `curl` can leave it out. Pages opened
[from a file](servers.md#overlays-opened-from-a-file) cannot use this server.

## Read things

Send a `GET` on `/api/` plus a request name from the [Streamer.bot request list](websocket-api.md#requests), like
`/api/GetActions`, `/api/GetGlobal?variable=deaths` or `/api/GetCredits`. The answers are the same as on the WebSocket.
`SendMessage` works only on the WebSocket. `ClearCredits` and `ClearFirstWordsCache` work as a `GET` on this computer;
other devices must `POST` them. If you reach this server through your own web address (a tunnel), add that address to
the allowed websites: open the **Network and security** card.

## OBS docks

The card shows web links for a chat dock (`/feed/chat`) and an event dock (`/feed/events`). Click **Copy**, then in
OBS open **Docks > Custom Browser Docks** and paste the link. You can also add one as a Browser source.

- The docks get their messages from the [WebSocket server](websocket-api.md), so turn that on too.
- Add `?transparent=1` to the end of the link for a see-through background.
- If the WebSocket server asks for a password, **Copy** adds it to the link, like `?password=...`. Do not show that link
  on stream. Docks you added before need the new link. For a see-through background too, add `&transparent=1`.

## Your own files

1. Click **+ Folder**.
2. Type a web address part, like `/overlays`, in the first box.
3. Type the folder (or a single file) on your computer in the second box.
4. Click **Apply and restart servers**.

The files in that folder now open at `http://127.0.0.1:7474/overlays/...`. A single file opens at the address itself.
Handy for your own overlay pages. **Remove** stops sharing it.

## Decks and the deck token

[Decks](../apps/decks.md) (buttons on your phone) open at `/deck`, and need this server.

### Deck token

When you tick **Allow LAN connections**, Cuebot makes a secret deck token. Other devices then need it to open or press
your decks; the deck links on the **Phone & Web Decks** page and the [phone pairing code](rest-api.md#pair-a-phone) include it,
so you do not have to type it. Decks opened on this computer, like OBS docks, never need it. **New deck token** (in
**Pair a phone**) cancels the old one; paired phones and deck links on other devices must then be set up again.
