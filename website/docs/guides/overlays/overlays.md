# Overlays & Widgets

An **overlay** is a see-through picture on top of your stream: your chat box, a follower alert, a goal bar. Think of
it as a sheet of glass in front of your camera. You draw things on the glass, and viewers see your game or camera
through the empty parts.

In Cuebot, an overlay is a little web page that Cuebot shows on your own computer. OBS shows that page on stream with a
**browser source** (an OBS source that shows a web page). Because Cuebot makes the page, it can change it live: a new
follower appears in the alert box the moment it happens, with nothing to click.

Each overlay holds **widgets**: the separate pieces, like the chat box or the alert box. An overlay can also hold
plain **layers**: a line of text, a picture, a video or a slideshow. You arrange them all in the
[designer](overlay-designer.md).

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets**. It is the only page in that section. Or press ++ctrl+k++ and
    type "overlays" (or a card's name, like "Alerts").

![Overlays & Widgets with New overlay open and the widgets in Main listed below](../../assets/shots/overlays/on-stream-overlays-widgets.png)

From top to bottom the page has:

1. A yellow box when the [overlay server](#the-overlay-server) is not running, with **Start overlay server**.
2. A grey **status line**: after each click it says what just happened, like `Copied the link for "Main".`
3. The card **New overlay**: **New overlay name**, the size list, **+ Overlay**, **Import from StreamElements…**,
   **Import package…** and **Browse gallery…**.
4. The cards **Community gallery** and **Your StreamElements overlays**, only after you click **Browse gallery…** or
   **Import from StreamElements…**.
5. The card **Alerts**: **Pause alerts**, **Skip alert** and **Mute alerts**.
6. **Chat poll and prediction (every platform)**, a section you open with a click.
7. Your overlays, in A to Z order by name, each with its widget rows.

Cards start folded to one line: click a card's title to open it.

Some buttons only show when that part of Cuebot is there: **Import from StreamElements…** needs the StreamElements
part of Cuebot, **Import package…** and **Share** need overlay packages, and **Browse gallery…** needs the gallery.

## Make your first overlay

**The quick way.** While you have no overlays, the page starts with **Put something on your stream**. Click **Chat on
stream**, **Alerts for follows, subs and tips** or **Both**. Cuebot makes the overlay with that in it. Then
[put it in OBS](#put-it-in-obs).

**An empty one, to fill yourself:**

1. Go to **On stream > Overlays & Widgets** and find the card **New overlay**.
2. Type a name in **New overlay name**, like `Main`. Leave it empty and Cuebot calls it `Overlay 1`, `Overlay 2` and
   so on (it counts the overlays you have, so after a delete a name can come up twice; rename it if so).
3. Pick the canvas size in the list next to it (see [Canvas sizes](#canvas-sizes)). Usually **1080p (1920 × 1080)**.
4. Click **+ Overlay**.

The new overlay shows up in the list, and the status line says `Created "Main". Copy its link into an OBS browser
source of 1920 × 1080.` It is empty: add widgets next, or open the designer.

![Put something on your stream offers Chat on stream, Alerts for follows, subs and tips, or Both](../../assets/shots/overlays/overlays-first-run.png)

### Canvas sizes

The **canvas** is the overlay's drawing area, measured in **pixels** (the tiny dots a screen is made of). Pick the same
size as your OBS canvas (in OBS: **Settings > Video > Base (Canvas) Resolution**).

| Choice | Size | When |
| --- | --- | --- |
| **1080p (1920 × 1080)** | 1920 wide, 1080 tall | Most streams |
| **1440p (2560 × 1440)** | 2560 × 1440 | A 1440p OBS canvas |
| **4K (3840 × 2160)** | 3840 × 2160 | A 4K OBS canvas |
| **Vertical (1080 × 1920)** | 1080 × 1920 | Portrait streams for phones (TikTok, Shorts) |
| **Custom size** | Two number boxes appear before **+ Overlay**: width, then height | Anything else, from 16 to 7680 pixels each way |

You can change the size later in the [designer](overlay-designer.md#the-toolbar). Most widgets Cuebot adds are scaled
to the canvas, so a goal bar on a 4K overlay is twice as big as on a 1080p one. The chat box is the exception: on a
landscape canvas it always starts at 480 × 600 in the lower left (on a vertical canvas it fills the width of the lower
half).

## Put it in OBS

1. In Cuebot, on your overlay's row, click **Copy link**.
2. In OBS, pick your scene. Under **Sources**, click **+** and choose **Browser**. Name it, for example
   `Cuebot Main`, and click **OK**.
3. Paste the link into **URL**.
4. Set **Width** and **Height** to the overlay's canvas size, shown in the **CANVAS** column (for example `1920` and
   `1080`).
5. Leave **Custom CSS** as it is. The overlay's background is already see-through.
6. Click **OK**. If the source does not fill the screen, right-click it and choose **Transform > Fit to screen**.

That's it. Anything you add to the overlay in Cuebot now shows up in OBS by itself.

![An overlay as OBS shows it: a label, a goal bar, an alert, an event list and the chat box](../../assets/screens/overlay-live.png)

### On the OBS side

The browser source's settings are explained in the OBS guide
[Browser Source](https://obsproject.com/kb/browser-source). The ones worth knowing for Cuebot:

- **Refresh browser when scene becomes active**: not needed. The overlay reloads by itself every time you save a
  change in Cuebot, and it reconnects to Cuebot by itself (within half a minute) if Cuebot restarts. Tick it only if
  you want layers' [enter animations](overlay-designer.md#common-properties) to play each time you switch to the scene.
- **Shutdown source when not visible**: leave it **off**. When OBS shuts the page down it hears nothing. Chat
  messages and alerts from that time are not shown when it comes back: the overlay only gets what happens while it is
  open.
- **Control audio via OBS**: tick it if you want alert sounds and videos as their own slider in the OBS audio mixer.
  Then they go only into OBS: to hear them yourself, in OBS open **Edit > Advanced Audio Properties** and set the
  source's **Audio Monitoring** to **Monitor and Output**. Untick it and they play through your computer's normal
  sound output; your stream then only hears them if OBS captures your desktop audio.
- You can add the same overlay to several scenes. Each browser source is its own copy of the page.

!!! tip "One overlay or several?"
    One overlay with everything on it is the easiest start. Some streamers make one overlay per scene, like
    `Starting soon`, `Gameplay` and `BRB`. Both work. Alerts play on every overlay that has an alert box.

!!! warning "Keep the link private"
    The end of the link, after `token=`, is a secret. It always starts with `ov_`. Anyone with the whole link can watch
    your overlay, including your chat box. The row only shows the first few letters of the secret; **Copy link** copies
    all of it. Do not show the link on stream. If it ever leaks, click **New link** and paste the new link into OBS.

### The overlay server

The page needs Cuebot's **overlay server** to be running. A **server** is a part of Cuebot that answers web pages,
here the overlay pages in OBS. It is on from the start. If it is not running, a yellow box at the top of the page says
one of these:

- "The overlay server is off, so these links will not load." (someone switched it off)
- "The overlay server is not running, so these links will not load yet." (it is on, but has not started)
- "The overlay server could not start. … Check it on the Servers page." (the middle part says why)

![The yellow box "The overlay server is not running, so these links will not load yet." with the Start overlay server button](../../assets/screens/page-overlays-widgets.png)

Click **Start overlay server** in that box. Cuebot turns the server on, starts it now, and starts it with Cuebot from
then on. If it cannot start, the box says why. For example, another program may already use its port (its "door
number"): close that program or change the port as below, then click the button again.

You can also turn it on, or change its settings, on the Servers page:

1. Go to **Connect > Servers**, and open the card **Overlay server**.
2. Switch it **On**.
3. Click **Apply and restart servers** at the top of the page.

![The Overlay server card on the Servers page: the On switch, Address 127.0.0.1, Port 7476 and Widget port 7477](../../assets/shots/overlays/card-servers-overlay-server.png)

The card has these settings. You rarely need to change them.

| Setting | What it does | Default |
| --- | --- | --- |
| On / off switch | Runs the overlay server. Overlays, the designer and the widget editor need it. | On |
| **Address** | Who can reach the overlays. `127.0.0.1` means only this computer. `0.0.0.0` lets other computers on your network reach them (also tick **Allow LAN connections** in the **Network and security** card). | `127.0.0.1` |
| **Port** | The "door number" overlay pages use. Change it only if another program already uses that number. | `7476` |
| **Widget port** | A second door just for widgets. Widgets run behind their own door so a widget cannot reach the overlay page, its secret link or Cuebot itself. | `7477` |
| **New designer link** (button) | Makes a new secret for the designer and widget editor and stops the old one (see the warning below). OBS links do not change. | – |

!!! note "OBS on a second computer"
    Set **Address** to `0.0.0.0`, tick **Allow LAN connections** and apply. The copied link still starts with
    `http://127.0.0.1`: in the second computer's OBS, replace `127.0.0.1` with the streaming computer's network address
    (for example `192.168.1.20`). The second computer must reach **both** ports, `7476` and `7477` (widgets load from
    the widget port), so let both through your firewall. See [Servers](../developers/servers.md).

!!! warning "The designer link is a key too"
    **Design…** and **Edit…** open a link with its own secret (after `editor=`). Cuebot makes it the first time you
    open the designer or the widget editor, and keeps it. Anyone with that link can change every overlay and widget, so
    never show the designer's address bar on stream or paste that link anywhere. **New link** on an overlay row does
    not change it. If it leaks, click **New designer link** in the **Overlay server** card: the old designer link stops
    working, and designer and widget editor tabs that are still open can no longer save (close them and click
    **Design…** or **Edit…** again). Your OBS links stay the same.

## The overlay row

Each overlay has its own block on the page, with these parts:

| Part | What it does |
| --- | --- |
| Name box | The overlay's name. Click it, type a new name, then click somewhere else to save it (pressing Enter does not save it). An empty name is ignored. |
| **CANVAS** | The canvas size, like `1920 × 1080`. Change it in the designer. |
| **OBS BROWSER SOURCE LINK** | The link for OBS, with most of the secret hidden. |
| **Copy link** | Copies the whole link, to paste into an OBS browser source. |
| **New link** | Makes a new secret link. The old link stops working at once, so paste the new one into OBS. Use it if someone saw your link. |
| **Design…** | Opens the overlay in the [designer](overlay-designer.md) in your web browser, to drag things around. |
| **Add Cuebot widget** | A menu of the ready-made widgets that come with Cuebot (see [Add widgets](#add-widgets)). |
| **Add widget…** | Adds a widget from a file: a StreamElements or Streamlabs widget `.zip` (for example one bought on Etsy), or a Cuebot `.cuebot-overlay` file (see [Widgets from files](#widgets-from-files)). |
| **Share** | Saves the overlay as one file to share or back up (see [Sharing overlays](#sharing-overlays)). |
| **Delete** | Deletes the overlay straight away. Its link stops working, so remove it from OBS too. |

!!! warning "Delete does not ask"
    **Delete** removes the overlay at once. Its widgets stay in your [library](overlay-designer.md#the-library), so you
    can add them to a new overlay, but the layout is gone, and so are its text, picture, video and slideshow layers
    (they are not widgets, so they are not in the library). Cuebot's [backups](../help/backups.md) can bring it back.

### The widget rows

Under each overlay, every widget and layer has its own row: its name and buttons, and below them where it sits.

| Part | What it does |
| --- | --- |
| Name | The widget's name. Rename it in the designer. |
| **X** | How far from the left edge of the overlay it sits, in pixels. |
| **Y** | How far from the top edge, in pixels. |
| **W** | How wide it is, in pixels. |
| **H** | How tall it is, in pixels. |
| **Edit…** | Opens the widget in the [widget editor](widget-editor.md) (or the [alert designer](alerts.md) for an alert box) in your web browser: settings, code and a preview with pretend events. Only widgets have it: text, picture, video and slideshow layers are changed with **Design…**. |
| **Read and approve…** | In place of **Edit…** while code from an import waits for you. See [Approve imported code](widget-editor.md#approve-imported-code). |
| **Share** | Saves just this widget (for example an alert box with all its designs) as one file. The menu has one choice: **Export package…** for Cuebot's own widgets, or **Export with its code (I own the rights to share it)…** for a widget with custom code. |
| **Remove** | Takes the layer off this overlay. A widget stays in your widget library, so you can add it again. A text, picture, video or slideshow layer is gone for good (only the designer has **Undo**). |

Changes to **X**, **Y**, **W** and **H** save as you make them, and OBS updates straight away. Each single change (each
click on an arrow, each number you type) reloads every copy of the overlay in OBS: widgets start again and an alert
that is playing stops. So move things before you go live.

!!! note "Text, pictures, videos and slideshows: use Design…"
    These layers have rows too, with **X**, **Y**, **W**, **H** and **Remove**, but no **Edit…**: they have no widget
    code. Change them with **Design…**: their settings live in the [designer](overlay-designer.md).

## Add widgets

1. On your overlay's row, click **Add Cuebot widget**.
2. Pick one in the menu. Hold the mouse over a choice to see what it does.

Cuebot puts it in a sensible spot for its kind (the chat box in the lower left, the alert box at the top in the middle)
and you can move it afterwards. The status line says where, for example `Added an alert box at the top of the canvas.
Use Edit… to design each alert.`

| Widget | What it shows | Guide |
| --- | --- | --- |
| **Chat box** | Your chat, from every connected platform, with badges, emotes and pronouns | [Chat box](widgets/chat-box.md) |
| **Alert box** | Pop-up alerts for follows, subs, cheers, raids, tips and more | [Alerts](alerts.md) |
| **Label** | One line, like "Latest follower: CozyCass", a count or a total | [Label](widgets/label.md) |
| **Goal bar** | A bar that fills up, like "50 / 100 followers" | [Goal bar](widgets/goal-bar.md) |
| **Event list** | The latest follows, subs, tips and more | [Event list](widgets/event-list.md) |
| **Credits roll** | End-of-stream credits that scroll | [Credits roll](widgets/credits-roll.md) |
| **Top spenders** | Who spent the most this stream, today, this week, month, year or all time | [Top spenders](widgets/top-spenders.md) |
| **Subathon timer** | A countdown that subs, bits and tips add time to | [Subathon timer](widgets/subathon-timer.md) |
| **Goal ladder** | A points goal with steps, like a new emote at 10 points | [Goal ladder](widgets/goal-ladder.md) |
| **Countdown** | Counts down minutes, or to a time of day; reloading does not restart it | [Countdown](widgets/countdown.md) |
| **Emote rain** | Chat emotes fly across the screen | [Emote rain](widgets/emote-rain.md) |
| **Hype cup** | Follows, subs, bits, Kicks and tips fill a cup with balls | [Hype cup](widgets/hype-cup.md) |
| **Hype boss** | Support hits a "boss"; the final hit makes that viewer the next boss | [Hype boss](widgets/hype-boss.md) |
| **Poll and prediction** | Live results of a poll or prediction | [Poll and prediction](widgets/poll.md) |
| **Wheel** | Spin for a prize and run an action when it lands | [Prize wheel](#prize-wheel) |
| **Giveaway** | Your giveaway, how to enter, and a spinning winner reveal | [Giveaway](widgets/giveaway.md) |
| **Viewer queue** | Who waits to play with you, and who is next | [Viewer queue](widgets/viewer-queue.md) |
| **Media request player** | Plays the videos viewers asked for | [Media request player](widgets/media-player.md) |
| **Charity campaign** | Progress of a charity drive | [Charity campaign](widgets/charity.md) |
| **Product showcase** | Your merch, and merch purchases | [Product showcase](widgets/product-showcase.md) |
| **Seasonal effects** | Snow, leaves, hearts, confetti and more over the whole overlay | [Seasonal effects](widgets/seasonal-effects.md) |
| **Blank custom widget (write your own code)** | Your own widget. It starts with a little example code for you to change | [Writing your own widgets](widget-code.md) |

All widget guides are listed in [Widgets](widgets/index.md).

Each pick makes a **new** widget with its own settings, even if the overlay already has one of that kind. To put the
**same** widget (with the same settings) on a second overlay, add it from the
[library](overlay-designer.md#the-library) in the designer instead.

After adding a widget, click **Edit…** on its row to choose what it shows and how it looks. The
[widget editor](widget-editor.md) explains that page.

### Prize wheel

1. Choose **Add Cuebot widget › Wheel**, then **Edit…** on its row. In the designer you can also add **Wheel**.
2. Give the wheel a name like **Friday prizes**. Set a spin time from 1 to 60 seconds. Untick **Keep on screen**
   to hide it between spins. You can turn on a tick and a win sound. Only one live page plays them.
3. Give each prize a short name, a colour and a chance. Use **Split chances equally** to start over with equal
   chances and no changes. The first prize gets any leftover hundredths. Chances must add up to 100%.
4. Choose an action beside each prize you want to do something. The action below the list runs for prizes
   with **None**. If an action is off, locked, missing or changed during the spin, Cuebot asks you to
   [check the prize](#check-a-prize).
5. Try **Test spin** or **Simulate 1,000 spins**. Only you see the tests. They use the settings on screen,
   run no actions and leave the live chances alone. Click **Save wheel** when ready.
6. In an action, add **Overlays › Spin a wheel** and choose your wheel. Tick **Wait for the result** to use
   `%prize%` and `%chance%` in the next step. To charge for a spin, use the [command's rules](../chat/commands.md#extra-rules).
   If the wheel refuses a spin, the command returns the points. Once a spin is accepted the price stays paid,
   even if a later step fails. If a **Run action** step starts the spin, let it wait for that action to finish.

Use the **Wheel result** trigger to announce wins. Try `%user% spun %wheel% and won %prize% (%chance%%)!`
The prize action also gets these values. If it listens for the same result, Cuebot runs it once.
A result cannot start another spin. Cuebot picks the winner. A page opened halfway through catches up.
Even if no page is open, the prize action runs when the time is up.

**Read a wheel** tells you the chances, whether the wheel is spinning and how many spins are waiting.
Up to 25 spins wait their turn. **Cancel waiting spins** leaves the current spin alone. A cancelled
turn stays paid, unless you tick **Give points back when a waiting spin is cancelled** in the wheel's settings. That
works until you close Cuebot: a turn that waits through a restart stays paid.
Finish or cancel waiting turns before editing the wheel.
If you delete a wheel, the spin on screen still gives its prize and the waiting turns are cancelled. An import or its
undo waits until no turns are open. Spins and chances survive a restart.

#### Check a prize

Cuebot never gives a prize twice by itself. If it closes before a prize action is done, or the action was off or had
a problem, it cannot be sure what the viewer got. The log then shows a warning. Open the wheel with **Edit…** and
look under **Live wheel › Prizes to check**. It names the prize and the viewer. Find out what they got, then click
**Give again** to run the prize action or **Tick off** if nothing is left to do. The list keeps the last 50 prizes.

#### Change the chances after a spin

Leave **Change** at 0 for fixed chances. For example, give Dance a 60% chance and a change of −5, and Sing
a 40% chance and a change of +5. If Dance wins, the next chances are 55% and 45%. A win with a negative
change applies all the changes. A positive one resets all chances. A zero leaves them alone.

Changes must add up to zero. If one would take a chance outside 0–100%, the winner still gets the prize.
Waiting turns pause. Use **Reset wheel chances** in an action or **Reset chances** in the editor to continue.
Saving the wheel also sets the chances back to the values you entered.

When moving a profile, check the wheel's prizes and review the imported actions before turning them on.
Cuebot draws its own wheel. Edited page code, fonts and sound files stay behind.
If you share a wheel as an overlay package, the prizes travel with it. Choose the actions again on the new profile.

### Widgets from files

Custom widgets from files and StreamElements wait for you to [read and approve their code](widget-editor.md#approve-imported-code).
You can still place them on the canvas while they wait.

**Add widget…** on an overlay's row opens a file:

- A StreamElements or Streamlabs custom widget `.zip` (the file picker calls it "StreamElements or Streamlabs widget
  (.zip)"). The widget covers the whole canvas at first: change its **X**, **Y**, **W** and **H**
  to fit. See [Streamlabs widgets](streamlabs-widgets.md) for what Cuebot does with Streamlabs code.
- A Cuebot `.cuebot-overlay` file. A file with one widget in it is added to this overlay. A file with a whole overlay
  always becomes a **new** overlay, even though you picked it from this row.

**Import from StreamElements…** (next to **+ Overlay**) copies a whole overlay from your StreamElements account:

1. Connect StreamElements first: paste your **JWT token** (not the Overlay Token) on
   [**Connect > Donations**](../services/streamelements.md). Without it the status line says "Connect StreamElements
   first: paste your JWT token on the Donations page, then try again."
2. Click **Import from StreamElements…**. The card **Your StreamElements overlays** opens and lists your overlays with their size.
3. Click **Import** next to the overlay you want. It becomes a new Cuebot overlay with its own link.
4. Read the status line: it says how many widgets came across and which were not imported.
5. Copy the new overlay's link into OBS.

Cuebot copies the custom widgets, text, pictures, videos, "latest follower"-style labels and the alert box (with each
alert's design and variations), with their position, size, stacking order, see-through amount, rotation and whether
they are hidden. Other StreamElements widgets are listed as not imported. Your StreamElements overlays stay as they
are.

!!! warning "Pictures and videos still come from StreamElements"
    Imported pictures and videos are not copied to your computer: the overlay still loads them from StreamElements'
    servers. If you delete them on StreamElements, they disappear from your Cuebot overlay too. To keep them for good,
    upload them again in the [designer](overlay-designer.md#upload-your-own-files).

When you change an imported overlay on StreamElements later, Cuebot may notice and say so in the status line: use
**Import from StreamElements…** again to copy the new version (it becomes another new overlay).

## The designer

Click **Design…** to open the overlay in your web browser, where you drag things around with the mouse, add text,
pictures, videos and slideshows, and line everything up. Changes save on their own and OBS updates as you go.

![The overlay designer: layers on the left, the live overlay in the middle, properties on the right](../../assets/screens/designer-overview.png)

The designer has its own page: [The overlay designer](overlay-designer.md).

## Change an overlay from an action

In **Actions**, choose **Add step › Overlays**.

- **Show, hide or change a layer** picks one layer by name. **Toggle** switches it on or off.
  **Read** gives the next step `%layerVisible%`. You can move or resize any layer, change text or its colour,
  or swap a picture or video for one of the same kind. Pick the layer again if you rename it.
- **Show once on an overlay** plays a sound or puts text, an image, a video or a YouTube video above the design.
  Try `Welcome, %user%!` for five seconds. It leaves alerts, recent events, credits and totals alone.
- **Stop temporary overlay items** stops the last item in this action with `%overlayItemId%`.
  Pick **All** to clear this overlay's playing and waiting items.

**Live changes** stay through browser reloads. **Reset** returns the layer to its design.
Live changes and temporary items go away when you switch profiles or Cuebot restarts, and 15 minutes after the last
streaming platform went offline. A short drop during your stream changes nothing. If Cuebot closes, OBS keeps the
layers as they are until Cuebot is back.

Tick **Save in the design** to keep just the change you are making. A step can always hide a layer.
Before a step can show or change a layer with imported code, [approve the code](widget-editor.md#approve-imported-code).
Approving the action leaves the code locked.

When you move a profile, steps can switch a matching widget on or off and show temporary items on their
original overlay. Pick local files again. The move report lists differences in text styles and animations.
Steps that show your own HTML once stay off. A step that started the end credits hides and shows the
[credits roll](widgets/credits-roll.md), so it starts again.

### Timing and placement

**Percent** puts the centre of the item at that point on the canvas. Use 50 across and 50 down for the middle.
**Pixels** places the top left corner. Choose a file with **Browse** to copy it into Cuebot (up to 200 MB),
or paste a fixed HTTP or HTTPS link. A YouTube video must allow embedding.

Set a time up to 600 seconds. Each entrance or exit adds one second. Use 0 for a sound or video to use its length
after the start point, up to 600 seconds. If no page reports a length, Cuebot allows 12 seconds.
Only the first connected page plays temporary audio. Closing it hands sound to the next page. The designer plays it
only when no other page is open.

**Together** starts now. **Replace** clears the other temporary items on this overlay. **Queue** waits until
the playing items finish. Tick **Wait for it to finish** to hold the next action step. Its separate limit includes
time in line. When that runs out the action continues and the item keeps its turn. `%overlayItemStatus%` tells you
why the wait ended. If a local file has gone, the action continues with **File missing**.
A finished timer cannot tell you whether OBS played the file.

## Alerts and polls on this page

### The Alerts box

The card **Alerts** near the top of the page controls alerts on **every** overlay at once: **Pause alerts**, **Skip
alert** and **Mute alerts**. What each button does, and the sub-action that does the same from an action, is in
[Alerts: Pause, skip and mute](alerts.md#pause-skip-and-mute). Press ++ctrl+k++ and type "alerts" to jump to it.

### Chat poll and prediction (every platform)

Open **Chat poll and prediction (every platform)** (below the **Alerts** card) to run a poll in chat on every platform
at once, or a prediction where viewers bet Cuebot points. Show it on stream with the
[Poll and prediction](widgets/poll.md) widget. The full guide is
[Polls and predictions](../chat/polls-and-predictions.md).

## Sharing overlays

An overlay **package** is one `.cuebot-overlay` file with the overlay's layers, widget settings and files (pictures,
sounds). Use it to give an overlay to a friend, sell your designs, or keep a copy.

- **Share > Export package…** on an overlay's row saves the overlay. Custom widgets with code that is not Cuebot's own
  are left out.
- **Share > Export with custom widget code (I own the rights to share it)…** also includes that code. It only shows
  when the overlay has such a widget. Only use it for code you wrote or may share: widgets bought from a creator
  usually may not be passed on.
- **Share** on a widget row saves just that widget, for example an alert box with all its designs (see
  [The widget rows](#the-widget-rows)).
- **Import package…** (at the top) opens a `.cuebot-overlay` file. It becomes a new overlay with its own new link.
  The status line tells you if anything was left out ("Not included: …").

### The community gallery

**Browse gallery…** shows overlays and widgets that other streamers shared. Every item was checked before it was
listed. The card **Community gallery** opens below the **New overlay** card.

1. Pick the overlay new widgets go to in **Add widgets to**. A whole overlay always becomes a new overlay.
2. Click **Import** on an item. **View** opens its page on GitHub; **Report** tells the gallery team if it copies
   someone's work, is broken or is harmful.
3. **Share yours…** opens the steps to send in your own (export it with **Share**, add a preview picture, and send it
   in on GitHub). **Close** hides the gallery.

## Letting your mods change overlays

If you allow it, your mods can move layers, change widget settings and edit alert designs from their phone or browser,
with the [mod portal](../mods/mod-portal.md). A mod who may also create overlays can add and remove layers and whole
overlays. What they save shows in OBS straight away, or after you approve it, and you can undo it. Mods can only use
files they upload or files the overlay already uses, never web addresses. Widget code always stays yours: mods never
see or change a widget's HTML, CSS or JavaScript, and they never see your overlay links.

## Something wrong?

| What you see | What to do |
| --- | --- |
| The page says "The overlay server is off", "not running" or "could not start" | Click **Start overlay server** in the yellow box. See [The overlay server](#the-overlay-server). |
| "The designer runs on the overlay server, which is not running" after **Design…** or **Edit…** | Same: the designer and the widget editor need the overlay server too. |
| OBS shows nothing | Check the link was pasted whole (the end starts with `token=ov_` and is long), the overlay server runs, and the source's **Width** and **Height** match the canvas. Did you click **New link**? Then paste the new link. |
| OBS on another computer shows the overlay but no widgets | That computer reaches port `7476` but not the widget port `7477`. Allow both through the firewall. |
| The overlay is too small or cut off in OBS | The browser source size does not match the canvas. Set **Width** and **Height** to the numbers in the **CANVAS** column. |
| No sound from alerts | Is **Mute alerts** pressed? With **Control audio via OBS** ticked, check the source's slider in the OBS mixer, and turn on monitoring to hear it yourself (see [On the OBS side](#on-the-obs-side)). |
| A widget is not there in OBS | Is it hidden in the designer (the eye in the **Layers** list)? Hidden layers are not shown on stream. |
| A text or picture row has no **Edit…** | That is right: those layers have no widget code. Use **Design…** instead. |
| Someone saw a **Design…** or **Edit…** link | Click **New designer link** in **Connect > Servers** › **Overlay server**. |
| Alerts restart or stop when you change **X**, **Y**, **W** or **H** | Every change reloads the overlay in OBS. Move things before you go live. |
| An imported StreamElements picture disappeared | It still loads from StreamElements; it was probably deleted there. Upload it again in the designer. |
