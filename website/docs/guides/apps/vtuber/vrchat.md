# VRChat

Cuebot can flip switches on your VRChat avatar (like a hat), write in the chatbox above your head and show the typing
bubble. It can also start an action when you change avatar or when one of your avatar's switches changes. Example: a
channel point reward "Put on the hat" sets your avatar's `Hat` switch to on. New to this? See
[VTuber apps](index.md) for what Cuebot can do with each app.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › **VTuber apps** (in the list on the left) › card **VRChat (OSC)**. Or
    press ++ctrl+k++ and type "vrchat".

![The VRChat (OSC) card: Host, Send to 9000, Listen on 9001, Connect, and a Chatbox test box](../../../assets/shots/vtuber/card-stream-apps-vrchat-osc.png)

!!! warning "Not tried yet"
    The card shows the badge **Untested**: VRChat is only checked by Cuebot's own tests so far. The real test stopped
    at VRChat's terms page. See [What's experimental](../../help/experimental.md).

**What you need**

- **VRChat** with OSC switched on. OSC is VRChat's own, documented way for other programs to talk to it
  ([VRChat: OSC Overview](https://docs.vrchat.com/docs/osc-overview)). It is plain network messages, so Cuebot
  sends them the same way on **Windows, Linux and macOS**. VRChat itself runs on the PC where you play; Cuebot can be
  on the same PC (the usual case) or on another one in your home network.
- Nothing to install and no account or key.

## Set it up

1. In VRChat open the **Action Menu**, find **OSC** and make sure it is **Enabled**. (VRChat's own page says: "You
   can turn on OSC in the Action Menu under Osc > Enabled.")
2. In Cuebot open the **VRChat (OSC)** card.
3. Leave **Host** at `127.0.0.1` when VRChat runs on this PC. Otherwise type the address of the PC that runs VRChat,
   and do the extra step in [VRChat on another PC](#vrchat-on-another-pc).
4. Press **Connect**. The status line says "Sending to VRChat at 127.0.0.1:9000; listening on 9001".
5. Change avatar once in VRChat (or flip one of its switches). The line under the status changes from "Nothing heard
   from VRChat yet…" to something like "Avatar avtr_… · 12 parameters heard". Now Cuebot knows your avatar's
   parameter names and suggests them in the steps.
6. To check that sending works, type a short text into **Chatbox test** and press **Send**. It shows above your head
   for everyone in your world.

Why step 5? OSC has no "hello" when it connects. **Connected** only means Cuebot opened its connection. VRChat sends a
parameter only when it changes or when an avatar loads, so until then Cuebot has heard nothing.

## VRChat on another PC

VRChat only sends to its own PC until you tell it otherwise. So Cuebot can already flip your switches, but it does not
hear VRChat: the triggers, **Get avatar parameter** and a correct `toggle` do not work yet. To fix that:

1. Find the address of the PC that runs **Cuebot** in your home network, for example `192.168.1.42`.
2. Start VRChat with this launch option, with your own address in the middle:
   `--osc=9000:192.168.1.42:9001`. In Steam: right-click VRChat › **Properties** › **Launch Options**.
3. If the PC that runs Cuebot has a firewall, let it accept UDP port **9001**.

The first number is **Send to**, the last one is **Listen on**.

## Every setting on the card

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The PC where VRChat runs. `127.0.0.1` means this same PC. | `127.0.0.1` |
| **Send to** | The "door" (port) VRChat listens on. Only change it if you changed VRChat's ports. | `9000` |
| **Listen on** | The door VRChat talks back on. Cuebot listens here for avatar and parameter changes. | `9001` |
| **Connect automatically on startup** | Opens the OSC connection as soon as Cuebot starts. | Off |
| **Chatbox test** + **Send** | Shows this text in your chatbox right now, as a test. | `Hello from Cuebot!` |

If you start VRChat with other ports (the launch option `--osc=inPort:senderIP:outPort`, see VRChat's OSC page), type
the same numbers into **Send to** (VRChat's in port) and **Listen on** (VRChat's out port).

## Steps (sub-actions)

All four are in the category **VRChat**.

| Step | What it does | Settings |
| --- | --- | --- |
| **Set avatar parameter** | Sets one of your avatar's parameters, like `Hat` or `Outfit`. | **Parameter**, **Type**, **Value** (default `true`) |
| **Send chatbox message** | Shows text above your avatar for everyone in the world, 144 characters at most (longer text is cut). VRChat shows at most 9 lines. | **Text**; **Show it right away (skip the keyboard)** (ticked); **Play the notification sound** (ticked) |
| **Show typing bubble** | Shows or hides the "…is typing" bubble. | **Show it** (ticked = show) |
| **Get avatar parameter** | Reads the value VRChat last sent for a parameter, into `%vrchat.value%`. | **Parameter** |

**Parameters** are the switches and sliders of your avatar. Type the name exactly as in your avatar (capital letters
matter); the box suggests the ones Cuebot has heard. Pick the **Type** your avatar uses:

- **Bool (on/off)**: type `true` or `false` (also `on`/`off`, `yes`/`no`, `1`/`0`; empty means `false`), or `toggle`
  to flip it. `toggle` flips the value VRChat last reported. When VRChat has not reported this parameter yet, `toggle`
  turns it **on**.
- **Int (whole number 0-255)**: a whole number from 0 to 255. Negative numbers are refused, even for an avatar
  parameter marked as signed.
- **Float (number from -1 to 1)**: a number from -1 to 1, like `0.5`.

Untick **Show it right away (skip the keyboard)** to put the text into VRChat's chatbox keyboard instead, so you can
check it and send it yourself.

**Get avatar parameter** only knows values VRChat sent since you pressed **Connect** or since your last avatar change.
If it has heard nothing yet, the step fails with "VRChat has not reported '…' yet (it sends a parameter when it
changes, or when you load the avatar)."

Variables the steps add: `%vrchat.value%` (the value sent or read), `%vrchat.chatbox%` (the text that was shown) and
`%vrchat.avatarId%` (after **Get avatar parameter**). Full details:
[VRChat sub-actions](../../../reference/sub-actions/vrchat.md).

## Triggers

| Trigger | Runs when | Settings | Variables |
| --- | --- | --- | --- |
| **VRChat › Avatar changed** | You switch to another avatar. | **Avatar ids**: avatar ids (`avtr_…`), separated by commas; empty = any avatar | `%avatarId%`, `%vrchat.avatarId%` |
| **VRChat › Avatar parameter changed** | One of your avatar's parameters changes, whoever changed it. | **Parameters**: names separated by commas, empty = any; **Only when it becomes**: like `true`, `3` or `0.5`, empty = any value | `%parameter%`, `%value%`, `%previousValue%`, `%type%` (Bool, Int or Float), `%vrchat.avatarId%` |

VRChat's built-in parameters that change many times a second (like `VelocityX`, `Voice`, `Viseme`, `Grounded`,
`Upright`, `AngularY`, `GestureLeftWeight`, `ScaleFactor` and `EyeHeightAsMeters`) are remembered, but they never
start **Avatar parameter changed** and are not suggested. Full details:
[VRChat triggers](../../../reference/triggers/vrchat.md).

## Ideas

- **Channel point "Hat on":** **Set avatar parameter** with **Parameter** `Hat`, **Type** Bool, **Value** `true`.
- **Show the newest follower above your head:** **Send chatbox message** with `Thanks for the follow, %user%!`.
- **React to your own avatar:** the trigger **Avatar parameter changed** with **Parameters** `Hat` and **Only when it
  becomes** `true` can play a sound or switch an OBS scene.

## Something wrong?

| What you see | What to do |
| --- | --- |
| "Nothing heard from VRChat yet (it sends when you change avatar or a parameter changes)." | Check that OSC is **Enabled** in VRChat's Action Menu, then change avatar once. Does VRChat run on another PC? Then it also needs the launch option from [VRChat on another PC](#vrchat-on-another-pc). |
| The status says "Cuebot cannot hear VRChat because another app uses port 9001" | Only one app can listen on port 9001. Another OSC app (for example a face-tracking app or an OSC router) already does. Cuebot can still *send* to VRChat but cannot *hear* it. Close the other app, or let your OSC router forward to another port and type that port into **Listen on**. |
| "Could not open OSC: …" | Another program may already use that port, or the host is wrong. Check **Host** and the two ports. |
| "A Bool value is true, false or toggle (got '…')." / "An Int value is a whole number from 0 to 255…" / "A Float value is a number from -1 to 1…" | The **Value** does not fit the **Type**. Check the type your avatar uses for that parameter. |
| The step runs but the avatar does not change | The parameter name must match your avatar exactly (capital letters matter), and the parameter must be in your avatar's expression parameters. |
