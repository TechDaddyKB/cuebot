# VSeeFace, VMagicMirror and other 3D apps (VMC)

VMC is a shared language that many 3D VTuber apps understand. Cuebot uses it to change your avatar's **expression**:
a smile, an angry face and so on. Example: a raid makes your avatar look happy for 5 seconds. New to this? See
[VTuber apps](index.md) for what Cuebot can do with each app.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › **VTuber apps** (in the list on the left) › card **VMC (VSeeFace,
    VMagicMirror and other 3D apps)**. Or press ++ctrl+k++ and type "vmc".

![The VMC card: Host 127.0.0.1, Port 39539, Connect, and a Test expression box with Joy and the Show for 3 seconds button](../../../assets/shots/vtuber/card-stream-apps-vmc-vseeface-vmagicmirror-and-other-3d-apps.png)

!!! warning "Experimental"
    In a test, VSeeFace got Cuebot's messages and moved the avatar's head, but the expressions did not visibly change.
    So this may not work yet. See [What's experimental](../../help/experimental.md).

**What you need**

- A 3D VTuber app with a **VMC receiver**, like VSeeFace, VMagicMirror, VNyan or Warudo. VMC is an open, documented
  protocol ([VMC protocol](https://protocol.vmc.info/english.html)); Cuebot only uses its documented messages.
- VMC is plain network messages, so Cuebot sends them the same way on **Windows, Linux and macOS**. Which system works
  depends on your 3D app: VSeeFace, for example, only runs on Windows (its site says Linux works only unofficially
  through Wine, and a Mac does not work). Cuebot can be on the same PC as the app or on another PC in your home network.
- No account or key.

VMC only goes one way: Cuebot sends, the app listens. Cuebot listens on nothing, so there are **no triggers** for VMC
apps, and Cuebot cannot tell whether the app heard it.

## Set it up

1. Switch on your app's **VMC receiver**:
    - **VSeeFace:** in **General settings**, enable the **VMC protocol receiver**
      ([VSeeFace](https://www.vseeface.icu/)). Under it are the **Track …** options. **Track face features** applies
      VSeeFace's own face tracking to the avatar's blend shapes, which can cover Cuebot's expressions. If Cuebot's
      expression does not show, untick **Track face features** first (VSeeFace's own advice for received data is to
      untick the **Track …** options so it is not overwritten). Cuebot's card also says to untick **Apply
      expressions**; VSeeFace's documentation does not name that box, so look for it in your version.
    - **VMagicMirror**, **VNyan**, **Warudo**: look for "VMC" or "VMC protocol" in the settings and switch on
      receiving. For Warudo see [Warudo › Expressions over VMC](warudo.md#expressions-over-vmc).
2. Check the port number. Most apps use **39539**, which is Cuebot's default.
3. In Cuebot open the VMC card and press **Connect**. The status says "Sending VMC to 127.0.0.1:39539".
4. Type an expression like `Joy` into **Test expression** and press **Show for 3 seconds**. Watch your avatar.
5. In an action, use **Show avatar expression (VMC)** and pick an expression. Set **For (seconds)** so it is held
   and then goes away by itself.

## Every setting on the card

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The PC where your 3D app runs. `127.0.0.1` means this same PC. | `127.0.0.1` |
| **Port** | The port of your app's VMC receiver. | `39539` |
| **Connect automatically on startup** | Gets VMC ready as soon as Cuebot starts. | Off |
| **Connect** / **Disconnect** | Starts or stops sending VMC. | |
| **Test expression** + **Show for 3 seconds** | Shows this expression on your avatar for 3 seconds, as a test. | `Joy` |

## Steps (sub-actions)

Both are in the category **VMC (3D avatars)**.

| Step | What it does | Settings |
| --- | --- | --- |
| **Show avatar expression (VMC)** | Makes your avatar show an expression. | **Expression**; **Strength**: 0 to 1, or a percentage like `50%` (empty = full); **For (seconds)**: how long before it goes back to 0 (empty = no end) |
| **Clear avatar expressions (VMC)** | Sets the named expressions back to 0 and stops any that are being held. | **Expressions**: names separated by commas (default `Joy, Angry, Sorrow, Fun, Surprised`) |

**For (seconds)** matters: with it, Cuebot sends the expression ten times a second for that long and then sets it back
to 0, because apps expect a steady stream. **Without** it, Cuebot sends the expression only **once**. Many apps
overwrite that at once with their own tracking or expressions, so use **For (seconds)**. Setting the same expression
again replaces a hold that is still running.

**Show avatar expression (VMC)** puts the strength it sent (0 to 1) into `%vmc.strength%`. Full details:
[VMC sub-actions](../../../reference/sub-actions/vmc-3d-avatars.md).

## Expression names

Names are case-sensitive: `Joy` works, `joy` does not. Every VRM avatar has `Joy`, `Angry`, `Sorrow` and `Fun` (and
`Neutral`, the mouth shapes `A`, `I`, `U`, `E`, `O`, `Blink`, `Blink_L`, `Blink_R` and `LookUp`, `LookDown`,
`LookLeft`, `LookRight`). Most VRoid avatars also have `Surprised`, but it is not one of the standard VRM expressions,
so some avatars do not have it. Yours may have more: use the exact name from your avatar. The **Expression** box
suggests the standard names.

## Something wrong?

| What you see | What to do |
| --- | --- |
| Nothing happens on the avatar | Check that the app's VMC receiver is on, the port matches, and only one app listens on that port. Then use **For (seconds)**: a single message is often overwritten by the app's own tracking. In VSeeFace, untick **Track face features** (see above). |
| "Could not open VMC: …" | Cuebot could not open its network connection. Check **Host** and **Port**. |
| "Strength is a number from 0 to 1, or a percentage (got '…')." | Type a number like `0.5` or a percentage like `50%`. |
| "Seconds must be more than 0, or empty to keep the expression." | Type a number above 0 into **For (seconds)**, or leave it empty. |
| "Name at least one expression." | **Clear avatar expressions (VMC)** needs at least one name. |
