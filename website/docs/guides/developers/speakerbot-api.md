# Speaker.bot API

Tools and Streamer.bot setups made for Speaker.bot (a text-to-speech app) can make Cuebot speak instead. They can say
a message with a voice, stop, pause, and switch speech on and off. For example, Streamer.bot's own Speaker.bot link can
talk to Cuebot.

!!! tip "Where to find it"
    **Connect** (left rail) › **Servers** › card **Speaker.bot API**. Or press ++ctrl+k++ and type "Speaker.bot".

![The Speaker.bot API card](../../assets/screens/card-speaker-bot-api.png)

## Turning it on

1. Go to **Connect** › **Servers** and open the **Speaker.bot API** card.
2. Tick **WebSocket API** (port 7580), **UDP API** (port 6669) or both.
3. Click **Apply and restart servers**.
4. In the tool, use the same address and port as on the card, like `ws://127.0.0.1:7580/`.

Voices and aliases come from the [Text-to-speech](../sound/text-to-speech.md) page.

!!! note "Check the port in the tool"
    Cuebot's WebSocket API uses port **7580** from the start. Speaker.bot's
    [own documentation](https://speakerbot-docs-git.pages.dev/api/websocket) says **7680**. If a tool or Streamer.bot's
    Speaker.bot connection cannot find Cuebot, make the port the same in both places: change **WebSocket port** on the
    card, or the port in the tool. See also Streamer.bot's
    [Speaker.bot integration](https://docs.streamer.bot/guide/integrations/speakerbot).

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **WebSocket API** | Tools can connect with a live, two-way connection (WebSocket). | Unticked |
| **UDP API** | Tools can send short one-way messages (UDP). | Unticked |
| **Address** | Where both listen. `127.0.0.1` is this computer only. | `127.0.0.1` |
| **WebSocket port** | The door number for the WebSocket connection. | 7580 |
| **UDP port** | The door number for the UDP messages. Speaker.bot cannot change its own (6669); Cuebot can. | 6669 |

Neither has a password. While **Allow file:// pages and local overlay files** is ticked on the **Network and security**
card, a website you visit could use them, so leave that unticked if you use this API.

## WebSocket messages

They look like the [Streamer.bot ones](websocket-api.md):

```json
{ "request": "Speak", "id": "1", "voice": "Narrator", "message": "Thanks for the raid!" }
```

| Request | What it does |
| --- | --- |
| `Speak` | Says `message` with the voice alias `voice` (empty for your default). `badWordFilter: true` hides bad words; `wait: true` (or `delay: true`) answers after it finished speaking; `silent: true` makes the sound file without playing it. Answers `success`, `duration` (milliseconds) and `speechFile`. |
| `Stop` / `Clear` | Stops what is speaking now / empties the waiting line. |
| `Enable` (`On`) / `Disable` (`Off`) | Switches speech on or off. |
| `Pause` / `Resume` | Holds the waiting line, or lets it go again. |
| `SetEnabled` / `SetPaused` | `state`: `enabled`, `disabled` or `toggle` / `paused`, `enabled` or `toggle`. |
| `Events` | `state`: `on`, `off` or `toggle`. Without an event name it switches all speaking events (follows, cheers, …). With `value` (or `event`) set to one event's name it switches only that one, and answers `event` and `eventEnabled`. |
| `Mode` | `mode`: `all` reads all chat, `command` only messages that use the speak command. |
| `Set` | `method: "nickname"` with `username` and `nickname`: what Cuebot calls that viewer. `method: "sticky"` with `value` `true` or `false`: whether viewers keep their random voice. |
| `Assign` | `method: "last"` with `username`: the viewer keeps the voice they were last heard with. Answers `success` and `alias`. |
| `ActivateVoiceGate` | Switches to another [VoiceGate](../sound/text-to-speech.md) `profile`. |
| `GetAliases` | Your voice aliases. |
| `GetVoices` | Every voice, each with `engine`, `id`, `name` and `language`. |
| `GetState` | Whether speech is on and paused, whether events are spoken, how many texts wait, and what is speaking now. |
| `GetInfo` | Says who is answering: `{"name": "Cuebot"}`. |
| `Subscribe` / `UnSubscribe` | Sends you `SpeechStarted`, `SpeechFinished` and `StateChanged` events. |

Nicknames, sticky voices, regulars and **Assign** count for Twitch viewers only.

## UDP messages

UDP messages use `command` instead of `request`, like:

```json
{ "command": "speak", "voice": "Narrator", "message": "Hi" }
```

| Command | What it does |
| --- | --- |
| `speak` | Says `message` with `voice` (`badWordFilter` works too). |
| `stop`, `clear`, `pause`, `resume` | The same as on the WebSocket. |
| `enable` (`on`), `disable` (`off`) | Switches speech on or off. |
| `events` | `state` `on`, `off` or `toggle`; add `value` with an event's name to switch only that one. |
| `profile` | `profile`: switches to a **voice ignore profile** (who is not read aloud). This is not the same as `ActivateVoiceGate` on the WebSocket, which switches a VoiceGate profile. |
| `reg` | `mode` `add` or `del`, and `user` (or `id`): adds or removes a regular. |
| `set` | `method: "nickname"` (`username`, `nickname`), or `method: "sticky"` (`value` `true` or `false`). |
| `assign` | `method: "last"` with `username`. |

Anything else is ignored, and noted in the log ("Unsupported UDP command '…'"). So are an unknown event name, an
unknown profile, and `assign` for a viewer who has not spoken yet. Speaker.bot's own list is on its
[UDP requests page](https://speakerbot-docs-git.pages.dev/api/udp/requests).

## Something wrong?

| What you see | What to do |
| --- | --- |
| The tool cannot connect | Check that **WebSocket API** (or **UDP API**) is ticked, that you clicked **Apply and restart servers**, and that the port in the tool is the same as on the card (see [Check the port](#turning-it-on)). |
| It connects but nothing is spoken | Check that speech is on (`GetState`), and that the alias in `voice` exists (`GetAliases`). |
| The log says "No voice profile '…'" | The `profile` in a UDP message does not match a voice ignore profile. |
