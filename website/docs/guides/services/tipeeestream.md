# TipeeeStream

TipeeeStream is a tip site for streamers: viewers send you money with a message. Cuebot listens to your TipeeeStream
account, and each donation becomes a trigger. Example: Kitsune donates 5 euros, and Cuebot thanks them in chat and
shows a tip alert on your overlay.

!!! tip "Where to find it"
    **Connect** (left rail) › **Donations** › **TipeeeStream** in the **Services** list. Or press ++ctrl+k++ and type
    "donations".

![Connect > Donations with TipeeeStream picked: the API key box, the optional user name, Connect and Send test event](../../assets/shots/donations/connect-donations-tipeeestream.png)

## What you need

- A TipeeeStream account.
- Its **API key**: a secret code that lets Cuebot hear your donations (see
  [On the TipeeeStream side](#on-the-tipeeestream-side)).

## Set it up

1. Copy your API key from TipeeeStream (see [On the TipeeeStream side](#on-the-tipeeestream-side)).
2. In Cuebot, click **Connect** in the left rail, then **Donations**.
3. Click **TipeeeStream** in the **Services** list.
4. Paste the key into **API key**. Under the box it now says **Saved token:** with dots and the last few letters.
5. Optional: type your TipeeeStream name into **TipeeeStream user name (optional)**. You can leave it empty.
6. Click **Connect**. The status line says **Connected** and "Connected to TipeeeStream (Socket.IO v2)" or
   "(Socket.IO v4)". Cuebot tries both kinds of connection and uses the one that works.
7. Pick **donation** in the list and click **Send test event**. It appears in the **Last events** card, and your actions
   run (with `%isTest%` = True). Nothing is sent to TipeeeStream.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **API key** | The secret code from TipeeeStream. Hidden as dots. | empty |
| **TipeeeStream user name (optional)** | Your TipeeeStream name, sent when Cuebot joins your room. When it is empty, Cuebot sends "cuebot"; TipeeeStream does not seem to check it. | empty |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | ticked |
| **Also publish the follows, subs, cheers, raids and hosts TipeeeStream relays** | Also runs the "Relayed …" triggers. Leave it off if Cuebot already hears Twitch or YouTube directly, or each follow runs your actions twice. | off |
| **Connect** / **Disconnect** | Starts or stops listening. Your settings stay. | |
| **Send test event** | Sends a pretend event to your own actions: **donation**, **follow** or **subscription**. There are no cheer or raid samples. | |

## Triggers

All are under **TipeeeStream** when you add a trigger. Full details:
[TipeeeStream triggers](../../reference/triggers/tipeeestream.md).

| Trigger | When it runs | Useful variables |
| --- | --- | --- |
| **Donation** | Someone donates through TipeeeStream. | `%user%`, `%amount%`, `%currency%`, `%formattedAmount%`, `%message%`, `%fees%` |
| **Relayed follow** | TipeeeStream passes on a follow. | `%user%`, `%platform%` |
| **Relayed subscription** | TipeeeStream passes on a sub. | `%user%`, `%months%`, `%message%` |
| **Relayed cheer** | TipeeeStream passes on a cheer. Setting **Minimum bits**. | `%user%`, `%bits%`, `%message%` |
| **Relayed raid** | TipeeeStream passes on a raid. Setting **Minimum viewers**. | `%user%`, `%viewers%` |
| **Relayed host (legacy, never sent)** | Never: Twitch removed hosting in 2022. Kept so older actions load. | |
| **Connected** / **Disconnected** | Cuebot connects, or the connection ends. | `%service%`, `%reason%` |

The relayed triggers run only with the **Also publish…** box ticked.

The **Donation** trigger has **Minimum amount**, **Maximum amount (0 = no limit)**, **Currencies** and **Include test
events**, so one action can thank small tips and another can do something big for large ones. Cuebot does not convert
currencies.

A donation also has these variables:

| Variable | What it holds |
| --- | --- |
| `%username%` | The donor's name, like `%user%` |
| `%avatar%` | The picture of the TipeeeStream account the event belongs to (your own, not the donor's) |
| `%tipeeStreamId%` | TipeeeStream's id for this donation |
| `%campaignId%` | The campaign it belongs to, if any |
| `%recurring%` | True for a monthly donation |
| `%timestamp%` | When it happened |
| `%platform%` | Where it came from, when TipeeeStream says |
| `%isSimulation%` | True when it was sent with TipeeeStream's own test (see below) |

Each donation also shows a **Tip / donation** alert in your [alert box](../overlays/alerts.md), and goes into the
activity feed, the credits and spoken events. Script functions: [tipeeestream.*](../../reference/script-functions/tipeeestream.md).

## Examples

**Thank every donor in chat**

1. Make an action called "TipeeeStream thanks".
2. Add the trigger **TipeeeStream > Donation**.
3. Add the sub-action **Send chat message (any platform)** with
   `Thank you %user% for the %formattedAmount%! %message%`.
4. Click **Send test event** on the TipeeeStream panel to try it.

**A big moment for big tips**

1. Make an action called "Big tip".
2. Add the trigger **TipeeeStream > Donation** and set **Minimum amount** to `50`.
3. Add what you like: an OBS scene change, a sound, a [Show alert](../../reference/sub-actions/overlays.md#show-alert)
   with a special design.

## On the TipeeeStream side

You need a TipeeeStream account. TipeeeStream's
[Socket.IO documentation](https://api.tipeeestream.com/api-doc/socketio) points to the key's page:

1. Log in to tipeeestream.com.
2. Open **My dashboard**, then the API key page:
   [tipeeestream.com/dashboard/api-key](https://www.tipeeestream.com/dashboard/api-key).
3. Copy the **API key**. Keep it private: anyone with it can read your donations.

If the page moved, look in your dashboard's account settings for "API".

## Something wrong?

| You see | What to do |
| --- | --- |
| "Enter your TipeeeStream API key first." | Paste the key into **API key**, then click **Connect**. |
| "TipeeeStream rejected the API key. Copy it again from your TipeeeStream account (API)." | The key is wrong or was changed. Copy it again and click **Connect**. |
| **Reconnecting** (with a reason) | The connection dropped. Cuebot tries again by itself, waiting a little longer each time (up to a minute). |
| Follows or subs run twice | Untick **Also publish the follows, subs, cheers, raids and hosts TipeeeStream relays**. |
| The test works but real donations do not arrive | Check that the key belongs to the TipeeeStream account that gets the donations. TipeeeStream may offer a button that simulates an alert; Cuebot treats such an event (its reference starts with "simulation") as a real donation with `%isSimulation%` = True. TipeeeStream does not document that button, so this is not confirmed. |

!!! warning "Not checked yet"
    Connecting to TipeeeStream has not been confirmed with a real account, and no real donation has come in through
    Cuebot. Cuebot was built from TipeeeStream's own documentation and its example messages. Please tell us if it
    does not work. See [What's experimental](../help/experimental.md).

## How it works (for the curious)

Cuebot first checks the key with TipeeeStream's web API, so a wrong key gives a clear error instead of endless
retries. Then it asks TipeeeStream which server to use, opens a Socket.IO connection (an always-open line that
TipeeeStream pushes messages through) and joins your room. The key is stored locked in `donations.json` in your
[profile folder](../help/your-data.md) and is never written to the log.
