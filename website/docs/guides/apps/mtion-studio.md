# mtion studio

!!! danger "mtion has shut down"
    mtion studio (later called **mtion worlds**) shut down its servers in August 2025, as its makers announced in their
    [Steam news](https://steamcommunity.com/app/1920720/allnews/). They also announced an offline edition. This page only
    helps if you still have a copy of mtion that runs. Nobody knows yet whether the offline edition keeps the local
    connection Cuebot uses.

mtion studio was an app for 3D stream scenes and avatars. Your scene is called a **clubhouse**. Inside a clubhouse you
can make **external triggers**: things other apps may set off, like confetti or an avatar dance. Cuebot can fire those
triggers from any action. For example: when someone subscribes, Cuebot fires your "Celebrate" trigger and your avatar
cheers.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **mtion**, card **Developer API**. ++ctrl+k++ finds pages and
    cards, not this sub-page: type "stream apps" there, then click **mtion** in the list under **OBS & Stream Apps**.

![The mtion sub-page: the Developer API card with Host, Port, Check every, Start watching, Stop, Check now, the clubhouse and the External triggers list](../../assets/shots/apps/connect-obs-stream-apps-mtion.png)

!!! warning "Experimental"
    mtion support is checked by Cuebot's tests only, never with a real mtion. mtion shut down its servers in August
    2025; an offline edition was announced. See [What's experimental](../help/experimental.md).

## What you need

- mtion studio, open on the same computer as Cuebot.
- Nothing to switch on and no key or password: while mtion studio is open, Cuebot can reach it at
  `http://localhost:35393`.

## Set it up

**In mtion studio:** open your clubhouse and add the external triggers you want Cuebot to use. Give each a clear name,
like `Confetti`.

**In Cuebot:**

1. Open **Connect › OBS & Stream Apps › mtion**.
2. Leave **Host** at `localhost` and **Port** at `35393`.
3. Click **Start watching**.

**Did it work?** The status says **mtion studio: Night Owl Lounge** (your clubhouse's name), **Clubhouse** shows it, and
**External triggers** lists the triggers in it. Click **Fire** next to one to test it. If no clubhouse is open, the
status says **mtion studio is running (no clubhouse open)**.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Host** | The computer where mtion studio runs. `localhost` means this computer. | `localhost` |
| **Port** | The door number Cuebot knocks on. Only change it if you changed it in mtion too. | `35393` |
| **Check every (s)** | How often Cuebot looks whether mtion is open and which triggers it has (1 to 3600). | `5` |
| **Watch for mtion studio on startup** | Starts watching as soon as Cuebot starts. | Off |

Buttons: **Start watching** (keeps checking), **Stop** (stops checking) and **Check now** (looks once, right away).
Settings are stored in `streamapps.json`.

## Triggers

Add them on **Automation › Actions** with **+ Add trigger**, in the **mtion studio** group.

| Trigger | Runs when… | Useful variables |
| --- | --- | --- |
| **mtion studio started** | Cuebot notices mtion studio is open and answering | |
| **mtion studio closed** | mtion studio stops answering, for example when you close it | `%reason%` |
| **Clubhouse changed** | You open another clubhouse. **Clubhouses** filters by name or id | `%mtion.clubhouse.name%`, `%mtion.clubhouse.id%`, `%mtion.oldClubhouse.name%`, `%mtion.oldClubhouse.id%` |
| **Trigger sent to mtion** | Cuebot sent an external trigger with a **Send trigger** step. **Triggers** filters by name or id. It does not hear triggers mtion sets off by itself | `%mtion.trigger.name%` |

All variables are on the [mtion studio triggers page](../../reference/triggers/mtion-studio.md).

## Sub-actions

| Sub-action | What it does |
| --- | --- |
| **Send trigger** | Fires an external trigger in the open clubhouse. **Trigger** is its name (or id). **Parameters** are extra values, one per line as `name=value`, like `Amount=5`. For a list-type value, give the option's number, starting at 0. |
| **Get active clubhouse** | Puts the open clubhouse in `%mtion.clubhouse.name%` and `%mtion.clubhouse.id%`. |
| **Get external triggers** | Puts the trigger names in `%mtion.triggerNames%` (a list with commas) and the count in `%mtion.triggerCount%`. |

After **Send trigger**, `%mtion.trigger.found%` says whether the trigger exists and `%mtion.trigger.sent%` whether
mtion accepted it. All steps set `%mtion.running%`.

All fields are on the [mtion studio sub-actions page](../../reference/sub-actions/mtion-studio.md). Scripts can use the
[mtion functions](../../reference/script-functions/mtion.md).

## Examples

**Celebrate a sub.**

1. In mtion, add an external trigger called `Celebrate` to your clubhouse.
2. In Cuebot, make an action called `mtion celebrate` with your platform's subscription trigger.
3. Add **mtion studio › Send trigger** with **Trigger** `Celebrate`.

**Confetti amount from bits.**

1. Give your `Confetti` trigger a number parameter called `Amount` in mtion.
2. Make an action with the trigger for cheers (bits).
3. Add **mtion studio › Send trigger** with **Trigger** `Confetti` and **Parameters** `Amount=` followed by the bits
   variable.

## On the mtion side

mtion had a small local developer connection: a web address on your own computer (`http://localhost:35393`), with no
key. mtion's own documentation for it is no longer online, so Cuebot follows how it worked before the shutdown. News
about the shutdown and the offline edition is on [mtion's Steam page](https://steamcommunity.com/app/1920720/allnews/).

## Something wrong?

| Cuebot says | What to do |
| --- | --- |
| **mtion studio is not running (http://localhost:35393/); checking every 5 s** | Open mtion studio. Cuebot finds it by itself. If your copy no longer starts, it cannot work: mtion has shut down. |
| **mtion studio is running (no clubhouse open)** | Open a clubhouse in mtion. |
| `%mtion.trigger.found%` is false | The trigger is not in the open clubhouse. Check the name, or open the right clubhouse. |
| **mtion trigger '…' has no parameter '…' (it has: …)** | Use one of the parameter names listed in the message. |
| **mtion parameter '…' needs a number** / **needs true or false** / **is an enum: give the option's number, 0 for the first** | Give the value in the form the message asks for. |
