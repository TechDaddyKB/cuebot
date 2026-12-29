# StreamController

[StreamController](https://streamcontroller.core447.com/) is a Stream Deck app for Linux. Cuebot has a plugin for it,
so your Stream Deck keys can run Cuebot actions while StreamController keeps all your other keys and plugins. For
example, one key runs your "BRB" action and the key next to it still controls your music through another plugin.

!!! tip "Where to find it"
    In Cuebot: **Buttons** (left rail) › **Stream Deck** › card **Set up** (to turn on the REST API and copy the token)
    and card **Connected Stream Deck apps** (to see StreamController once it is connected). Or press ++ctrl+k++ and
    type "set up". The rest happens in StreamController.

![The Set up card on Buttons > Stream Deck: Turn on the REST API, and the Host, Port and API token to copy](../../assets/shots/apps/card-stream-deck-set-up.png)

It does the same things as Cuebot's plugin for Elgato's Stream Deck app (see [Stream Deck](stream-deck.md)):

| Key | What it does |
| --- | --- |
| **Run Cuebot action** | Runs the action you pick. |
| **Toggle action enabled** | Turns an action on or off. The key is green when the action is on and grey when it is off. |
| **Set global variable** | Sets a [global variable](../actions/variables.md#global-variables), adds to it, or flips it between true and false. Also works on a Stream Deck + dial. |
| **Cuebot trigger** | Starts the **Stream Deck key or dial used** trigger, for actions that listen to it. Also works on a dial. |

The key shows a green tick when Cuebot did what it asked, and a warning sign when it could not (Cuebot is not running,
or the action is missing or turned off).

![StreamController with four Cuebot keys and the settings of a Run Cuebot action key](../../assets/screens/streamcontroller-run-key.png)

!!! warning "Partly checked"
    Tried with StreamController 1.5.0-beta.16 and a real Stream Deck XL on Linux: every key, the action list, and
    everything Cuebot's Stream Deck sub-actions send. Dials on a Stream Deck + have not been tried with a real one
    yet. See [What's experimental](../help/experimental.md).

## Install the plugin

1. Close StreamController.
2. Download **Cuebot-StreamController-plugin.zip** from the
   [Cuebot release](https://github.com/TechDaddyKB/cuebot/releases).
3. Unzip it into StreamController's plugins folder, so you get the folder `io_github_cuebot_Cuebot` there:

    ```bash
    unzip Cuebot-StreamController-plugin.zip -d ~/.var/app/com.core447.StreamController/data/plugins/
    ```

    That folder is the same for the Flatpak and for StreamController from the AUR. If you moved StreamController's
    data somewhere else (in its settings), use that folder's `plugins` folder instead.

4. Start StreamController.

To update, close StreamController and unzip the new file over the old one.

!!! warning "Only one program at a time"
    A Stream Deck can only listen to one program. While StreamController uses your Stream Deck, go to
    **Buttons › Stream Deck** in Cuebot, open the **Direct USB (no Stream Deck app)** card and untick **Use Stream Decks
    on USB**. After you close StreamController, other programs (Cuebot's direct USB, OpenDeck) only find the Stream
    Deck once you unplug it and plug it back in.

## Connect it to Cuebot

1. In Cuebot, go to **Buttons › Stream Deck** and open the **Set up** card.
2. Under **1. Turn on the REST API**, click **Turn on the REST API**.
3. Under **3. Connect**, click **Copy** next to **API token**.
4. In StreamController, open the Cuebot plugin's settings: menu (☰) › **Open Settings** › **Plugins** › **Cuebot** ›
   **Open Settings**. The group is called **Connection to Cuebot**.
5. Paste the token into **API token**. Leave **Host** and **Port** empty unless Cuebot runs on another computer.
6. **Status** says "Connected to Cuebot" and the version.

![The Cuebot plugin's settings in StreamController: host, port, API token and the connection status](../../assets/screens/streamcontroller-plugin-settings.png)

### Every connection setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Host (default 127.0.0.1)** | The computer Cuebot runs on. Empty means this computer. | `127.0.0.1` |
| **Port (default 7475)** | Cuebot's **REST API** port (not the HTTP server's 7474). Empty uses 7475. | `7475` |
| **API token** | The secret token from Cuebot's **Set up** card. | empty |
| **Status** | What the plugin sees right now. **Reconnect** tries again right away. | |

The token is kept in StreamController's settings folder on this computer. Anyone who has it can control Cuebot, so
do not show it on stream. If it gets out, go to **Connect › Servers** in Cuebot, open the **Phone app and REST API** card, click
**Regenerate**, and paste the new token into the plugin.

**Cuebot on another computer?** In Cuebot, go to **Connect › Servers**, allow other computers on your network on the
**Network and security** card, and set the **Phone app and REST API** card's **Address** to `0.0.0.0`. Then type that computer's IP
address as **Host** in the plugin.

## Add Cuebot keys

1. In StreamController, click a key, then **Add Action**.
2. Open **Cuebot** and pick one of the four keys.
3. For **Run Cuebot action** and **Toggle action enabled**, pick the action in **Action**. The list shows your
   actions by group; it fills in once the plugin is connected to Cuebot.
4. Fill in the other settings (see the table below).

![The action list of a Run Cuebot action key, grouped like in Cuebot](../../assets/screens/streamcontroller-action-list.png)

The key shows the action's name (or the variable's) at the bottom. Your own picture and labels from StreamController's
key settings win over what Cuebot puts on the key.

### Every key setting

Every key's settings start with a **Cuebot** line that shows the connection status.

| Setting | Which keys | What it does | Default |
| --- | --- | --- | --- |
| **Action** | Run, Toggle | The Cuebot action. "(disabled)" marks actions that are off; "(not in Cuebot)" marks one that was deleted. | none |
| **Run on** | Run | **Key down** (when you press) or **Key up** (when you let go). | Key down |
| **When pressed** | Toggle | **Toggle**, **Enable** or **Disable** the action. | Toggle |
| **Global variable** | Set global variable | The variable's name. | empty |
| **Operation** | Set global variable | **Set to the value**, **Add the value (a number)** or **Toggle true / false**. | Set to the value |
| **Value** | Set global variable | The value to set or add. | empty |
| **Persisted** | Set global variable | On: keep the value after Cuebot restarts. | on |
| **Dial step per tick** | Set global variable | On a dial, how much one click adds (turning left takes it away). | `1` |
| **Show the value** | Set global variable | On: show the variable's current value on the key. | off |
| **Button ID (for Cuebot's Stream Deck sub-actions)** | All | The key's name; see below. | made up for you, like `run-3fa2c1` |
| **Arguments** | Run, Cuebot trigger | Extra values for the action: one `name=value` per line, or a JSON object. The action uses them as `%name%`. | empty |

## Change keys from your actions

Every Cuebot key has a **Button ID**, like `run-3fa2c1`. You can change it to something easier, like `brb`. Cuebot's
**Stream Deck** sub-actions find keys by it: **Set Title**, **Set State**, **Toggle State**, **Set key picture**,
**Set key value**, **Show Alert** and **Show Ok** work on StreamController keys the same way as in the Stream Deck app.
Keys with the same Button ID change together, also on other pages. See
[Stream Deck sub-actions](../../reference/sub-actions/stream-deck.md).

A **Cuebot trigger** key (or dial) starts the **Stream Deck key or dial used** trigger with its Button ID. See
[Stream Deck triggers](../../reference/triggers/stream-deck.md).

In Cuebot, go to **Buttons › Stream Deck** and open the **Connected Stream Deck apps** card. It lists StreamController,
with your Stream Deck and every Cuebot key:

![Cuebot's Connected Stream Deck apps card showing StreamController, a Stream Deck XL and four Cuebot keys](../../assets/screens/card-connected-streamcontroller.png)

In your actions, `%appName%` is `StreamController` for its keys (and `Stream Deck` for the Stream Deck app).

## Something wrong?

The **Status** line (and the **Cuebot** line in each key's settings) says what is wrong:

| Status | What to do |
| --- | --- |
| Paste the API token from Cuebot (Buttons > Stream Deck) into the Cuebot plugin settings | The token is still empty. Copy it from the **Set up** card. |
| Cuebot is not running or its REST API is off | Start Cuebot, and click **Turn on the REST API** on **Buttons › Stream Deck › Set up**. |
| Cuebot refused the token (copy it again from Cuebot's Stream Deck page) | Copy the token again from Cuebot and paste it into **API token**. |
| Cuebot refused the connection (origin not allowed) | Cuebot did not trust where the connection came from. Check **Host** and **Port**. |
| Cuebot's REST API is off or too old | Turn on the REST API, or update Cuebot. |
| Cuebot closed the connection (did it quit?) | Cuebot quit or restarted. The plugin connects again by itself. |
| Host not found | Check the **Host**. |
| Port "…" is not a valid port | Type a number from 1 to 65535, or leave **Port** empty. |
| Connected, but Cuebot speaks protocol … ; update the plugin | Download the plugin from the same Cuebot release as your Cuebot. |

While it cannot connect, the status ends with "; retrying in N s". The plugin tries again by itself, first after
1 second, then less often (at most every 30 seconds). **Reconnect** tries right away.

**No Stream Deck found by other programs after you close StreamController?** Unplug the Stream Deck and plug it back
in.

## On StreamController's side

- StreamController runs on Linux and is installed from Flathub or the AUR; see
  [StreamController's website](https://streamcontroller.core447.com/).
- Install the Cuebot plugin from the zip file in the Cuebot release, as above.
