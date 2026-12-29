# nizima LIVE

Cuebot can turn nizima LIVE expressions on and off, play motions, press the model's hotkeys, show and hide items, swap
models and switch effects. It can also start an action when you select another model. Example: a channel point reward
"Blush" turns on your model's blush for 10 seconds. New to this? See [VTuber apps](index.md) for what Cuebot can do
with each app.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › **VTuber apps** (in the list on the left) › card **nizima LIVE**. Or press
    ++ctrl+k++ and type "nizima".

![The nizima LIVE card: Port 22022, Connect automatically, Keep trying, and the Connect, Disconnect and Reload buttons](../../../assets/shots/vtuber/card-stream-apps-nizima-live.png)

!!! warning "Partly tested"
    Every step and trigger was tried with nizima LIVE 2.7.2 on Windows and one model. Two models on screen, and nizima
    LIVE on a Mac, were not tried yet. See [What's experimental](../../help/experimental.md).

**What you need**

- [nizima LIVE](https://nizimalive.com/en/), the Live2D app made by Live2D, the company behind Live2D models. It runs
  on **Windows** (Windows 11, 64-bit) and **Mac** (Apple Silicon Macs run it through Rosetta 2), see
  [nizima LIVE: operating environment](https://docs.nizimalive.com/en/manual/operating-environment/). There is no
  Linux version.
- Cuebot on the **same PC** as nizima LIVE: nizima LIVE only lets plug-ins on its own PC in.
- Nothing else: Cuebot uses nizima LIVE's official, documented plug-in connection
  ([nizima LIVE Plugin API](https://github.com/Live2D/nizimaLIVEPluginAPI)).

## Set it up

1. In nizima LIVE open **Settings/Other** › **Plug-ins**. This opens the **Plugin Manager**
   ([nizima LIVE: plug-ins](https://docs.nizimalive.com/en/tutorials/plugins/)).
2. Turn on the switch at the top of the Plugin Manager. It turns green when the plug-in function is on. Note the port
   it shows, usually **22022**.
3. In Cuebot open the **nizima LIVE** card. If the Plugin Manager shows another port, type it into **Port**.
4. Press **Connect**. The status says "Connected to nizima LIVE, waiting: switch Cuebot on in nizima LIVE's Plugin
   Manager".
5. In the Plugin Manager, **Cuebot** now appears in the list. Turn on its switch and confirm the pop-up. Cuebot
   remembers this, so you only do it once.
6. The status changes to something like "Connected to nizima LIVE at localhost:22022: model Kitsune, 6 expressions,
   4 motions". The card lists your model's expressions, each with an **On/off** test button.
7. In an action, use the steps under **nizima LIVE** (see below). The name boxes suggest what your model has once you
   are connected.

If you remove Cuebot from the Plugin Manager (its **Delete** button), press **Connect** again: Cuebot registers again,
and you switch it on once more.

## Every setting on the card

| Setting | What it does | Default |
| --- | --- | --- |
| **Port** | The port shown in nizima LIVE's Plugin Manager. nizima LIVE picks another one by itself when 22022 is taken. | `22022` |
| **Connect automatically on startup** | Connects to nizima LIVE as soon as Cuebot starts. | Off |
| **Keep trying when nizima LIVE closes (or its plug-ins are off)** | Tries again by itself, so you can open nizima LIVE before or after Cuebot. | On |
| **Connect** / **Disconnect** | Opens or closes the connection. | |
| **Reload** | Reads your models, expressions, motions, items and effects again. | |
| **On/off** (next to each expression) | Turns that expression on or off right now, as a test. | |

There is no host box: nizima LIVE only accepts plug-ins from its own PC.

## Steps (sub-actions)

Steps act on the **selected** model unless you name one. Most people only have one model on screen, so leave **Model**
empty.

| Step | What it does | Settings |
| --- | --- | --- |
| **nizima LIVE expression on/off** | Turns one expression on, off, or flips it. | **Model**; **Expression**; **State**: On, Off or Toggle (default On); **Turn the other expressions off first** (unticked) |
| **nizima LIVE expressions off** | Turns every expression of the model off. | **Model** |
| **Play nizima LIVE motion** | Plays one of the model's motions. | **Model**; **Motion** |
| **Stop nizima LIVE motion** | Stops the motion that is playing. | **Model** |
| **Press nizima LIVE hotkey** | Presses one of the model's hotkeys, as if you pressed it. | **Model**; **Hotkey**: as nizima LIVE shows it, like `F1` or `Ctrl+A` |
| **Show nizima LIVE item** | Puts an item from nizima LIVE's item list on screen. | **Item**; **Next to model** (empty = the selected model's window) |
| **Hide nizima LIVE item** | Takes an item off the screen. Every item with that name on screen goes. | **Item**: with or without `.png` at the end |
| **Change nizima LIVE model** | Swaps a model on screen for another one from nizima LIVE's model list. | **Change to**: a model that is downloaded in nizima LIVE; **Instead of** (empty = the selected model) |
| **nizima LIVE effect on/off** | Turns an effect from nizima LIVE's effect list on, off, or flips it. | **Effect**: the same effects exist for the background, the model and everything together, so pick the right one from the list; **State**: On, Off or Toggle (default Toggle) |

Variables the steps add: `%nizima.expressionOn%`, `%nizima.motion%`, `%nizima.itemId%`, `%nizima.removed%` (how many
items were taken off) and `%nizima.effectOn%`. Full details:
[nizima LIVE sub-actions](../../../reference/sub-actions/nizima-live.md).

## Triggers

| Trigger | Runs when | Settings | Variables |
| --- | --- | --- | --- |
| **nizima LIVE › Connected** | Cuebot connects to nizima LIVE. | | `%nizima.host%`, `%nizima.port%` |
| **nizima LIVE › Disconnected** | The connection ends. | | `%nizima.host%`, `%nizima.port%`, `%reason%` |
| **nizima LIVE › Selected model changed** | You select another model in nizima LIVE. | **Models**: model names separated by commas, empty = any | `%model%`, `%previousModel%`, `%modelId%` |

Full details: [nizima LIVE triggers](../../../reference/triggers/nizima-live.md).

## Ideas

- **Channel point "Blush":** **nizima LIVE expression on/off** with `Blush`, **On**, and **Turn the other expressions
  off first** ticked; then **Delay** 10 seconds; then **nizima LIVE expressions off**.
- **Follow:** **Play nizima LIVE motion** with your wave motion.
- **Anything else:** give it a hotkey in nizima LIVE, then use **Press nizima LIVE hotkey** with that key, like `F1`.
- **Hats and props:** **Show nizima LIVE item** puts an item from your item list on screen; **Hide nizima LIVE item**
  takes it off again.

## Something wrong?

| What you see | What to do |
| --- | --- |
| "Connected to nizima LIVE, waiting: switch Cuebot on in nizima LIVE's Plugin Manager" | Open **Settings/Other** › **Plug-ins** in nizima LIVE and turn Cuebot's switch on. |
| A step fails with "Cuebot is not switched on in nizima LIVE yet: open its Plugin Manager and turn Cuebot on." | Same as above. |
| Cuebot cannot connect | Check that the switch at the top of the Plugin Manager is green, and that **Port** matches the port it shows. |
| "nizima LIVE's item list has no item called '…'" / "nizima LIVE's model list has no model called '…'" | **Show nizima LIVE item** and **Change nizima LIVE model** only take names from nizima LIVE's registered item and model lists. Add the item or model there first. |
| "'…' is not downloaded in nizima LIVE yet. Download it there first." | nizima LIVE shows this model or item in grey. Download it in nizima LIVE, then run the step again. |
| **Press nizima LIVE hotkey** does nothing | The model has no such hotkey. nizima LIVE does not report that. Check the key in nizima LIVE. |
| "Kitsune has no expression called '…'." (or motion) | The name must match what nizima LIVE shows for that model. Pick it from the suggestions. |
| "nizima LIVE shows no model." | Load a model in nizima LIVE first. |
