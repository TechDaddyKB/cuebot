# Lights, mixers and other apps

Cuebot can do more than chat and scenes. It can switch your desk lights on, turn your music down in your audio mixer,
change your voice, read your heart rate and more. Each of these can also start an action, like "when my heart rate goes
over 120, show a warning".

!!! tip "Where to find it"
    Click **Apps** on the left edge (the list next to it then says **Integrations**), then **Apps & devices**. Listed
    under it are **Apps & services**, **Lights & cameras**, **Wave Link**, **GoXLR** and **Discord bot**. Or press
    ++ctrl+k++ and type the name of the thing you want, like "Voicemod".

![Connect > Apps & devices > Lights & cameras, with the sub-pages listed under Apps & devices on the left](../../assets/shots/devices/apps-apps-devices-lights-cameras.png)

Pick the thing you have below to read how to set it up.

| Thing | What it does | Where in Cuebot (under **Apps & devices**) | Works on | Guide |
| --- | --- | --- | --- | --- |
| **Elgato Key Light, Ring Light, Light Strip** | Lights on and off, brightness, warmth and colour. Found on your home network by themselves, or by typing their address. | **Lights & cameras** | Windows, Linux and macOS | [Elgato lights](elgato-lights.md) |
| **Elgato Facecam and USB webcams** | Webcam brightness, zoom, focus and more from an action. | **Lights & cameras** | Linux only | [Elgato cameras](elgato-cameras.md) |
| **Elgato Wave Link** (audio mixer) | Mutes, volumes, mixes and effects, for Wave Link 3 and the older 1.x/2.x. | **Wave Link** | Windows and macOS (Elgato makes Wave Link only for those) | [Wave Link](wave-link.md) |
| **GoXLR** and GoXLR Mini | Faders, mutes, voice effects, profiles, samples and lights, through the free GoXLR Utility. | **GoXLR** | Windows, Linux and macOS | [GoXLR](goxlr.md) |
| **VTube Studio** | Your VTuber model: expressions, hotkeys, items and more. | **Apps & services** | Where VTube Studio runs: Windows and macOS | [VTube Studio](vtuber/vtube-studio.md) |
| **Voicemod** (voice changer) | Switch voices, play soundboard sounds. Needs a key from Voicemod. | **Apps & services** | Windows (Voicemod's Mac app was not tried) | [Voicemod](voicemod.md) |
| **Pulsoid** | Your heart rate, as a value and a trigger. | **Apps & services** | Any (a web service) | [Pulsoid](../services/pulsoid.md) |
| **HypeRate** | Your heart rate, as a value and a trigger. | **Apps & services** | Any (a web service) | [HypeRate](../services/hyperate.md) |
| **StreamLoots** | Cards and chests viewers buy become triggers. | **Apps & services** | Any (a web service) | [StreamLoots](../services/streamloots.md) |
| **Crowd Control** | Effects viewers buy for your game become triggers. | **Apps & services** | Any (a web service) | [Crowd Control](../services/crowd-control.md) |
| **Your own Discord bot** | Posts, roles and slash commands. | **Discord bot** | Any (a web service) | [Discord bot](../services/discord-bot.md) |

!!! note "Looking for another VTuber app?"
    VTube Studio is here, but the other VTuber apps (veadotube, VNyan, VRChat, Warudo and more) are on
    **Connect** › **OBS & Stream Apps** › **VTuber apps**: see [VTuber apps](vtuber/index.md). Donations and web services are on
    their own pages: see [Donations and services](../services/index.md).

## Official or not?

Some of these apps invite other programs in, with a published description of how (an **official** way in). Others do
not, and Cuebot uses what people found out by studying the app (an **unofficial** way in). An unofficial way can stop
working after an update of the app or the device.

- **Unofficial:** **Elgato lights** (Elgato does not publish how other programs talk to its lights) and **Wave Link**
  (Elgato publishes nothing about it). For webcams Cuebot does not talk to an Elgato app at all; it talks to the webcam
  through Linux's own webcam layer.
- **Official:** **VTube Studio**, **Voicemod** (its Control API), the **GoXLR Utility** (a fan-made program with
  documented connection, not made by TC-Helicon), and the web services.

!!! warning "How well tested"
    These were tried for real: **VTube Studio**, **Voicemod** and the **GoXLR**. **StreamLoots** and **Crowd Control**
    connected for real, but no real card or effect has come in yet. **Elgato lights** are experimental: they use an
    unofficial way in and were not tried with a real light. **Webcam controls**, **Wave Link**, **Pulsoid**,
    **HypeRate** and the **Discord bot** have only been checked by Cuebot's own tests. See
    [What's experimental](../help/experimental.md).
