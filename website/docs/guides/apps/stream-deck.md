---
description: "Use an Elgato Stream Deck with Cuebot on Windows, Mac or Linux: run actions from its keys, with the plugin or directly over USB."
---

# Stream Deck

An Elgato **Stream Deck** is a little box of buttons with screens on them. With Cuebot, a press on a Stream Deck key
can run any action: "BRB scene", "play the airhorn", "+1 death". And it works the other way too: your actions can
change what a key shows, for example turn the "Mute" key red while your mic is muted.

!!! tip "Where to find it"
    **Buttons** (left rail) › **Stream Deck**. The cards, from top to bottom: **Direct USB (no Stream Deck app)**,
    **Set up** and **Connected Stream Deck apps**. Or press ++ctrl+k++ and type "stream deck".

![Buttons > Stream Deck: the Stream Deck plugin status at the top, then the Direct USB card and the Set up card](../../assets/shots/apps/buttons-stream-deck.png)

The line at the very top, **Stream Deck plugin**, shows whether a Stream Deck app with Cuebot's plugin is connected.

There are two main ways to connect a Stream Deck. Pick **one**.

| | With the Stream Deck app | Direct USB |
| --- | --- | --- |
| **What it is** | Elgato's own Stream Deck app, plus Cuebot's plugin | Cuebot talks to the Stream Deck by itself |
| **Works on** | Windows and macOS (where the Stream Deck app runs) | Linux and macOS (not Windows) |
| **Good for** | Mixing Cuebot keys with other plugins | Linux, where Elgato has no app, or a Mac without the app |
| **Card** | **Set up** | **Direct USB (no Stream Deck app)** |

On Linux there are two more ways, both with your Stream Deck run by another app and Cuebot keys next to your other
keys: [StreamController](streamcontroller.md) with Cuebot's StreamController plugin, or
[OpenDeck](#on-linux-opendeck) with the same plugin as the Stream Deck app.

## Way 1: the Stream Deck app and Cuebot's plugin

You need the Elgato Stream Deck app, version 7.1 or newer.

!!! warning "Partly checked"
    The plugin was tried in the real Stream Deck app 8.0 on Windows, without a device: connecting, every kind of key and
    changing keys from Cuebot. Pressing a key, dials and the touch strip were not tried there yet. See [What's experimental](../help/experimental.md).

On **Buttons > Stream Deck**, scroll past the **Direct USB** card and open the **Set up** card. It has four numbered
parts, and you go through them in order.

![The Set up card: 1. Turn on the REST API, 2. Install the plugin, 3. Connect, 4. Use it](../../assets/shots/apps/card-stream-deck-set-up.png)

### Step 1: turn on the REST API

The plugin talks to Cuebot through Cuebot's **REST API** (a door that other programs can knock on).

1. Open the **Set up** card.
2. Under **1. Turn on the REST API**, click **Turn on the REST API**. Cuebot also makes a **token** for you: a long
   secret code, like a password. You only need it when the Stream Deck is on another computer.

When it is on, the card says "The REST API is running on port 7475." (or the port you chose on the Servers page).

### Step 2: install the plugin

1. Under **2. Install the plugin**, click **Show file**. A folder opens with the file
   `io.github.cuebot.streamdeck.streamDeckPlugin`.
2. Double-click that file. The Stream Deck app installs it.

If there is no **Show file** button, the card tells you to download the file from the
[Cuebot release](https://github.com/TechDaddyKB/cuebot/releases) instead.

### Step 3: connect the plugin to Cuebot

1. In the Stream Deck app, find the **Cuebot** group in the list on the right and drag a Cuebot key onto a key.
2. Click that key, then click **Connect** in its settings. The line next to the dot shows a number.
3. Look at Cuebot. At the top of its window it asks if the Stream Deck plugin may connect. Is it the same number? Click
   **Allow**.
4. The dot turns green and the line says "Connected to Cuebot" and the version. You only do this once: every Cuebot
   key shares the connection.

You have 2 minutes to click **Allow**. Click **Don't allow** if you did not ask for this. Only Cuebot's own window can
answer: not your mods, not the phone app and not a web page.

#### Take it back

The **Set up** card lists what you allowed, under **3. Connect**. **Remove** cuts the connection at once. To use the
plugin again, click **Connect** in it once more.

#### Stream Deck on another computer

**Connect** works only on the computer Cuebot runs on. On another computer, type in the connection yourself:

1. In Cuebot, go to **Connect** › **Servers** and let other computers on your network in, on the **Network and
   security** card and for the REST API.
2. In the Stream Deck app, click a Cuebot key and open the connection settings: **Host**, **Port** and **API token**.
3. In Cuebot, under **3. Connect**, click **Copy** next to each one and paste it into the plugin.

Empty **Host** and **Port** mean `127.0.0.1` and **7475**. That is Cuebot's **REST API** port, not the HTTP server's 7474.

Now open the **Connected Stream Deck apps** card in Cuebot. It lists every connected Stream Deck app, its Stream
Decks (**Devices**) and the **Visible Cuebot keys** on its current pages. **Refresh** updates the list.

### The Cuebot keys

The plugin adds four keys. All of them can go on a normal key; **Set global variable** and **Cuebot trigger** also
work on a Stream Deck + dial.

| Key | What it does |
| --- | --- |
| **Run Cuebot action** | Runs the action you pick. |
| **Toggle action enabled** | Turns an action on or off. The key shows whether the action is on. |
| **Set global variable** | Sets a [global variable](../actions/variables.md#global-variables), adds to it, or flips it between true and false. On a dial, each turn adds **Step per tick**. |
| **Cuebot trigger** | Starts the **Stream Deck key or dial used** trigger, for actions that listen to it. |

### Every setting of a Cuebot key

| Setting | Which keys | What it does | Default |
| --- | --- | --- | --- |
| **Host** | All (shared) | The computer Cuebot runs on. | `127.0.0.1` |
| **Port** | All (shared) | Cuebot's REST API port. | `7475` |
| **Connect** | All (shared) | Asks Cuebot on this computer to let the plugin in. Hidden while it is connected. | |
| **API token** | All (shared) | The secret token from the **Set up** card, for a Stream Deck on another computer. **Connect** fills it in for you. The 👁 button shows or hides it. **Reconnect** tries again right away. | empty |
| **Button ID** | All | The key's name. Cuebot's Stream Deck sub-actions find the key by it, and the trigger tells you which key it was. Keys with the same Button ID change together. ⧉ copies it. | made up for you, like `run-3fa2c1` |
| **Action** | Run, Toggle | The Cuebot action. The list fills once the plugin is connected; ↻ reloads it. | none |
| **Run on** | Run | **Key down** (when you press) or **Key up** (when you let go). | Key down |
| **Press** | Toggle | **Toggle enabled**, **Enable** or **Disable** the action. | Toggle enabled |
| **Variable** | Set global variable | The global variable's name. | empty |
| **Operation** | Set global variable | **Set to value**, **Add value (number)** or **Toggle true/false**. | Set to value |
| **Value** | Set global variable | The value to set or add. | empty |
| **Step per tick** | Set global variable, on a dial | How much one click of the dial adds (turning left takes it away). | `1` |
| **Persisted (survives restarts)** | Set global variable | Ticked: Cuebot keeps the value after a restart. | ticked |
| **Show the value on the key** | Set global variable | Ticked: the key shows the variable's current value. | unticked |
| **Arguments** | Run, Cuebot trigger | Extra values for the action, one `name=value` per line. The action uses them as `%name%`. | empty |

The key's own **Button ID** is also given to the action as `%buttonId%`.

### On Linux: OpenDeck

[OpenDeck](https://github.com/nekename/OpenDeck) runs Stream Deck app plugins on Linux, and Cuebot's plugin works in it.
You need **Node.js 20 or newer** installed, because OpenDeck runs this plugin with Node.js.

1. Close OpenDeck.
2. Download `io.github.cuebot.streamdeck.streamDeckPlugin` from the
   [Cuebot release](https://github.com/TechDaddyKB/cuebot/releases). It is a zip file. Unzip it into OpenDeck's
   plugins folder:

    ```bash
    unzip io.github.cuebot.streamdeck.streamDeckPlugin -d ~/.config/opendeck/plugins/
    ```

    That is the folder of a normal OpenDeck install. A Flatpak OpenDeck keeps its plugins somewhere else.

3. Start OpenDeck. The **Cuebot** keys are in the list on the right. Drag one onto a key, then click the key: its
   settings have **Connect** like in Step 3 above.

In Cuebot, OpenDeck shows up as "Stream Deck 7.1.0 on Windows" in the **Connected Stream Deck apps** card, because that
is what OpenDeck tells plugins.

![OpenDeck with a Cuebot key: the key shows a title sent by Cuebot, and its settings are connected to Cuebot](../../assets/screens/opendeck-cuebot-key.png)

!!! warning "Partly checked"
    Tried with OpenDeck 2.14.1 and a real Stream Deck XL on Linux: connecting, the action list, a key press running
    the action, and Cuebot changing the key's title. See [What's experimental](../help/experimental.md).

!!! tip "Switching from StreamController"
    StreamController takes the Stream Deck in a way that hides it from other programs even after it closes. If
    OpenDeck (or Cuebot's direct USB) says no Stream Deck is found, unplug the Stream Deck and plug it back in.

### The Stream Deck app on another computer

1. In Cuebot, go to **Connect** › **Servers**. On the **Network and security** card, allow other computers on your
   network.
2. On the **Phone app and REST API** card, set **Address** to `0.0.0.0` (that means "any computer").
3. In the plugin, type this computer's IP address as **Host**.

## Way 2: direct USB

On Linux there is no Stream Deck app, so Cuebot drives the Stream Deck itself. On a Mac you can do the same instead of
using the Stream Deck app: quit the Stream Deck app first (it keeps the deck for itself). On Windows this card only
says "Direct USB control of a Stream Deck works on Linux and macOS; on Windows use the Stream Deck app with the Cuebot
plugin".

![The Direct USB (no Stream Deck app) card with Scan now, Use Stream Decks on USB and Brightness %](../../assets/shots/apps/card-stream-deck-direct-usb-no-stream-deck-app.png)

1. Plug in your Stream Deck.
2. Go to **Buttons › Stream Deck** and open the **Direct USB (no Stream Deck app)** card (the first card).
3. Make sure **Use Stream Decks on USB** is ticked. It is on from the start.
4. Your Stream Deck shows up. If it does not, click **Scan now**.
5. Give it a **Name** if you like.
6. Open **Keys**. Each key has a row: **Key**, **Button ID**, **Title** and **Image**. Give each key you want to use a
   **Button ID**, like `brb`, and a **Title**.
7. Click **Save keys**.
8. In an action, add the **Stream Deck › Stream Deck key or dial used** trigger, and type that **Button ID**.

### Every setting of the Direct USB card

| Setting | What it does | Default |
| --- | --- | --- |
| **Use Stream Decks on USB** | Lets Cuebot take over Stream Decks plugged in by USB. Untick it when another program should use the deck. | ticked |
| **Brightness %** | How bright the key screens are, 0 (dark) to 100. | 60 |
| **Scan now** | Looks for plugged-in Stream Decks again. Cuebot also looks every 2 seconds by itself. | |
| **Name** (per deck) | A name to tell decks apart; the trigger gives it as `%deviceName%`. Empty uses the model name. | the model name |
| **Button ID** (per key) | The key's name for the trigger and the sub-actions. Leave it empty to use the grey default shown in the box, like `hid-<serial>-0`. | the grey default |
| **Title** (per key) | The text the key shows until an action changes it. Only keys with a screen. | empty |
| **Image** (per key) | A picture file on this computer, or a web link to a picture, shown on the key. Only keys with a screen. | empty |
| **Save keys** | Saves the name and every key row of this deck. | |

Keys are counted from the top left, left to right, then the next row.

Works with Stream Deck XL, MK.2, the newer Stream Deck (V2), Neo, Stream Deck + (with dials and the touch strip)
and the Pedal. The first Stream Deck (2017), the Mini, the Studio and the + XL are not supported in direct USB mode
yet.

!!! warning "Experimental for most models"
    Direct USB was tried with a real **Stream Deck XL**. The MK.2, the newer Stream Deck (V2), Neo, Stream Deck + and
    the Pedal should work the same way, but nobody has tried them yet. On a Mac, direct USB has not been tried with a
    real Stream Deck yet. See [What's experimental](../help/experimental.md).

!!! warning "Only one program at a time"
    A Stream Deck can only listen to one program. Close other Stream Deck programs, like the Stream Deck app,
    StreamController or OpenDeck, or untick **Use Stream Decks on USB**. Cuebot tells you which program is using the deck.

### Linux: the permission rule

If Cuebot says it has "no permission to open /dev/hidraw…", Linux is not letting it talk to the deck yet. Install
Cuebot's rule file once:

1. Find `70-cuebot-streamdeck.rules`. It is in the `share` folder of the tarball, or in the
   [Cuebot repository](https://github.com/TechDaddyKB/cuebot/blob/main/packaging/linux/70-cuebot-streamdeck.rules).
2. Open a terminal in that folder and type:

    ```bash
    sudo cp 70-cuebot-streamdeck.rules /etc/udev/rules.d/ && sudo udevadm control --reload && sudo udevadm trigger
    ```

3. Unplug the Stream Deck and plug it back in.

## Triggers: react to keys

The **Stream Deck key or dial used** trigger runs when you use a Cuebot key or dial (with the plugin) or any key of
a deck on direct USB.

| Setting | What it does | Default |
| --- | --- | --- |
| **Button IDs** | One or more Button IDs, separated by commas. Empty reacts to every Cuebot key and dial. | empty |
| **Event** | **Any**, **Key down**, **Key up**, **Dial rotate**, **Dial press**, **Dial release**, **Touch tap**, or **Any key or dial press** (a key press, a dial press or a touch tap). | Key down |

It gives your action `%buttonId%`, `%buttonEvent%`, `%ticks%` (how far a dial turned), `%deviceName%`, `%row%`,
`%column%`, `%state%` and more. Other triggers: **Stream Deck Connected**, **Stream Deck Disconnected** and
**Stream Deck devices changed**. All of them, with every variable, are in the
[Stream Deck triggers](../../reference/triggers/stream-deck.md).

## Sub-actions: change keys from your actions

Your actions can change Stream Deck keys while you stream. Each step has a **Button ID**: the key (or keys) to change.

| Sub-action | What it does |
| --- | --- |
| **Set Title** | Changes the key's text. Empty puts its own title back. **State**: Current, 0 or 1. |
| **Set State** | Switches a two-state key to state 0 or 1. |
| **Toggle State** | Flips a two-state key to its other state. |
| **Set key picture** | Changes the key's picture: a file, a web link, or a `data:` picture. Empty puts its own picture back. **State**: Current, 0 or 1. |
| **Set key value** | Shows a value on the key, or on a dial's touch strip, with an optional 0-100 **Indicator (dials)** bar. |
| **Show Alert** | Shows a short warning sign on the key. |
| **Show Ok** | Shows a short green tick on the key. |

Each step also saves how many keys it reached in `%streamDeckButtons%`. It is 0 when no such key is on screen or the
Stream Deck app is closed; the step still counts as done.
A title Cuebot has set is gone after the Stream Deck app restarts: run the action again to set it. Every setting is in the
[Stream Deck sub-actions](../../reference/sub-actions/stream-deck.md).

## Something wrong?

The plugin shows what is wrong on the line at the top of a key's settings. In Cuebot, the **Stream Deck plugin** line
at the top of the page says what Cuebot sees, for example that the REST API is off.

| What you see | What to do |
| --- | --- |
| Waiting for the plugin... | The key's settings have not heard from the plugin yet. If it stays, restart the Stream Deck app. |
| Click Connect. With Cuebot on another computer, paste its API token (Cuebot's Stream Deck page) | The plugin is not connected yet. See [Step 3](#step-3-connect-the-plugin-to-cuebot). |
| Click Allow in Cuebot if it shows the number ... | Cuebot is waiting for you. Open its window and answer at the top. |
| The plugin says you chose not to allow it, or that nobody answered in time | Click **Connect** again after 30 seconds. After several times you wait longer. |
| Cuebot is not running or its REST API is off | Start Cuebot, and click **Turn on the REST API** on the **Set up** card. |
| Cuebot refused the token (click Connect, or copy it again from Cuebot's Stream Deck page) | The plugin was removed in Cuebot, or the token is wrong or was renewed. Click **Connect**, or copy the token again. |
| Cuebot refused the connection (origin not allowed) | Cuebot did not trust where the connection came from. Check that **Host** and **Port** point at Cuebot's REST API. |
| Cuebot's REST API is off or too old | Turn the REST API on, or update Cuebot. |
| Host not found | Check the **Host** in the plugin. |
| "...; retrying in N s" | The plugin tries again by itself: first after 1 second, then less often, at most every 30 seconds. **Reconnect** tries right away. |
| The Direct USB card says no Stream Deck is found | Close other Stream Deck programs, unplug the deck and plug it back in, then click **Scan now**. On Linux see [the permission rule](#linux-the-permission-rule). |
| A sub-action does nothing | Check the **Button ID**: it must be exactly the one on the key. The **Connected Stream Deck apps** card lists the Button IDs of the keys on the current pages. |

If the token ever leaks (for example you showed it on stream), go to **Connect › Servers**, open the **Phone app and REST API** card
and click **Regenerate**. Then paste the new token wherever you had pasted the old one. A plugin you let in with
**Connect** has its own token and stays connected: use **Remove** on the **Set up** card for that one.

![The Phone app and REST API card on Connect > Servers, with the Token and its Regenerate button](../../assets/shots/apps/card-servers-rest-api.png)

## On Elgato's side

- Get the Stream Deck app from Elgato. Version 7.1 or newer is needed for this plugin. Elgato's own notes on plugins:
  [Stream Deck SDK docs](https://docs.elgato.com/streamdeck/sdk/).
- A Cuebot key is set up like any other plugin key: drag it from the **Cuebot** group onto a key, then click the key
  to see its settings.

## No Stream Deck?

Make a [deck](decks.md) instead: buttons on your phone or tablet, in a web browser.
