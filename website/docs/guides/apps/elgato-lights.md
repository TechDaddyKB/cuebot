# Elgato lights

Elgato's **Key Light**, **Key Light Air**, **Key Light Mini**, **Ring Light** and **Light Strip** are lamps you control
over your home network. Cuebot can turn them on and off, change how bright they are, how warm or cool the light is,
and the colour of a Light Strip. It can also start an action when someone changes a light. For example: when a raid
comes in, flash your Light Strip red for a few seconds.

!!! tip "Where to find it"
    **Apps** (left rail; the list then says **Integrations**) › **Apps & devices** › **Lights & cameras** (listed under
    **Apps & devices** on the left) › card **Lights (Control Center)**. Or press ++ctrl+k++ and type "lights".

![Connect > Apps & devices > Lights & cameras with the Lights (Control Center) card open](../../assets/shots/devices/apps-apps-devices-lights-cameras.png)

You do not need Elgato's **Control Center** app. Cuebot talks to each light straight over your network. Control Center
can stay open next to Cuebot if you like it.

!!! warning "Experimental: an unofficial way in"
    Elgato does not publish how other programs can talk to its lights. Cuebot uses what other people found out by
    studying the lights, so an Elgato firmware update could change it and stop it working. It has also only been
    checked by Cuebot's own tests, with a pretend light: nobody has tried a real light yet, or finding lights on a real
    home network. Please try it before you rely on it on stream. See [What's experimental](../help/experimental.md).

## What you need

- One or more Elgato **Wi-Fi** lights, already set up on your Wi-Fi (with Elgato's Control Center or phone app, once).
  Lights that only plug in by USB are not on your network, so Cuebot cannot reach them.
- The light and your computer on the **same home network**.
- **Windows, Linux or macOS.** It works the same on all three.
- Nothing else: no account, no key, no password.

## Set it up

1. Switch your lights on at the wall, so they are on your network.
2. In Cuebot click **Apps** on the left edge, then **Apps & devices**, then **Lights & cameras** in the list under it.
   Open the first card, **Lights (Control Center)**.
3. Leave **Find lights automatically (mDNS)** ticked. (**mDNS** is the way devices on a home network say "I am here"
   to each other.)
4. Click **Start**. Cuebot looks for lights and lists each one it finds, with its name, kind of light and address.
   While it runs, it looks for new lights by itself every 60 seconds. Click **Search now** to look right away, for
   example after you switched on another light.
5. Click **Identify** next to a light. That light blinks, so you know which one it is.
6. Tick **Start on startup** if Cuebot should start talking to your lights every time it opens.

![The Lights (Control Center) card before any light is found](../../assets/screens/card-lights-control-center.png)

**How you know it worked:** the status line says **Connected** and how many lights are reachable (like
`2 lights reachable`), and each light row says **Online**.

Each light row shows `<kind of light> · <address>:<port>` (plus `· added by hand` for lights you typed in) and
**Online**, **Offline** or **Offline (…)** with the reason. On the row you can:

| Control | What it does |
| --- | --- |
| **On** / **Off** switch | Turns the light on or off. |
| **Brightness** slider | Sets the brightness. |
| **Temperature (K)** slider | Sets how warm or cool the white light is. A Light Strip has no such slider. |
| **Identify** | Makes the light blink, so you know which one it is. |
| **Remove** | Takes the light off Cuebot's list. The light itself is not changed. |

The card has no colour control: a Light Strip's colour is only set from an action (**Set Color (Light Strip)**, below).

### Type the address instead

Some routers block the "I am here" messages, so Cuebot finds nothing. Then add the light by hand:

1. Find the light's **IP address**: its number on your network, like `192.168.1.40`. Elgato's Control Center app shows
   it in the light's settings, and so does your router's list of devices.
2. Type it in the box **IP address, e.g. 192.168.1.40 (or host:port)** and click **Add light**.

Cuebot remembers each light by its serial number. So if your router later gives the light a new address, Cuebot
follows it when it finds the light again. A light you add by hand shows **added by hand** in its row.

!!! tip "Give your router a fixed address for the light"
    If you add lights by hand and your router hands out new addresses now and then, tell the router to always give the
    light the same address (often called a "DHCP reservation"). Then the address you typed keeps working.

### Removing a light

**Remove** takes a light off the list, and Cuebot's searches then leave it out, whether it was found or added by hand.
To get it back, type its address and click **Add light**.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Start on startup** | Cuebot starts talking to your lights by itself when it opens. | Unticked |
| **Find lights automatically (mDNS)** | Cuebot looks for lights on your network (when you click **Start**, then every 60 seconds, and when you click **Search now**). Untick it if you only add lights by hand. | Ticked |
| **Poll every … seconds** | Lights cannot tell Cuebot when something changes, so Cuebot asks them every few seconds (0.5 to 60, in steps of 0.5). Lower notices changes sooner; higher is calmer. | 2.0 |
| **Start** / **Stop** / **Search now** | Starts or stops talking to your lights (they stay as they are), or looks for new lights right now. | |
| **IP address…** box and **Add light** | Adds a light by its address. `host:port` also works. | |

## What Cuebot can do

### Sub-actions (do this)

In an action, click **+ Sub-action** and search for **Elgato Control Center**.

| Sub-action | What it does | Settings (default) |
| --- | --- | --- |
| **Set Power State** | Turns a light on, off, or flips it. | **State**: On, Off or Toggle (Toggle). |
| **Set Brightness** | Sets brightness. | **Brightness (0-100 %)** (50); **Add to current value** (unticked): tick it to go up or down by an amount instead, like `-10`. |
| **Set Colour Warmth** | Sets how warm (orange) or cool (blue) the white light is. | **Temperature (K)** (4500): 2900 (warm) to 7000 (cool). Numbers between 1000 and 2900 count as 2900, numbers above 7000 as 7000. The light's own units, 143 to 344, work too. **Add to current value** (unticked). |
| **Set Color (Light Strip)** | Sets the colour of a colour light. | **Hue (0-360)** (0) goes round the colour wheel: 0 red, 120 green, 240 blue. **Saturation (0-100)** (100): 0 is white, 100 is full colour. A Key Light has no colour; it just ignores this step. |
| **Make Light Blink** | Makes the light blink for a moment, like **Identify** on the card. | |
| **Get Light Info** | Reads a light's settings into variables for later steps. | Pick one light in **Device**: with **All**, only the first light is read. |

Every one of them has a **Device** box. Type a light's name, serial number, IP address or `address:port`, several with
commas, or leave **All** (the default) for every light.

After each step (not only **Get Light Info**) these variables hold the state of the first light it changed:
`%deviceName%`, `%deviceId%` (the serial number), `%productName%`, `%serialNumber%`, `%firmwareVersion%`,
`%ipAddress%`, `%port%`, `%online%`, `%on%`, `%powerState%` (On/Off), `%brightness%`, `%temperature%` (in Kelvin),
`%temperatureRaw%` (the light's own units), `%hue%` and `%saturation%`. `%elgatoLightCount%` says how many lights the
step reached.

Full details: [Elgato Control Center sub-actions](../../reference/sub-actions/elgato-control-center.md).

### Triggers (when this happens)

In an action, click **+ Trigger** and search for **Elgato Control Center**. They run for changes made anywhere: in
Cuebot, in Control Center, in Elgato's phone app or with a Stream Deck. Cuebot notices power, brightness, warmth and
colour at the next check (every 2 seconds by default), and names and the light's own settings within about 30 seconds.

| Trigger | Runs when | Extra variables |
| --- | --- | --- |
| **Device Powered On** / **Device Powered Off** | A light is turned on, or off. | `%oldPowerState%` |
| **Device Power State Changed** | A light is turned on or off (either way). | `%oldPowerState%` |
| **Brightness Changed** | The brightness changes. | `%oldBrightness%` |
| **Colour Warmth Changed** | The colour warmth changes. | `%oldTemperature%` (Kelvin) |
| **Color Changed (Light Strip)** | The colour of a colour light changes. | `%oldHue%`, `%oldSaturation%` |
| **Device Added** / **Device Removed** | Cuebot finds a new light, or you remove one from the list. | |
| **Device Renamed** | You rename a light in Control Center (noticed within about 30 seconds). | `%oldDeviceName%` |
| **Device Configuration Changed** | The light's own settings change, like what it does when it gets power (noticed within about 30 seconds). | `%settings%`, `%oldSettings%` |
| **Light Lost Connection** / **Light Back Online** | A light stops answering (two missed checks in a row), or answers again. | |

Every trigger also gives the light's variables listed under the sub-actions, like `%deviceName%` and `%brightness%`.

Each trigger has a **Devices** box: leave it empty for every light, or type names, serial numbers or IP addresses
with commas between them.

Full details: [Elgato Control Center triggers](../../reference/triggers/elgato-control-center.md).

Scripts can use the `elgato.lights.*` functions, including renaming a light: see
[Elgato script functions](../../reference/script-functions/elgato.md).

## Examples

**Light on when you go live.** Make an action called *Lights on*. Add the trigger **Twitch > Stream online**. Add
the sub-action **Elgato Control Center > Set Power State** with **Device** `All` and **State** `On`, then **Set
Brightness** with **Brightness (0-100 %)** `70`.

**Red flash for a raid (Light Strip).** Make an action called *Raid flash*. Add the trigger **Twitch > Raid**. Add
these sub-actions:

1. **Get Light Info** with **Device** `Light Strip` (your strip's name), so `%hue%` and `%saturation%` hold its colour
   now.
2. **Set variable** with **Variable name** `oldHue` and **Value** `%hue%`, and another **Set variable** with
   **Variable name** `oldSat` and **Value** `%saturation%`. This keeps the old colour safe: the next step writes the
   new colour into `%hue%` and `%saturation%`.
3. **Set Color (Light Strip)** with **Device** `Light Strip`, **Hue (0-360)** `0` and **Saturation (0-100)** `100`
   (red).
4. **Delay** with **Milliseconds** `5000` (5 seconds).
5. **Set Color (Light Strip)** with **Device** `Light Strip`, **Hue (0-360)** `%oldHue%` and **Saturation (0-100)**
   `%oldSat%`, to put the old colour back.

**Brightness up and down from chat or a deck.** Make two actions, *Brighter* and *Darker*. In each, add **Set
Brightness** with **Add to current value** ticked: `10` in one, `-10` in the other. Start them from a
[deck button](decks.md), a [Stream Deck key](stream-deck.md) or a chat command.

## Something wrong?

| You see | What to do |
| --- | --- |
| **No lights found yet (searching with mDNS)** | Your network may block the "I am here" messages (guest Wi-Fi and some mesh routers do). Add the light by its IP address. Check the light is switched on and on the same network as your computer. |
| **No lights added** | **Find lights automatically (mDNS)** is unticked and you have not added a light. Tick it, or add a light by its address. |
| **No new lights found.** after **Search now** | Same as above. Lights Cuebot already knows are not listed again. |
| **1 of 2 lights reachable** | One light does not answer. Look for the row that says **Offline**. |
| **Offline** or **Offline (…)** next to a light | The light does not answer: no power, weak Wi-Fi, or a new IP address. Switch it on, then click **Search now**, or remove it and add it again with its new address. |
| **None of 2 lights is answering; retrying** | No light answers at all. Check the computer is on the same network (not a VPN or guest network). |
| **No Elgato lights are known yet.** | A step ran before Cuebot knows any light. Click **Start** on the card (or tick **Start on startup**). |
| **No Elgato light matches '…'.** | The **Device** box in a step has a name that no light has. Use the name shown on the card, or **All**. |
| **This light has no colour temperature (a Light Strip in colour mode?). Use Set Color.** | You used **Set Colour Warmth** on a light that only does colour. Use **Set Color (Light Strip)** instead. |
| **Temperature must be in Kelvin (2900-7000) or API units (143-344); …** | Type a number from 2900 to 7000 (or 143 to 344, the light's own units). |

## How it works (for the curious)

Every Elgato Wi-Fi light runs a tiny web server on **port 9123** (a **port** is the door number an app listens on).
Cuebot asks it how it is set, and sends it changes, over plain HTTP on your home network. There is no password. Elgato
does not document this; it is known from people who studied the lights (for example the
[keylightd](https://jmylchreest.github.io/keylightd/) project). Cuebot finds lights with mDNS (they call themselves
`_elg._tcp`) and checks each light every 2 seconds, plus its name and settings every 30 seconds. The list of lights and
the card's settings are stored in `elgato.json` in Cuebot's data folder (see
[Where Cuebot keeps your things](../help/your-data.md#where-cuebot-keeps-your-things)).
