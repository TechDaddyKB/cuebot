# Crowd Control

Crowd Control lets viewers change your game while you play: they spend coins to spawn an enemy, flip the screen or
give you a speed boost. Cuebot listens to your Crowd Control account, and each effect, coin purchase and game session
becomes a trigger. Example: a viewer sends "Spawn Creeper", and Cuebot plays a hiss sound and thanks them in chat.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › sub-page **Apps & services** › card **Crowd Control**. Or press
    ++ctrl+k++ and type "Crowd Control".

![Apps & services with Crowd Control open and the other apps listed by name](../../assets/shots/services/connect-apps-devices-apps-services.png)

## What you need

- The [Crowd Control](https://crowdcontrol.live) app, set up for your game.
- Your private **overlay URL** from the Crowd Control app. It is the same link Crowd Control's own overlay uses, and
  it ends in `?key=...`. No sign-in is needed.

## Set it up

**In the Crowd Control app:**

1. Open **Overlays & Assets**.
2. Open **Effects Overlay** and click **Customize**.
3. Click **Copy Private Overlay URL**.

**In Cuebot:**

1. Click **Connect** in the left rail, then **Apps & devices**, then **Apps & services** in the list under it.
2. Open the **Crowd Control** card.
3. Paste the link into **Overlay URL**. It stays hidden as dots.
4. Tick **Connect automatically on startup** if Cuebot should connect by itself every time it starts.
5. Click **Connect**. The status says "Connected to Crowd Control; waiting for effects".
6. Start a Crowd Control session in your game. **Game session:** on the card shows the game, **Timed effects:** shows
   the lasting effects running now, and **Last event:** shows the newest effect.

![The Crowd Control card, not connected yet, with the test event list](../../assets/shots/services/card-apps-devices-crowd-control.png)

!!! warning "Treat the link like a password"
    Anyone with your overlay URL can watch your Crowd Control activity. Do not show it on stream.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Overlay URL** | Your private overlay link (or just the key from its end). Saved locked (encrypted). | Empty ("No Overlay URL saved") |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | Off |
| **Connect** / **Disconnect** | Connect now, or stop. | |
| **Game session:** | The game of the session that is running. Cuebot only knows sessions that start while it is connected. | "No game session seen since connecting" |
| **Timed effects:** | Lasting effects running now, like "slow motion for 30 seconds". | "No timed effects running" |
| **Last event:** | The newest event Cuebot heard. | "No event yet" |
| Test list + **Send test event** | Makes a pretend event inside Cuebot only, so you can try your actions. Pick effectRequest, **effectSuccess**, effectFailure, effectRefund, timedEffectStarted, timedEffectUpdated, timedEffectEnded, coinExchange, gameSessionStart or gameSessionEnd. There is no test for **Effect retry** or a paused session. Nothing is sent to Crowd Control. | effectSuccess |

## Triggers and variables

| Trigger (under **Crowd Control**) | When it runs |
| --- | --- |
| **Effect request** | A viewer asks for an effect, before it happens. |
| **Effect success** | The effect worked in your game. The best one for reactions. |
| **Effect failure** | The effect could not happen (`%temporary%` is True when it may work later). |
| **Effect refunded** | The viewer got their coins back. |
| **Effect retry** | You asked Crowd Control to try an effect again. |
| **Timed effect started** / **Timed effect ended** / **Timed effect update (paused / resumed)** | A lasting effect starts, ends, pauses or resumes. |
| **Coin exchange** | Someone got coins, bought or free. |
| **Game session start** / **Game session end** / **Game session paused / resumed** | You start, stop or pause a Crowd Control session. |
| **Connected** / **Disconnected** | Cuebot connects, or the connection ends. |

Settings that narrow a trigger down:

| Trigger | Setting | Default |
| --- | --- | --- |
| Every effect and timed-effect trigger | **Effects**: effect names or ids, with commas, like `Spawn Creeper` | Empty (any) |
| | **Games**: game names or ids, with commas | Empty (any) |
| | **Minimum price (coins)** | 0 |
| **Coin exchange** | **Coin type**: **Any**, paid or free | Any |
| | **Minimum coins** | 0 |
| **Game session start** | **Games** | Empty (any) |
| **Game session paused / resumed** | **Paused**: **Either way**, **Turned on** (paused) or **Turned off** (resumed) | Either way |

The effect triggers give you `%user%` ("Anonymous" if hidden; also `%userName%`), `%userId%`, `%userPlatform%`,
`%anonymous%`, `%effectName%`, `%effectId%`, `%effectDescription%`, `%price%` (in coins), `%unitPrice%`,
`%quantity%`, `%gameName%`, `%gameId%`, `%gamePackName%`, `%message%`, `%parameters%` (the viewer's choices, like a
colour) and `%isTest%`. Timed effects add `%status%` (Begin, Pause, Resume or End) and `%timeRemainingSeconds%`. Coin
exchanges give `%coinType%` (paid or free), `%amount%`, `%bonus%` and `%source%`. The full list is on the reference
page.

Successful effects go into the activity feed as redemptions ("CozyCass redeemed Spawn Creeper", "150 coins"), so they
reach the credits. Coins are not money, so they never add time to a [subathon timer](subathon-timers.md) by themselves.

| Sub-action | What it does |
| --- | --- |
| **Crowd Control** › **Get session** | Saves the current session in variables: `%ccConnected%`, `%ccSessionActive%`, `%ccSessionPaused%`, `%ccGameSessionId%`, `%ccGameName%`, `%ccGamePackName%`, `%ccSessionStarted%`, `%ccTimedEffectCount%` and `%ccTimedEffects%` (the names of the running lasting effects). |
| **Crowd Control** › **Send test event** | Makes a pretend event from an action. **Event**: the same list as on the card (default effectSuccess). |

Full details: [Crowd Control triggers](../../reference/triggers/crowd-control.md),
[Crowd Control sub-actions](../../reference/sub-actions/crowd-control.md) and the script functions
[crowdcontrol.*](../../reference/script-functions/crowdcontrol.md).

Cuebot can listen, but it cannot send effects, answer them or start a session. That needs an app
registered with Crowd Control, with its own sign-in, and Cuebot does not have one.

## Examples

**Thank for every effect**

1. Make an action called "CC thanks".
2. Add the trigger **Crowd Control** › **Effect success**.
3. Add **Send chat message (any platform)** with `%user% sent %effectName%! Thanks for the %price% coins.`
4. Pick **effectSuccess** and click **Send test event** on the card to try it.

**A sound for one effect**

1. Make an action called "Creeper hiss".
2. Add the trigger **Crowd Control** › **Effect success** and type `Spawn Creeper` into **Effects**.
3. Add a sound sub-action with a hiss.

**!effects command**

1. Make an action with a [chat command](../chat/commands.md) `!effects`.
2. Add **Crowd Control** › **Get session**.
3. Add a chat message `Playing %ccGameName%. Running now: %ccTimedEffects%`.

## Something wrong?

| You see | What to do |
| --- | --- |
| "Paste your Crowd Control Overlay URL first." or "No Overlay URL saved" | Paste the link, then click **Connect**. |
| "That URL has no overlay key. In the Crowd Control app open Overlays & Assets and copy your overlay URL (it ends in ?key=...)." | You copied a link without the key part. Use **Copy Private Overlay URL** (see above). |
| "That does not look like a Crowd Control overlay URL or key." | Copy the link again from **Overlays & Assets**. |
| "Crowd Control refused the overlay key. Copy your Overlay URL again from the Crowd Control app (Overlays & Assets) and click Connect." | The key is wrong or was renewed. Copy it again. Cuebot does not retry a refused key by itself. |
| **Reconnecting in ...** | The connection dropped (Crowd Control also closes every connection after 2 hours). Cuebot reconnects by itself. |
| **Game session:** "No game session seen since connecting" | Cuebot only knows about sessions that start while it is connected. Start (or restart) the session in Crowd Control. |

!!! warning "Partly checked"
    Crowd Control answered Cuebot for real. But no real effect bought by a viewer has come in yet. See
    [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot opens a websocket (an always-open line) to Crowd Control's PubSub server
([Crowd Control: sockets](https://developer.crowdcontrol.live/sockets/)) and subscribes with the key from your overlay
link, just like Crowd Control's own overlay. Crowd Control closes quiet connections after 10 minutes, so Cuebot sends a
ping every 8 minutes and reconnects when the answer is missing. It also starts a new connection a little before the 2 hours
are over. The link is stored locked in `integrations.json` in
your [profile folder](../help/your-data.md).
