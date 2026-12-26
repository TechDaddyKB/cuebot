# Elgato Wave Link

**Wave Link** is Elgato's audio mixer program. It sorts the sounds on your computer into **channels** (like Mic, Game,
Music, Browser) and blends them into **mixes**: a mix is a blend of your channels sent to one place, such as your
stream or your headphones. Cuebot can mute channels, change volumes, switch effects and more, and start an action when
something changes in Wave Link. For example: when you mute your Music channel, show a "music off" sign on stream.

!!! tip "Where to find it"
    **Apps** (left rail; the list then says **Integrations**) › **Apps & devices** › **Wave Link** (listed under
    **Apps & devices** on the left). Cards: **Connection**, **Channels** and **Level meters**. Or press ++ctrl+k++ and
    type "wave link".

![Connect > Apps & devices > Wave Link. On Linux, as here, the page only says that Wave Link is not available](../../assets/shots/devices/apps-apps-devices-wave-link.png)

Cuebot works with both kinds of Wave Link:

- **Wave Link 3**, the new one.
- **Wave Link 1.x/2.x**, the older one (Cuebot calls it **legacy**).

!!! warning "Experimental: an unofficial way in, and not tried yet"
    **Elgato has no official way for other programs to control Wave Link** and publishes no documentation for it.
    Cuebot talks to Wave Link the same way Elgato's own Stream Deck plugin does, following what open-source tools found
    out, so an Elgato update can break it. It has also only been checked by Cuebot's own tests, with a pretend Wave
    Link: nobody has tried a real Wave Link yet. The least certain parts on Wave Link 3 are **Add output to device
    mix**, **Set monitored mix**, **Set input Clipguard (stops crackling)** and **Set input low cut filter**. Please try
    it before you rely on it on stream: connect, mute a channel, change a volume. See
    [What's experimental](../help/experimental.md).

## What you need

- **Windows or macOS.** Elgato only makes Wave Link for those (Wave Link 3 is free on both,
  [Elgato: Wave Link 3.0](https://www.elgato.com/explorer/products/wave/wave-30/)). On Linux the page says **Wave Link
  is not available on Linux** and the Wave Link steps do nothing.
- Wave Link installed and open, on the same computer as Cuebot.
- Nothing to set up inside Wave Link, and no account, key or password.

## Set it up

1. Open Wave Link.
2. In Cuebot click **Apps** on the left edge, then **Apps & devices**, then **Wave Link** in the list under it. Open the
   **Connection** card.
3. Leave **Version** on **Detect automatically** and **Port (0 = detect)** on `0`. (A **port** is the door number an
   app listens on. Cuebot finds Wave Link's door by itself.)
4. Click **Connect**.
5. Tick **Connect automatically on startup**. **Keep looking while Wave Link is not running, and reconnect when it
   closes** is ticked already; leave it on if you often start Wave Link after Cuebot.

**How you know it worked:** the status says **Connected to Wave Link 3 on port …** (or **Wave Link 1.x/2.x**), and
**Detected:** shows the version and port. Open the **Channels** card: it lists your channels and mixes with a volume
slider and a **Mute** button each, so you can try them right away. **Test** checks that Wave Link answers and says how
fast. **Monitor** next to a mix makes it the mix you hear in your own headphones.

With Wave Link 1.x/2.x the card is called **Inputs (volume = Monitor Mix)**: the older Wave Link has two fixed mixes,
**Monitor Mix** (your headphones) and **Stream Mix**, and the slider there changes the Monitor Mix.

## Every setting

| Setting | Card | What it does | Default |
| --- | --- | --- | --- |
| **Version** | Connection | **Detect automatically**, **Wave Link 3** or **Wave Link 1.x/2.x**. | Detect automatically |
| **Port (0 = detect)** | Connection | The port Wave Link listens on. `0` lets Cuebot find it. | 0 |
| **Connect automatically on startup** | Connection | Connects when Cuebot opens. | Unticked |
| **Keep looking while Wave Link is not running, and reconnect when it closes** | Connection | Keeps trying until Wave Link answers, and reconnects after Wave Link closes. | Ticked |
| **Connect** / **Disconnect** / **Test** | Connection | Connects, disconnects, or checks that Wave Link answers. | |
| **Publish level meter events** | Level meters | Passes Wave Link's loudness reports on as **Level meter updated** triggers. | Unticked |
| **Events per second** | Level meters | How often those triggers can run at most (1 to 30). | 10 |

Two more settings are only in the file `wavelink.json` (for advanced users): `FocusedApp` (on by default; off stops
**Focused app changed** and the "focused app" of **Add application to channel**) and `LevelMeterType` (which kind of
meters Wave Link 3 sends).

## What Cuebot can do

In an action, click **+ Sub-action** or **+ Trigger** and search for **Wave Link**. Channels and mixes are picked by
the name Wave Link shows, like `Music` or `Stream Mix`. Volumes are 0 (silent) to 100 (full).

### Sub-actions (do this)

| Sub-action | What it does |
| --- | --- |
| **Mute channel** | Mutes, unmutes or toggles a whole channel. **State**: Muted (the default), Not Muted or Toggle. |
| **Set channel mix mute** | Mutes a channel in only one mix, for example music off on stream but still in your headphones. |
| **Set channel volume** | Sets a channel's volume (**Volume (0-100)**, default 100). Leave **Mix** empty for the whole channel. |
| **Adjust channel volume** | Moves a channel's volume up or down: **Change (+/-)**, default `5`; use `-5` to lower it. |
| **Mute mix** / **Set mix volume** / **Adjust mix volume** | The same for a whole mix. |
| **Set channel effect state** | Switches an effect on a channel on or off. |
| **Mute input device** | Mutes your microphone itself. |
| **Set input gain** | How loud the microphone picks you up (**Gain (0-100)**, default 50). Tick **Add to current value** to go up or down by an amount. |
| **Set input gain lock state** | Locks or unlocks the gain. |
| **Set input Clipguard (stops crackling)**, **Set input low cut filter** | The microphone's built-in helpers. |
| **Set Mic/PC balance** | The balance of your voice and PC sound in your headphones (**Balance (0-100)**: 0 all mic, 100 all PC). Has **Add to current value**. |
| **Set monitored mix** | Which mix you hear in your headphones. |
| **Set main output device** | Which speakers or headphones are the main ones. |
| **Set output volume** | The volume of a speaker or headphone device. Wave Link 3 only. Has **Add to current value**. |
| **Add application to channel** | Sends a program's sound to a channel, like your game to **Game**. Leave **Application** empty for the program in front. Wave Link 3 only. |
| **Add output to device mix** | Makes an output device play a chosen mix. Wave Link 3 only. |
| **Get channel information**, **Get mix information**, **Get input device information**, **Get selected output device** | Read the current state into variables for later steps. |

The legacy sub-actions (**Mute input**, **Set input volume**, **Mute microphone**, **Set microphone gain**, **Set
output volume**, **Set filter state** and more) are for people coming from older setups. Most of them also work with
Wave Link 3. Only **Set filter bypass state** and **Set microphone output volume** need the older Wave Link 1.x/2.x.

Full details: [Wave Link sub-actions](../../reference/sub-actions/wave-link.md) and
[Wave Link (legacy) sub-actions](../../reference/sub-actions/wave-link-legacy.md).

### Triggers (when this happens)

| Trigger | Runs when | Settings |
| --- | --- | --- |
| **Connected** / **Disconnected** | Cuebot connects to Wave Link, or loses it (for example when you close Wave Link). | |
| **Channel mute changed** | A channel, or one of its mixes, is muted or unmuted. | **Channels**, **Mixes**, **State**: Any, Muted or Not muted. |
| **Channel volume changed** | A channel's volume changes. | **Channels**, **Mixes** |
| **Channel effects changed** | An effect on a channel is switched on or off, added or removed. | **Channels** |
| **Channel updated** | Anything about a channel changes (runs next to the more exact triggers). | **Channels** |
| **Mix updated** | A mix is muted, unmuted or its volume changes. | **Mixes** |
| **Input device updated**, **Input gain changed**, **DSP effects changed** | Something about your microphone changes. | **Input devices** |
| **Output device updated**, **Main output device changed**, **Output mix changed** | Something about your speakers or headphones changes. | **Output devices** (and **Mixes**) |
| **Channels changed**, **Mixes changed**, **Input devices changed** | Something was added or removed. | |
| **Focused app changed** | The program in front changes, as Wave Link 3 sees it. Wave Link 3 only. | **Applications** |
| **Create profile requested** | Wave Link 3 asks to make a new profile (for example when you plug in new Elgato gear). Wave Link 3 only. | |
| **Level meter updated** | Wave Link reports how loud things are. Off until you switch it on (see below). | **Meter** (Any, Channel, Mix, Input, Output), **Meter names**, **Minimum level (0-100)** |

Leave a box like **Channels** empty for any; type names (or ids) with commas between them to pick some.

The [Wave Link (legacy) triggers](../../reference/triggers/wave-link-legacy.md) (**Input mute changed**, **Microphone
mute changed**, **Output switched** and more) only run with Wave Link 1.x/2.x. The ones above work with both, except
**Focused app changed** and **Create profile requested** (Wave Link 3 only).

Useful variables in **Channel mute changed**: `%waveLinkChannelName%`, `%waveLinkMuted%` (true or false),
`%waveLinkScope%` (`channel` for the whole channel, `mix` for one mix) and `%waveLinkMixName%`. The reference pages list
every trigger's variables.

Full details: [Wave Link triggers](../../reference/triggers/wave-link.md).

### Level meters

Wave Link says how loud each channel is many times a second. That is a lot of events, so Cuebot ignores them until you
open the **Level meters** card and tick **Publish level meter events**. **Events per second** (1 to 30) limits how often
the **Level meter updated** trigger can run. The legacy **Input level meter changed** and **Output level meter changed**
triggers need it ticked too. Leave it off unless an action needs it.

The trigger runs with the loudest meter that matches its settings, and gives `%waveLinkLevelName%`,
`%waveLinkLevelType%`, `%waveLinkLevelLeft%`, `%waveLinkLevelRight%` and `%waveLinkLevelPeak%`. Example of a "you are
shouting" warning: **Meter** `Channel`, **Meter names** `Mic`, **Minimum level (0-100)** `90`.

## Examples

**"Music off" sign.** Make an action called *Music sign*. Add the trigger **Wave Link > Channel mute changed** with
**Channels** `Music` and **Mixes** `Stream Mix`. Add an **If** step: **Value** `%waveLinkMuted%`, **Operator** `equals`,
**Compare to** `true`. Under **True** add the OBS step **Set source visibility** to show your sign; under **False**,
the same step to hide it.

**Music down while you talk to chat.** Make an action called *Quiet music*. Add **Set channel volume** with **Channel**
`Music`, **Mix** `Stream Mix`, **Volume (0-100)** `20`. Make a second action *Loud music* with `60`. Put both on
[deck buttons](decks.md).

**Mute your mic from a controller button.** Make an action with the trigger **Controller Button** (see
[Game controllers](game-controllers.md)) and the sub-action **Mute input device** with **State** `Toggle`.

## Something wrong?

| You see | What to do |
| --- | --- |
| **Wave Link is not available on Linux** | Wave Link does not exist for Linux. Nothing to fix. |
| **Wave Link is not running (nothing answered on …)** | Open Wave Link. With **Keep looking…** ticked, Cuebot connects by itself as soon as it starts. |
| **…; retrying in 4 s** | Cuebot is waiting for Wave Link and tries again, waiting longer each time (2 seconds, then 4, up to 30 seconds). |
| **Wave Link closed the connection** | Wave Link was closed or restarted. Cuebot reconnects if **Keep looking…** is ticked. |
| **… is a Wave Link 1.x/2.x feature; the connected Wave Link 3 does not offer it.** (or **… needs Wave Link 3; …**) | That step only works with the other Wave Link. Pick a step that your Wave Link has; the step's description says which version it is for. |
| Cuebot finds the wrong program | Set **Version** to your Wave Link and type its port. Wave Link 3 usually uses a port from 1884, the older one from 1824. |

## How it works (for the curious)

Wave Link runs a small local server that Elgato's own Stream Deck plugin talks to: JSON messages over a **WebSocket**
(a connection that stays open both ways) on `127.0.0.1`, this computer only. On Windows, Wave Link 3 writes its port
into a file and Cuebot reads it (where that file is on a Mac is not known yet). Otherwise Cuebot tries ports 1884 to
1893 (Wave Link 3) and 1824 to 1834 (Wave Link 1.x/2.x) at the same time and keeps the one that answers like Wave Link.
Elgato publishes no documentation for this, so Cuebot follows what open-source tools found out. Settings are stored in
`wavelink.json` in Cuebot's data folder (see
[Where Cuebot keeps your things](../help/your-data.md#where-cuebot-keeps-your-things)).
