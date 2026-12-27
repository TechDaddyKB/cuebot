# Pulsoid (heart rate)

Pulsoid reads your heart rate from a chest strap, a smartwatch or an armband and sends it over the internet. Cuebot can
read it live, and your heart rate becomes a value and a set of triggers. Example: when your heart rate goes over 130
during a horror game, Cuebot posts "Calm down!" in chat and shows a shaking heart on screen.

For HypeRate, a similar service, see [HypeRate](hyperate.md). Both feed the same heart-rate steps, so you can switch
later without rebuilding your actions.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › sub-page **Apps & services** › card **Pulsoid**. Or press ++ctrl+k++
    and type "Pulsoid".

![Connect > Apps & devices > Apps & services with the cards folded](../../assets/shots/start/connect-apps-devices-apps-services.png)

## What you need

- A heart-rate sensor that works with Pulsoid, set up in the Pulsoid app.
- A Pulsoid **access token**: a secret code that lets Cuebot read your heart rate. You need **Pulsoid BRO** (paid, or
  its free trial) to make one ([Pulsoid: manual token issuing](https://docs.pulsoid.net/access-token-management/manual-token-issuing)).

## Set it up

**On the Pulsoid side:**

1. Open [pulsoid.net/ui/keys](https://pulsoid.net/ui/keys) while signed in to Pulsoid.
2. Create a new token. It must be allowed to read your heart rate (`data:heart_rate:read`).
3. Copy the token.

**In Cuebot:**

1. Click **Connect** in the left rail, then **Apps & devices**, then **Apps & services** in the list under it.
2. Open the **Pulsoid** card.
3. Paste the token into **Access token**. It shows as dots, and the line under it shows that a token is saved, with
   most of it hidden.
4. Tick **Connect automatically on startup** if Cuebot should connect by itself every time it starts.
5. Click **Connect**. The status says "Connected to Pulsoid; waiting for heart rate data".
6. Put your sensor on. The big number at the top right of the card shows your heart rate, like **85 BPM** (beats per
   minute), and the status says "Connected to Pulsoid: 85 BPM".

![The Pulsoid card, not connected yet](../../assets/shots/services/card-apps-devices-pulsoid.png)

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Access token** | Your Pulsoid token. Saved locked (encrypted), shown as dots, never put in a web address or the log. | Empty ("No token saved") |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | Off |
| **Use the legacy v1 realtime endpoint** | Only tick this if the normal connection does not work. It uses Pulsoid's older way of sending your heart rate (Pulsoid calls it "Legacy"). | Off |
| **Connect** / **Disconnect** | Connect now, or stop. **Disconnect** keeps your saved settings. | |

## Triggers and variables

| Trigger (under **Pulsoid**) | When it runs | Settings (default) |
| --- | --- | --- |
| **Every heart rate reading** | Every new reading, about once a second. Keep the action short. | none |
| **Heart rate changed** | Your heart rate moved enough. Good for a number on screen. | **Minimum seconds between runs** (5), **Minimum change (BPM)** (1) |
| **Heart rate above threshold** | Once, when you reach a number or go higher. | **Threshold (BPM)** (120), **Reset distance (BPM)** (5) |
| **Heart rate below threshold** | Once, when you drop to a number or lower. | **Threshold (BPM)** (60), **Reset distance (BPM)** (5) |
| **Connected** / **Disconnected** | Cuebot connects, or the connection ends. | none |

The heart-rate triggers give you `%heartRate%` (beats per minute now), `%previousHeartRate%` and `%source%` (Pulsoid).
**Heart rate changed** adds `%heartRateChange%` and `%lastTriggeredHeartRate%` (the rate the last time this trigger
ran); the threshold triggers add `%heartRateThreshold%`.

**Reset distance** stops a threshold trigger firing over and over while you hover near the number. Each trigger keeps
its own memory. With threshold 120 and reset distance 5, it runs at 120, and can only run again after you dropped
**below** 115.

| Sub-action | What it does |
| --- | --- |
| **Heart Rate** › **Get heart rate** | Reads your latest heart rate. **Source**: **Latest** (default), **Pulsoid** or **HypeRate**. Gives `%heartRate%`, `%heartRateAvailable%`, `%heartRateSource%`, `%heartRateTime%` (when it was measured) and `%heartRateAgeSeconds%` (how old it is; `-1` when there is no reading yet). |

Your heart rate is also in the global variables `~heartRate~`, `~pulsoidHeartRate~` and `~heartRateSource~` while Cuebot
runs. They are not kept after a restart. Full details:
[Pulsoid triggers](../../reference/triggers/pulsoid.md), [Heart Rate sub-actions](../../reference/sub-actions/heart-rate.md)
and the script functions [heartrate.get](../../reference/script-functions/heartrate.md) and
[pulsoid.isConnected](../../reference/script-functions/pulsoid.md).

## Examples

**A !heart chat command**

1. Make an action called "Heart command" with a [chat command](../chat/commands.md) `!heart`.
2. Add the sub-action **Get heart rate** (Source **Latest**).
3. Add **Send chat message (any platform)** with `My heart is at %heartRate% BPM.`

**Calm down!**

1. Make an action called "Calm down".
2. Add the trigger **Pulsoid** › **Heart rate above threshold** with **Threshold (BPM)** `130`.
3. Add a chat message `Whoa, %heartRate% BPM! Breathe...` and a sound.

**Heart rate on screen**

1. Make an action called "Heart rate text".
2. Add the trigger **Pulsoid** › **Heart rate changed** (leave 5 seconds and 1 BPM).
3. Add **OBS** › **Set text** for a text source, with `%heartRate% BPM`.

You can also move your VTube Studio model with it: see [VTube Studio](../apps/vtuber/vtube-studio.md).

## Something wrong?

| You see | What to do |
| --- | --- |
| "Enter your Pulsoid access token first (pulsoid.net → Account → Tokens)." | Paste the token (made at [pulsoid.net/ui/keys](https://pulsoid.net/ui/keys)), then click **Connect**. |
| "Pulsoid rejected the access token (expired or revoked?). Paste a new one and click Connect." | Make a new token on pulsoid.net and paste it. Cuebot does not try again by itself after this. |
| "Pulsoid refused the connection: the token needs the data:heart_rate:read scope." | Make a new token and tick the heart-rate read permission. |
| You cannot make a token on pulsoid.net | Making tokens needs Pulsoid BRO (or its trial). |
| Connected, but the number stays at **— BPM** | Pulsoid gets no readings: check your sensor and the Pulsoid app. Readings of 0 (no skin contact) are ignored. |
| **Reconnecting in ...** | The connection dropped. Cuebot tries again by itself. |

!!! warning "Not checked yet"
    Pulsoid is checked by Cuebot's own tests only, built from Pulsoid's documentation. It has not been tried with a
    real heart-rate sensor yet. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot opens a websocket (an always-open line) to Pulsoid
([Pulsoid: read data via WebSocket](https://docs.pulsoid.net/heart-rate-and-sensor-data/read-data-via-websocket-v2))
and sends the token in a header, so it never appears in a web address or a log. Readings from 1 to 299 BPM are used;
anything else is ignored. Settings are stored in `integrations.json` in your [profile folder](../help/your-data.md),
with the token locked.
