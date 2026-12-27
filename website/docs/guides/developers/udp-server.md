# UDP server

UDP sends one tiny message and does not wait for an answer. Some older tools and game mods use it to tell Cuebot
"run this action".

!!! tip "Where to find it"
    **Connect** (left rail) › **Servers** › card **UDP server**. Or press ++ctrl+k++ and type "UDP".

![The UDP server card](../../assets/screens/card-udp-server.png)

## Turning it on

1. Go to **Connect** › **Servers** and open the **UDP server** card.
2. Switch it **On** and click **Apply and restart servers**.

It listens on port 4242 on this computer, the same as Streamer.bot's
[UDP server](https://docs.streamer.bot/api/udp/guide/configuration). Other devices need
[Allow LAN connections](servers.md#keeping-it-safe). It has no password: any program on this computer can run your
actions through it.

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** | Turns the server on after you click **Apply and restart servers**. | Off |
| **Address** | Where it listens. `127.0.0.1` is this computer only. | `127.0.0.1` |
| **Port** | The door number tools send their messages to. | 4242 |

## Sending a message

Send this:

```json
{ "action": { "name": "Hello" }, "args": { "user": "Bob" } }
```

=== "Windows (PowerShell)"

    ```powershell
    $udp = New-Object System.Net.Sockets.UdpClient
    $bytes = [Text.Encoding]::UTF8.GetBytes('{"action": {"name": "Hello"}, "args": {"user": "Bob"}}')
    $udp.Send($bytes, $bytes.Length, "127.0.0.1", 4242) | Out-Null
    ```

=== "Python"

    ```python
    import json, socket

    message = json.dumps({"action": {"name": "Hello"}, "args": {"user": "Bob"}})
    socket.socket(socket.AF_INET, socket.SOCK_DGRAM).sendto(message.encode(), ("127.0.0.1", 4242))
    ```

- `"action": {"id": "…"}` works too, with the action's id instead of its name.
- Tools made for Streamer.bot also send `"request": "DoAction"`. That is fine: it is what Cuebot expects when it is left
  out. See Streamer.bot's [DoAction](https://docs.streamer.bot/api/udp/requests/do-action).

Cuebot only understands "run this action". Anything else is ignored, and noted in the log, like "Ignored UDP request
'GetActions' (only DoAction is supported)". A message that is not JSON is noted in the log too.
