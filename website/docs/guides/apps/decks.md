# Decks

A **deck** is a page of buttons that opens in any web browser: on your phone, a tablet, or as a dock inside OBS. Press
a button, and its action runs. It is like a [Stream Deck](stream-deck.md), but free, and on a screen you already have.
For example, CozyCass puts a "BRB", a "Hydrate" and a "Hype!" button on her old tablet next to the keyboard.

!!! tip "Where to find it"
    **Buttons** (left rail) › **Phone & Web Decks**. Or press ++ctrl+k++ and type "decks".

![Buttons > Phone & Web Decks: the deck list on the left, the deck's settings at the top, then its page and its buttons](../../assets/shots/apps/buttons-phone-web-decks.png)

The page has three parts: the list of your decks on the left, the deck's own settings at the top, and below them the
page you are editing with its buttons. Every change is saved straight away, and open deck pages update by themselves.

## Before you start: turn on the HTTP server

Decks are web pages, so Cuebot's **HTTP server** must be on. When it is off, the Phone & Web Decks page says "Decks are served by
the HTTP server, which is off: turn it on in Servers."

1. Click **Connect** in the left rail, then **Servers**.
2. Open the **HTTP server** card and switch it **On**.
3. Click **Apply and restart servers**.

![The HTTP server card: the On/Off switch, Address and Port (7474)](../../assets/shots/apps/card-servers-http-server.png)

## Make a deck

1. Go to **Buttons** › **Phone & Web Decks** and click **+ Deck**. Cuebot makes "Deck 1" with one button in it.
2. Click the name at the top of the deck and type your own, like "Stream deck".
3. Set **Rows** and **Columns**: how many buttons fit on the screen.
4. Click **+ Button** to add a button. It goes into the first free spot.
5. In the button, choose the **Action** it runs and type a **Title** (the words on the button).
6. Click **Open** next to **Address**. The deck opens in your web browser. Press a button to try it.

To delete a whole deck, pick it in the list and click **Remove deck**.

### Name and Title: what is the difference?

Every button has two names:

- the **Title** is what people *see* on the button, like "Be right back";
- the **Name** (the big box at the top of the button, "Name (used by sub-actions)") is what your *actions* use to find
  the button, like `brb`.

So if an action should change a button later (make it red, give it another title), it looks for the **Name**. Give each
button its own Name, and keep it short.

### Pages

One deck can have many pages, like the pages of a book.

- **+ Page** adds a page and shows it.
- The **Page** list picks which page you are editing; the box next to it is the page's name.
- **Remove page** deletes the page you see, with its buttons. A deck always keeps at least one page.

In the browser and in the phone app, arrows at the bottom switch pages. Changing the page there changes it on every
screen that shows the same deck.

### Buttons that switch on and off

A button has a normal look and an **active look**, like a light switch that is off or on.

1. Fill in **Active state (1)**: the **Title** and **Background colour** the button shows while it is on. Empty fields
   keep the normal look.
2. Tick **Toggle state on press**. Each press now flips the button between its normal and its active look.

Your actions can also switch the look with **Deck item set state** or **Deck item toggle state**. **Reset runtime
changes** (at the top of the deck) puts every button back to what you set up here.

## Every setting

### The deck

| Setting | What it does | Default |
| --- | --- | --- |
| **+ Deck** | Makes a new deck with one button. | |
| **Remove deck** | Deletes the selected deck with all its pages and buttons. | |
| Deck name | The name in the list on the left. The **Deck** filter of the trigger and the Decks sub-actions use it too. | Deck 1, Deck 2… |
| **On / Off** switch | Off: the deck stops working in browsers and in the phone app, and its buttons do nothing. | On |
| **Address** | The web address of the deck. Type it into a browser, or click **Open**. You cannot edit it. | `http://127.0.0.1:7474/deck/<id>` |
| **Rows** | How many rows of buttons (1 to 20). | 3 |
| **Columns** | How many buttons side by side in each row (1 to 20). | 5 |
| **Gap (px)** | The empty space between buttons, in pixels (0 to 64). | 8 |
| **Background** | The colour behind all buttons: pick one, or type a code like `#16161c` or a name like `black`. | `#16161c` |
| **Reset runtime changes** | Undoes what your actions changed while Cuebot ran (titles, colours, button states, the current page). | |
| **Variables for every button** | Extra variables for the action of every button, one per line, like `mood=happy`. The action reads it as `%mood%`. | empty |

### Pages

| Setting | What it does | Default |
| --- | --- | --- |
| **Page** | Picks the page you are editing. | Page 1 |
| Page name | The name of the shown page. The browser and the phone app show it between the arrows. | Page 1, Page 2… |
| **+ Page** | Adds a page. | |
| **Remove page** | Deletes the shown page and its buttons (not the last page). | |
| **+ Button** | Adds a button to the shown page, in the first free spot. | |

### A button

| Setting | What it does | Default |
| --- | --- | --- |
| **Name (used by sub-actions)** | The name your actions use to find this button. Not shown on the button. | Button 1, Button 2… |
| **Row** | Which row the button sits in. 1 is the top row. | first free spot |
| **Column** | Which column the button sits in. 1 is the left column. | first free spot |
| **Remove** | Deletes this button. | |
| **Action** | The action that runs when someone presses the button. **(none)** runs nothing and only starts the **Deck item pressed** trigger. If the action was deleted, the list shows **Missing:** and its old name until you pick another. | (none) |
| **Toggle state on press** | Ticked: each press flips the button between its normal and its active look. | unticked |
| **Title** | The words on the button. | the button's name |
| Title colour | Colour of the words. Pick one from the small list, or type a code like `#ffffff` or a name like `white`. A box with a red edge is not a colour. | white |
| Background colour | Colour of the button. | dark grey |
| **Icon** | A small picture. Pick a common one, or type any [Iconify](https://icon-sets.iconify.design/) name, like `mdi:home`. The picture comes from the Iconify website, so the device needs internet. | none |
| Icon colour | Colour of the small picture. | white |
| **Background image URL** | A web link to a picture shown behind the button. Optional. | empty |
| **Active state (1)**: Title | The words while the button is switched on. Empty keeps the normal title. | empty |
| **Active state (1)**: Background colour | The button colour while it is switched on. Empty keeps the normal colour. | empty |
| Variables for the action | Extra variables for this button's action, one per line, like `mood=happy`. A button's own variable wins over the deck's one with the same name. | empty |

## Use it on another device

At first a deck only opens on this computer. A phone or tablet is a different device, so Cuebot must let your home
network in first. Only do this on a home network you trust.

1. Go to **Connect** › **Servers** and open the **Network and security** card.
2. Tick **Allow LAN connections (servers may listen on 0.0.0.0 or a LAN address)**.
3. Open the **HTTP server** card and set **Address** to `0.0.0.0`.
4. Click **Apply and restart servers**.
5. Back on **Buttons** › **Phone & Web Decks**, copy the deck's **Address** and open it on the other device. Replace `127.0.0.1` with
   your computer's network address (often `192.168.…`).

![The Network and security card with Allow LAN connections](../../assets/shots/apps/card-servers-network-and-security.png)

**The deck token.** When you allow LAN connections, Cuebot makes a **deck token**: a secret code, so nobody else on the
network can press your buttons. The deck's **Address** on the Phone & Web Decks page already has it at the end (`?token=…`), so use
that link. Decks on this computer (your browser, an OBS dock) never need a token. If the token got out, make a new one:
**Connect** › **Servers** › **Phone app and REST API** card › tick **Show pairing code** › **New deck token**. Paired phones and deck
links on other devices then need to be set up again.

**All your decks at once:** `http://127.0.0.1:7474/deck` lists every deck that is **On**. Handy as a bookmark on this
computer.

**In OBS:** add the deck's address as a custom browser dock (**Docks › Custom Browser Docks**) to press buttons right
inside OBS.

## On the phone app

The [Cuebot phone app](../mods/phone-app.md) (Cuebot Companion, for Android and iPhone/iPad) shows your decks without a
browser. Pair it first: see [Pair it with your Cuebot](../mods/phone-app.md#pair-it-with-your-cuebot).

1. Tap the menu button (☰) at the top left and pick **Deck**.
2. If you have more than one deck, the app asks you to **Choose a deck** the first time. Tap one. The app remembers it.
3. Tap a button to run it. Swipe left or right, or use the arrows at the bottom, to switch pages.

![The Deck in the phone app: a deck's buttons, and the page bar Live · 1/2 at the bottom](../../assets/shots/mobile/phone/deck-stream-deck-page1.png){ width="320" }

**Switch decks:** with more than one deck, a **Choose deck** button sits at the top, next to the menu button. Tap it
and pick a deck; a tick marks the one you see.

![The Choose deck menu open in the phone app, with a tick on the deck you see](../../assets/shots/mobile/phone/deck-picker-menu.png){ width="320" }

**The list stays up to date by itself.** When you add, remove, rename, turn on or off, or resize a deck in Cuebot, the
app's deck list changes straight away. It also checks the list again after the connection comes back, and when you
bring the app back to the front. Changes inside a deck (a button's title or colour) show up straight away too.

**Stream mode** shows only the buttons, full screen, and keeps the screen from turning off. Tap **Stream mode** at the
top right. To leave, press and hold the top-right corner of the screen for a moment (on Android, Back works too).

![Stream mode on a tablet: only the buttons, full screen](../../assets/shots/mobile/tablet/deck-stream-mode.png){ width="560" }

## Triggers and sub-actions

- Every press starts the **Deck item pressed** trigger, even for a button with **(none)** as its action. Its
  **Deck** and **Item** filters take the deck's name and the button's **Name**. Use it when one button should start
  several actions. See the [Decks triggers](../../reference/triggers/decks.md).
- The action that runs gets variables like `%deckName%`, `%deckItemName%`, `%deckItemId%`, `%deckItemState%` (0 normal, 1 active)
  and `%deckPageNumber%`, plus the deck's and the button's own variables.
- While Cuebot runs, your actions can change a button's title, colours, icon, small value and state, switch pages and
  show a message on the deck with the Decks sub-actions (**Deck item set title**, **Deck item set state**,
  **Deck page next**, **Deck notify** and more). See the [Decks sub-actions](../../reference/sub-actions/decks.md).
  **Reset runtime changes** undoes these.
- Those item steps start with **Item** set to `%deckItemId%`: the button that was just pressed. That works even when
  two buttons have the same name. To change another button, type its name instead. Steps you made before this
  version keep `%deckItemName%` and work as before.

## Something wrong?

| What you see | What to do |
| --- | --- |
| "Decks are served by the HTTP server, which is off" | Turn on the **HTTP server** on **Connect** › **Servers** and click **Apply and restart servers**. |
| The deck does not open on the phone or tablet | Tick **Allow LAN connections**, set the HTTP server **Address** to `0.0.0.0`, click **Apply and restart servers**, and use your computer's network address instead of `127.0.0.1`. Phone and computer must be on the same network, and the computer's firewall must let port 7474 through. |
| "Deck token required" | Open the deck with its full **Address** from the Phone & Web Decks page (it ends with `?token=…`). After **New deck token**, old links stop working. |
| "No such deck" | The deck was removed or switched **Off**. Switch it **On** on the Phone & Web Decks page. |
| Phone app: "Cuebot has no enabled decks" | Make a deck on **Buttons** › **Phone & Web Decks**, or switch one **On**. |
| Phone app: "Cuebot did not accept this device's deck token" | Someone made a **New deck token**. Tap **Pair again** and pair with a fresh code. |
| Phone app: "Cuebot no longer has this deck, or it is turned off" | Switch the deck **On**, or tap **Choose deck** and pick another. |
| A button does nothing | Check its **Action**. **Missing:** means the action was deleted: pick another. |
| A sub-action does not find the button | It looks for the button's **Name**, not its **Title**. |
| Buttons still show what an action changed | Click **Reset runtime changes**. |
