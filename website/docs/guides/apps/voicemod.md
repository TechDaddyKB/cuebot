# Voicemod

**Voicemod** is a voice changer: it makes you sound like a robot, a monster or a chipmunk, and it has a soundboard.
Cuebot can switch voices, turn the voice changer on and off, play soundboard sounds and more, and start an action when
you change something in Voicemod. For example: a channel point reward gives you a random silly voice for one minute.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › **Apps & services** (listed under
    **Apps & devices** on the left) › card **Voicemod**. Or press ++ctrl+k++ and type "Voicemod".

![Connect > Apps & devices > Apps & services, with the Voicemod card under VTube Studio](../../assets/shots/devices/connect-apps-devices-apps-services.png)

## What you need

- **Windows** with the **Voicemod** desktop app. Voicemod also has a Mac app, but Voicemod only describes its control
  connection for the Windows app, and nobody has tried it with Cuebot on a Mac. On Linux there is no Voicemod.
- A Voicemod **client key**: a secret code that lets another program control Voicemod. Voicemod hands these out on
  request through its developer program: fill in the form on
  [Voicemod's Control API getting-started page](https://control-api.voicemod.net/getting-started/), and they send you
  the key by email. That can take a few days. Cuebot cannot come with a key of its own.
- This is Voicemod's **official, documented** way for other programs to control it (the **Control API**).

## Set it up

1. Ask Voicemod for a client key (see above) and wait for their email.
2. Open the Voicemod app.
3. In Cuebot click **Connect** on the left edge, then **Apps & devices**, then **Apps & services** in the list under it.
   Open the **Voicemod** card.
4. Paste your key into the box that says **Client key (API key)**. It stays hidden: below the box Cuebot says **Saved
   client key: …** with only dots and, for a long key, its last four characters (or **No client key saved**).
5. Leave **Port (0 = automatic)** on `0`. (A **port** is the door number an app listens on. Voicemod uses one of a few
   known doors, starting with 59129, and Cuebot tries them all.)
6. Click **Connect**. Tick **Connect automatically on startup** if Cuebot should connect every time it opens.

![The Voicemod card, not connected yet](../../assets/screens/card-voicemod.png)

**How you know it worked:** the status says **Connected to Voicemod on port …**, and **Current voice:** shows the
voice Voicemod uses now, with a line under it saying which switches are on. Pick a voice in the **Voice** list and click
**Select voice** to try it. **Random voice** and **Toggle voice changer** work right away too. (**Random voice** picks
from all voices, which needs Voicemod Pro; see below.)

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Client key (API key)** | The key Voicemod emailed you. Hidden once saved. | Empty |
| **Port (0 = automatic)** | Voicemod's port. `0` tries the known ones. Type a number only if you changed Voicemod's port. | 0 |
| **Connect automatically on startup** | Connects when Cuebot opens. | Unticked |
| **Connect** / **Disconnect** | Connects or disconnects now. | |
| **Voice** + **Select voice**, **Random voice**, **Toggle voice changer** | Try things right from the card. | |

When Voicemod is closed, Cuebot keeps trying by itself: the status then says **Voicemod not reachable (…); retrying in
…** or **Reconnecting in …**.

## What Cuebot can do

In an action, click **+ Add step** or **+ Add trigger** and search for **Voicemod**. Voices and sounds are picked by the
name Voicemod shows, like `Robot`.

### Sub-actions (do this)

| Sub-action | What it does |
| --- | --- |
| **Select voice** | Switches to a voice. You only hear it while the voice changer is on. **Voice (name or id)**. Gives `%voicemodVoiceName%` and `%voicemodVoiceId%`. |
| **Select random voice** | Switches to a random voice. You only hear it while the voice changer is on. **From**: **All voices (Voicemod Pro)** (the default), **Free voices**, **Favourite voices** or **My custom voices**. **All voices needs Voicemod Pro**: with free Voicemod, pick **Free voices**. |
| **Set voice changer state** | Turns the voice changer on or off (off means your normal voice). |
| **Hear myself on/off** | Lets you hear your own changed voice in your headphones, or not. |
| **Set background effect state** | Turns the voice's background sounds on or off. |
| **Set microphone mute state** | Mutes or unmutes your microphone in Voicemod. **Microphone**: Switch, Mute or Unmute. |
| **Play sound** | Plays a sound from your Voicemod soundboard. **Sound (name)**. Gives `%voicemodSoundName%`. |
| **Stop all sounds** | Stops every soundboard sound that is playing. |
| **Set censor beep** | Starts Voicemod's bleep sound (**Beep** `On`, the default) and stops it (`Off`), like holding Voicemod's censor key. It does not listen for bad words: it beeps until you turn it off. Handy to bleep a word yourself. |
| **Get current voice** | Reads the current voice into `%voicemodVoiceName%` and `%voicemodVoiceId%`. |
| **Get voices** | Reads the voice list into `%voicemodVoices%`, `%voicemodVoiceCount%` and `%voicemodVoicesJson%`. Tick **Only favorites** for just your favourites. |
| **Get sounds** | Reads the sound list into `%voicemodSounds%` and `%voicemodSoundCount%`. |

The on/off steps have a **State** list: **Switch (on if off, off if on)** (the default), **Turn on** and **Turn off**.
Voicemod itself can only flip these switches, so Cuebot first asks Voicemod how it is set, then flips it only when
needed.

Full details: [Voicemod sub-actions](../../reference/sub-actions/voicemod.md).

### Triggers (when this happens)

They run for changes made in Voicemod itself too, not only by Cuebot.

| Trigger | Runs when | Settings and variables |
| --- | --- | --- |
| **Voice changed** | You switch to another voice. | **Voices** (empty for any). `%voiceName%`, `%voiceId%`, `%previousVoiceName%`, `%previousVoiceId%`. |
| **Voice changer toggled** | The voice changer is turned on or off. | **State**: Either way, Turned on or Turned off. `%enabled%` (true or false). |
| **Hear myself toggled** | "Hear my voice" is turned on or off. | **State**, `%enabled%`. |
| **Background effects toggled** | The background sounds are turned on or off. | **State**, `%enabled%`. |
| **Microphone mute toggled** | Your microphone is muted or unmuted in Voicemod. | **State**: Either way, Muted or Unmuted. `%muted%`. |
| **Soundboard muted for me toggled** | You mute or unmute the soundboard for your own ears in Voicemod. | **State**, `%enabled%`. |
| **Soundboard changed** | You pick another soundboard, or its list of sounds changes. | `%soundCount%`, `%soundboard.name%`. |
| **License changed** | Your Voicemod licence changes (for example free or Pro). | `%licenseType%`. |
| **Connected** / **Disconnected** | Cuebot connects to Voicemod, or loses it (for example when you close Voicemod). | |

Full details: [Voicemod triggers](../../reference/triggers/voicemod.md).

## Examples

**Random voice for a minute.** Make an action called *Silly voice*. Add the trigger **Twitch > Channel point reward**
for your reward. Add **Set voice changer state** with **State** `Turn on`; then **Select random voice** with **From** `Free voices` (or `All voices (Voicemod Pro)` if you have
Pro); then **Delay** with **Milliseconds** `60000`; then **Set voice changer state** with **State** `Turn off`, so you
sound like yourself again.

**Show the voice name on stream.** Make an action with the trigger **Voice changed**. Add the OBS step **Set text**
with `Voice: %voiceName%` on a text source in your scene.

**Soundboard from chat.** Make an action with a chat command like `!airhorn` and the sub-action **Play sound** with the
name of your airhorn sound.

## Something wrong?

| You see | What to do |
| --- | --- |
| **Enter your Voicemod Control API client key first.** | Paste your key into **Client key (API key)**, then click **Connect**. |
| **Voicemod rejected the client key (…). Check the key and click Connect.** | The key is wrong or not valid any more. Copy it again from Voicemod's email, without spaces. |
| **Voicemod not reachable (…); retrying in …** | Open the Voicemod app. Cuebot keeps trying and connects by itself. If you changed Voicemod's port, type it in **Port (0 = automatic)**. |
| **Random voice** or **Select random voice** does nothing | With free Voicemod, **All voices** needs Pro. Use **Select random voice** with **From** `Free voices`. (Cuebot says **Random voice selected.** either way, because Voicemod sends no answer.) |
| A step chose a voice, but you still sound normal | Voicemod's voice changer is off. Add **Set voice changer state** with **State** `Turn on` before the step. Cuebot does not turn it on by itself, but says so in the action's **History** and in the log. |
| A constant beep over your voice | A **Set censor beep** step turned the beep on. Run it again with **Beep** `Off`. |
| **Voicemod has no voice named '…'.** | Type the voice's name exactly as Voicemod shows it, or use its ID. |
| **Voicemod has no sound named '…'.** | Type the sound's name as your soundboard shows it. |
| **Voicemod did not answer … in time.** | Voicemod is busy or stuck. Restart Voicemod, then click **Connect**. |

!!! note "Tried with a real Voicemod"
    Voicemod was tried for real. Whether **All voices** does anything on a free Voicemod account was not
    checked. See [What's experimental](../help/experimental.md) for what has been checked.

## How it works (for the curious)

Voicemod's **Control API** is a local server on your computer that talks over a **WebSocket** (a connection that stays
open both ways); Voicemod documents it in its [API reference](https://control-api.voicemod.net/api-reference/). Cuebot
tries Voicemod's known ports one after another, starting with 59129, and remembers the one that worked for next time.
The first thing it sends is your client key. Your key is stored in `integrations.json` in Cuebot's data folder (see
[Where Cuebot keeps your things](../help/your-data.md#where-cuebot-keeps-your-things)) and is never written to the log.
