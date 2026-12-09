# Hotkeys

A **hotkey** is a keyboard shortcut that starts an action. Cuebot's hotkeys work even when a game or OBS is in front,
so you can fire an alert or switch a scene without leaving your game. For example: ++ctrl+f1++ switches to your BRB
scene.

The same page also has the **Desktop** settings: where Cuebot's pop-up notifications appear, and whether Cuebot
watches what you copy (the **Clipboard changed** trigger). See [The Desktop settings](#the-desktop-settings).

!!! tip "Where to find it"
    **Automation** (left rail) › **Hotkeys**. Or press ++ctrl+k++ and type "hotkeys".

![The Hotkeys page: the status line X11: Using X11 key grabs, the + Hotkey and + Group buttons, one hotkey without a group and two in a Scenes group, each Registered, and the Desktop card at the bottom](../../assets/shots/actions/automation-hotkeys.png)

## Make a hotkey

1. Go to **Automation** › **Hotkeys** and click **+ Hotkey**. A new hotkey called `Hotkey 1` appears, and Cuebot is
   already listening: the **Record** button says **Press keys… (Esc cancels)**.
2. Press your keys together, like ++ctrl+shift+f1++. Cuebot writes them in the box. (Or type them yourself, like
   `Ctrl+Shift+F1`. Click **Record** to record them again later.)
3. Click the name box (it says **Hotkey name** when empty) and give it a name, like `BRB`.
4. Tell it what to start. Pick **one** of these two ways:
    - Pick an action in the **Run action (optional)** list. That action runs when you press the keys.
    - Or leave that list empty, and give one or more actions the **Hotkey pressed** trigger with this hotkey's name
      (see [Triggers and variables](#triggers-and-variables)).
5. Check the line under the hotkey. It should say **Registered**.
6. Click **Test**. Cuebot acts as if you pressed the keys: the actions **really run**.

!!! warning "Not both ways for the same action"
    Pressing the keys **always** fires the **Hotkey pressed** trigger. The **Run action** list runs one more action on
    top of that. If you pick an action in the list **and** give that same action a **Hotkey pressed** trigger, it runs
    twice.

**Right-click** a hotkey for **Add hotkey**, **Record keys**, **Test**, **Delete**, **Set Action** (pick the action to
run), **Group** (move it to a group, or **New group**) and **Enabled**.

## Groups

**+ Group** keeps hotkeys tidy, like one group per game.

1. Click **+ Group**. A group called `Group 1` appears.
2. Type a name in its header and click somewhere else to rename it.
3. In each hotkey, pick the group in its **Group** list (or right-click › **Group**).

The group's **On** switch turns all its hotkeys on or off at once; each hotkey keeps its own switch too. **Delete
group** deletes only the group: its hotkeys stay, without a group. Hotkeys without a group are listed under **No group**.

## Which keys can I use?

- Modifier keys: **Ctrl**, **Alt**, **Shift** and **Meta** (the Windows key, also written `Win` or `Super`; on a Mac
  `Cmd`). Then one key: a letter, a number, **F1** to **F24**, arrows, **Home**, **PageUp**, number pad keys like
  `NumPad5`, media keys like `MediaPlayPause`, and so on.
- Join them with `+`: `Ctrl+Shift+F1`. For the plus key itself, write `Ctrl++`.
- Capital letters do not matter when you type them.
- The same keys can't be used by two hotkeys: the second one says `… is already used by another hotkey`.

## Windows, Linux and Mac

The line under the page text says how Cuebot listens for your keys on this computer, like `Windows: 2 of 2 hotkey(s)
registered` or `X11: Using X11 key grabs`. Each hotkey also has its own line: **Registered**, or what went wrong.

=== "Windows"

    - A key combination that another program already uses can't be used twice. The hotkey's line then says
      `Ctrl+F1 is already used by another application`. Pick other keys, or close that program.
    - Holding the keys down fires the hotkey only once.
    - Avoid combinations with the **Windows key** (Meta): Windows keeps many of them for itself. Avoid **F12** too:
      Windows keeps it for debugging programs. See Microsoft's
      [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey) page.

=== "Linux"

    Cuebot picks its way of listening the first time you switch a hotkey on. Before that the line says
    `Not chosen yet: Not started (a backend is chosen when the first hotkey is enabled)`.

    1. **The desktop's Global Shortcuts portal** (`XDG portal`). Cuebot uses it when your desktop offers it, which is
       the best way on Wayland (for example KDE Plasma, GNOME 48 or newer, or Hyprland). Your desktop may open a window
       that asks you to allow the shortcuts, or to choose other keys. The keys Cuebot asks for are only a wish: the
       desktop decides, and the hotkey's line then says `Registered as …` with the keys you really got. To change them
       later, use your desktop's own shortcut settings. If you click Cancel in that window, the line says
       `Cancelled in the desktop's shortcut dialog`. See the
       [Global Shortcuts portal](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.GlobalShortcuts.html).
    2. **X11 key grabs** (`X11`), when there is no portal. On an X11 desktop this works everywhere. On Wayland it
       only sees your keys while an X11 window is in front; the line then says so.
    3. If neither works, hotkeys are unavailable and the line says why, like `portal: the desktop portal has no
       GlobalShortcuts support; X11: …`.

=== "Mac"

    On a Mac, `Meta` is the **Command** key and `Alt` is **Option**. The first time you turn on a hotkey, macOS asks
    whether Cuebot may watch the keyboard. Choose **Apple menu** › **System Settings**, click **Privacy & Security**,
    then **Input Monitoring**, turn on **Cuebot**, then quit and reopen Cuebot (see Apple's
    [Input Monitoring](https://support.apple.com/guide/mac-help/control-access-to-input-monitoring-on-mac-mchl4cedafb6/mac)
    page). The app in front still gets the keys, so pick combos it does not use. The **Keyboard press** sub-action
    needs **Accessibility** in the same place, for the same reason.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Hotkey name** | A name for you, to tell your hotkeys apart. The **Hotkey pressed** trigger can use it. | `Hotkey 1`, `Hotkey 2`, ... |
| Keys box | The keys to press together, like `Ctrl+Shift+F1`. | empty (Cuebot starts recording) |
| **Record** | Click, then press the keys. ++esc++ cancels. | — |
| **Run action (optional)** | An action to run when you press the keys, on top of the **Hotkey pressed** trigger. It runs even when that action is switched off. | empty |
| **Group** | The group this hotkey is listed under. | no group |
| **On** | Off: pressing these keys does nothing. | On |
| **Test** | Runs this hotkey now, as if you pressed the keys. | — |
| **Remove** | Deletes this hotkey. | — |

## The Desktop settings

The **Desktop** card at the bottom of the page:

| Setting | What it does | Default |
| --- | --- | --- |
| **Notifications appear** | Where pop-up messages from your actions appear. **Auto** uses your computer's own notifications if it has them, otherwise a small box from Cuebot in the corner. **In-app** always uses Cuebot's box, **System** always the computer's. | **Auto** |
| **Watch the clipboard ('Clipboard changed' trigger)** | Ticked: whenever you copy something, Cuebot notices and starts anything that uses the **Clipboard changed** trigger. Leave it off if you do not need it. | Off |

### React to what you copy

1. Tick **Watch the clipboard ('Clipboard changed' trigger)** in the **Desktop** card.
2. In an action, click **+ Trigger**, type `clipboard` and add **System › Clipboard changed**.
3. If you like, fill in **Text contains**, like `https://`, so it only runs for copied links.

The action gets `%clipboardText%`, the text you copied.

## Hold a key down

Hotkeys start actions. To make an action *press* a key, use the **Keyboard press** sub-action (group **System**).

| Setting | What it does | Default |
| --- | --- | --- |
| **Keys** | A combination like `Ctrl+Shift+F1`, several one after the other with commas (`Ctrl+C, Ctrl+V`), or special keys like `{ENTER}`. | `Ctrl+Shift+F1` |
| **Pause between combos (ms)** | How long to wait between the combinations. | `30` |
| **Hold for (ms)** | Keep each combination down this long, like `2000` for two seconds of sprint in a game. `0` is a normal quick press. At most 300000 (5 minutes). It takes a `%variable%` too. | `0` |

Cuebot always lets go, even when the action is cancelled or the app closes. Some games ignore keys sent by other
programs. On Linux, the desktop asks you once to allow it (the Wayland remote desktop window). Without that window,
Cuebot falls back to X11.

## Triggers and variables

The **Hotkey pressed** trigger (**System › Hotkey pressed**) runs when you press a hotkey. Its **Hotkey** box takes the
hotkey's name **or** its keys, like `Ctrl+Shift+F1`. Leave it **empty** to run for **any** hotkey. It gives the action:

| Variable | What it holds |
| --- | --- |
| `%hotkeyName%` | The name of the hotkey |
| `%hotkey%` | The keys that were pressed, like `Ctrl+Shift+F1` |
| `%key%` | The main key, without Ctrl, Alt or Shift |
| `%modifier%` | The modifier keys that were held |
| `%hasCtrl%`, `%hasAlt%`, `%hasShift%` | `True` when that key was held |

All the details: [System triggers](../../reference/triggers/system.md#hotkey-pressed).

## Something wrong?

| Problem | Fix |
| --- | --- |
| `… is already used by another application` (Windows) | Another program has these keys. Pick other keys. |
| `… is already used by another hotkey` | Two of your hotkeys have the same keys. Change one. |
| The hotkey says **Registered** but nothing happens | No action listens: pick one in **Run action (optional)**, or add a **Hotkey pressed** trigger. Click **Test** to check the action itself. |
| The action runs twice | It is in the **Run action** list **and** has a **Hotkey pressed** trigger. Use one of them. |
| Linux: hotkeys only work while a Cuebot or game window is in front | Cuebot uses X11 key grabs on a Wayland desktop. Use a desktop with the Global Shortcuts portal. |
| Linux: the keys are different from what I typed | The desktop picked them. The line says `Registered as …`. Change them in the desktop's shortcut settings. |
| Mac: nothing happens | Allow Cuebot under **Input Monitoring**, then quit and reopen Cuebot. |
| The **Clipboard changed** trigger never runs | Tick **Watch the clipboard ('Clipboard changed' trigger)** in the **Desktop** card. |
