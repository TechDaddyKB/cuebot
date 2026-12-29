# HypeRate (heart rate)

HypeRate shows your heart rate on stream, read from a smartwatch or a chest strap through the HypeRate phone app.
Cuebot can read it live, and your heart rate becomes a value and a set of triggers. Example: when your heart rate drops
below 60 during a chill stream, Cuebot jokes "Are you still alive?" in chat.

For Pulsoid, a similar service, see [Pulsoid](pulsoid.md). Both feed the same heart-rate steps, so you can switch later
without rebuilding your actions.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › sub-page **Apps & services** › card **HypeRate**. Or press ++ctrl+k++
    and type "HypeRate".

![Connect > Apps & devices > Apps & services with the cards folded](../../assets/shots/start/connect-apps-devices-apps-services.png)

## What you need

- The HypeRate app with a working sensor. The app shows your **HypeRate ID**, a short code like `12AB`.
- A HypeRate **API key**: a secret code for programs like Cuebot. The free **Research & Indie** plan is enough
  ([hyperate.io/api](https://www.hyperate.io/api)).

## Set it up

**On the HypeRate side:**

1. Open [hyperate.io/api](https://www.hyperate.io/api).
2. Under the free **Research & Indie** plan, click **Request API Key** and fill in the form.
3. Wait for HypeRate to send you the key.

**In Cuebot:**

1. Click **Connect** in the left rail, then **Apps & devices**, then **Apps & services** in the list under it.
2. Open the **HypeRate** card.
3. Paste the key into **API key**. It shows as dots.
4. Type your ID into **HypeRate ID (e.g. 12AB)**, as the HypeRate app shows it.
5. Tick **Connect automatically on startup** if Cuebot should connect by itself every time it starts.
6. Click **Connect**. The status says "Connected to HypeRate session 12AB; waiting for heart rate data", and then
   shows your heart rate. The big number at the top right of the card shows it too, like **85 BPM**.

![The HypeRate card, not connected yet](../../assets/shots/services/card-apps-devices-hyperate.png)

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **API key** | Your HypeRate key. Saved locked (encrypted), shown as dots, hidden in every log line. | Empty ("No API key saved") |
| **HypeRate ID (e.g. 12AB)** | Whose heart rate to follow: the code shown in the HypeRate app. | Empty |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | Off |
| **Also receive "Twitch clip created" events** | Ticked: Cuebot also hears when a Twitch clip is made through HypeRate, for the **Twitch clip created** trigger. Click **Connect** again after changing it. | On |
| **Connect** / **Disconnect** | Connect now, or stop. **Disconnect** keeps your saved settings. | |

## Triggers and variables

| Trigger (under **HypeRate**) | When it runs | Settings (default) |
| --- | --- | --- |
| **Every heart rate reading** | Every new reading, about once a second. Keep the action short. | none |
| **Heart rate changed** | Your heart rate moved enough. Good for a number on screen. | **Minimum seconds between runs** (5), **Minimum change (BPM)** (1) |
| **Heart rate above threshold** | Once, when you reach a number or go higher. | **Threshold (BPM)** (120), **Reset distance (BPM)** (5) |
| **Heart rate below threshold** | Once, when you drop to a number or lower. | **Threshold (BPM)** (60), **Reset distance (BPM)** (5) |
| **Twitch clip created** | A Twitch clip was made through HypeRate (needs the clip box ticked). | none |
| **Connected** / **Disconnected** | Cuebot connects, or the connection ends. | none |

The heart-rate triggers give you `%heartRate%` (beats per minute now), `%previousHeartRate%` and `%source%`
(HypeRate). **Heart rate changed** adds `%heartRateChange%` and `%lastTriggeredHeartRate%`; the threshold triggers add
`%heartRateThreshold%`. **Twitch clip created** gives `%clipUrl%` (also as `%url%`) and `%twitchSlug%`. **Connected**
gives `%sessionId%`, the ID you watch.

**Reset distance** stops a threshold trigger firing over and over while you hover near the number. Each trigger keeps
its own memory. With threshold 60 and reset distance 5, it runs at 60, and can only run again after you went
**above** 65.

| Sub-action | What it does |
| --- | --- |
| **Heart Rate** › **Get heart rate** | Reads your latest heart rate. **Source**: **Latest** (default), **Pulsoid** or **HypeRate**. Gives `%heartRate%`, `%heartRateAvailable%`, `%heartRateSource%`, `%heartRateTime%` and `%heartRateAgeSeconds%` (`-1` when there is no reading yet). |

Your heart rate is also in the global variables `~heartRate~`, `~hyperateHeartRate~` and `~heartRateSource~` while
Cuebot runs. They are not kept after a restart. Full details: [HypeRate triggers](../../reference/triggers/hyperate.md),
[Heart Rate sub-actions](../../reference/sub-actions/heart-rate.md) and the script functions
[heartrate.get](../../reference/script-functions/heartrate.md) and
[hyperate.isConnected](../../reference/script-functions/hyperate.md).

## Examples

**Are you still alive?**

1. Make an action called "Still alive".
2. Add the trigger **HypeRate** › **Heart rate below threshold** with **Threshold (BPM)** `60`.
3. Add **Send chat message (any platform)** with `Only %heartRate% BPM... are you still alive?`

**Share HypeRate clips**

1. Check that **Also receive "Twitch clip created" events** is ticked on the HypeRate card.
2. Make an action called "Share clip" with the trigger **HypeRate** › **Twitch clip created**.
3. Add **Send chat message (any platform)** with `New clip: %clipUrl%`.

**A !heart chat command** works the same as on the [Pulsoid page](pulsoid.md#examples): **Get heart rate**, then a chat
message with `%heartRate%`.

## Something wrong?

| You see | What to do |
| --- | --- |
| "Enter your HypeRate API key first." | Paste the key, then click **Connect**. |
| "Enter your HypeRate ID (shown in the HypeRate app) first." | Type the ID from the HypeRate app. |
| "HypeRate rejected the API key. Check it and click Connect." | The key is wrong or no longer valid. Copy it again from HypeRate's email. Cuebot does not try again by itself after this. |
| "HypeRate refused to join session '...' (...). Check the ID." | The ID is wrong. Copy it again from the HypeRate app, then click **Connect**. Cuebot does not try again by itself after this. |
| Connected, but the number stays at **— BPM** | HypeRate gets no readings: check your watch or strap and the HypeRate app, and check the ID. HypeRate does not always say when an ID is wrong. |
| Heart rate works, but clips never arrive | Check the box is ticked, then look in Cuebot's log for "Could not join the clips channel". The clip events are not in HypeRate's public documentation, so they may stop without notice. |
| **Reconnecting in ...** | The connection dropped. Cuebot tries again by itself. If it keeps happening, untick **Also receive "Twitch clip created" events** and click **Connect**: HypeRate no longer describes those events. |

!!! warning "Not checked yet"
    HypeRate is checked by Cuebot's own tests only, built from HypeRate's documentation. It has not been tried with a
    real heart-rate sensor yet. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot opens a websocket (an always-open line) to HypeRate and joins your ID's channel. It sends a small "still here"
message every 15 seconds, as [HypeRate asks](https://github.com/HypeRate/HypeRate-Websocket-API), and reconnects when
the line closes. HypeRate wants the key in the
web address, so Cuebot hides it from every log line. Settings are stored in `integrations.json` in your
[profile folder](../help/your-data.md), with the key locked.
