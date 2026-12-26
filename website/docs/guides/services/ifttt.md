# IFTTT

IFTTT ("If This Then That") connects hundreds of apps and smart-home devices. Cuebot can tell IFTTT that something
happened, and your IFTTT applet then does the rest. Example: someone raids you, Cuebot tells IFTTT `stream_raid`, and
IFTTT flashes your smart lights or sends a notification to your phone.

This page is about Cuebot **sending** to IFTTT. To let IFTTT start a Cuebot action, use a
[custom webhook](custom-webhooks.md#ifttt) instead.

!!! tip "Where to find it"
    IFTTT has no page of its own. You use it as a step in an action: **Automation** (left rail) › **Actions** › pick
    an action › **+ Sub-action** › **IFTTT** › **Notification (basic)** or **Notification (advanced)**.

    Your key is saved once on **Connect** (left rail) › **Webhooks** › tab **Services** › card **IFTTT key**. Or press
    ++ctrl+k++ and type "IFTTT key".

## What you need

- An IFTTT account with a **paid plan**. IFTTT's **Webhooks** service is not part of the free plan
  ([IFTTT help](https://help.ifttt.com/hc/en-us/articles/115010230347)).
- Your **IFTTT Webhooks key**: a secret code that lets Cuebot start your applets. No relay is needed: Cuebot calls
  IFTTT directly.

## Set it up

**On the IFTTT side** ([IFTTT Webhooks service](https://ifttt.com/maker_webhooks)):

1. Open [ifttt.com/maker_webhooks](https://ifttt.com/maker_webhooks) and click **Documentation**. Copy the key shown at
   the top ("Your key is: ..."). In the IFTTT phone app it is under **Account** › **My services** › **Webhooks**.
2. Create an applet. For "If This", pick **Webhooks**, then:
    - **Receive a web request** for Cuebot's basic step, or
    - **Receive a web request with a JSON payload** for Cuebot's advanced step.
3. Give it an **Event name**, like `stream_alert`. Pick what happens in "Then That".

**In Cuebot:**

1. Click **Apps** in the left rail, then **Webhooks**.
2. Stay on the tab **Services** and open the card **IFTTT key**.
3. Paste your key into the box **IFTTT Webhooks key**. It shows as dots, and the line under it changes to
   "Saved: ..." with most of the key hidden.
4. Click **Automation** in the left rail, then **Actions**, and pick (or make) an action.
5. Click **+ Sub-action**, open **IFTTT**, and pick **Notification (basic)** (or **Notification (advanced)**).
6. Type the same **Event name** as in your applet. Leave **IFTTT Webhooks key** empty: the step then uses the key you
   saved in step 3.
7. Click **Test trigger…** (++f5++). Your applet runs a moment later.

!!! note "Keys inside steps"
    You can still paste a key into the step's own **IFTTT Webhooks key** box; it then wins over the saved key. A key
    typed there is saved inside the action as plain text and goes along when you export or share the action, so
    leave that box empty unless you really need a second key.

    IFTTT steps imported from Streamer.bot come without a key. Save your key in the **IFTTT key** card and they work.

## Every setting

**Card IFTTT key** (Connect › Webhooks › tab Services)

| Setting | What it does | Default |
| --- | --- | --- |
| **IFTTT Webhooks key** | The key every IFTTT step uses when its own key box is empty. Saved locked (encrypted) with Cuebot's other secrets, shown as dots, never written to the log. | Empty ("No key saved. IFTTT steps then need their own key.") |

**Step Notification (basic)**

| Setting | What it does | Default |
| --- | --- | --- |
| **Event name** | The event name of your applet's **Receive a web request** trigger, like `tip`. Must match exactly. | Empty (required) |
| **Text** | Sent to IFTTT as `Value1`. The box takes several lines; all of it, line breaks too, goes into `Value1`. Variables like `%user%` work. | Empty |
| **IFTTT Webhooks key** | Leave empty to use the key from the **IFTTT key** card. | Empty |

**Step Notification (advanced)**

| Setting | What it does | Default |
| --- | --- | --- |
| **Event name** | The event name of your applet's **Receive a web request with a JSON payload** trigger. | Empty (required) |
| **Values (one name=value per line)** | The values to send, one per line, like `user=%user%`. See below. | Empty |
| **IFTTT Webhooks key** | Leave empty to use the key from the **IFTTT key** card. | Empty |

How Cuebot reads **Values**:

- Each line is `name=value`. Spaces around the name and the value are removed.
- A line without `=` becomes a name with an empty value. Empty lines, and lines that start with `=`, are skipped.

Example:

```text
user=%user%
amount=%amount%
platform=%platform%
```

Cuebot sends all of them together as `ArgumentsJson` (text like `{"user":"CozyCass","amount":"5"}`). It also sends the
first five as `Argument1Name` / `Argument1Value` up to `Argument5Name` / `Argument5Value`, and the first three values
as `value1` to `value3`. Values after the fifth are only in `ArgumentsJson`.

**What your applet sees.** IFTTT's JSON trigger gives your applet the whole message as **one** ingredient,
`JsonPayload` (plus `EventName` and `OccurredAt`). It does not split it into `Value1` and so on. To use one value, like
the first value, add a **filter code** step (a paid IFTTT feature) that reads
`JSON.parse(MakerWebhooks.jsonEvent.JsonPayload).Argument1Value`
([IFTTT: Receive a web request with a JSON payload](https://ifttt.com/maker_webhooks/triggers/json_event)). If you only
need one piece of text, the basic step is simpler.

Full details of both steps: [IFTTT sub-actions](../../reference/sub-actions/ifttt.md).

## Examples

**Phone notification for tips**

1. In IFTTT, make an applet: **Webhooks** › **Receive a web request** with event `tip`, then **Notifications** › **Send
   a notification from the IFTTT app** with the text `{{Value1}}`.
2. In Cuebot, make an action called "Tip to phone" with the trigger **Activity (any platform)** (Kind **Tip**).
3. Add the sub-action **IFTTT** › **Notification (basic)** with **Event name** `tip` and **Text**
   `%user% tipped %amount% on %platform%`.

**Lights on a raid**

1. In IFTTT, make an applet: **Webhooks** › **Receive a web request** with event `stream_raid`, then your smart-light
   service's "flash" or "set colour" action.
2. In Cuebot, make an action with your platform's raid trigger and the sub-action **IFTTT** › **Notification (basic)**
   with **Event name** `stream_raid`.

## Something wrong?

When a step fails, the action's run shows why in [Action history](../actions/history.md).

| You see | What to do |
| --- | --- |
| "An IFTTT Webhooks key is required (ifttt.com/maker_webhooks → Documentation)." | Save your key in the **IFTTT key** card (or paste it into the step). Steps imported from Streamer.bot have no key of their own. |
| "Event name is required." | Type the event name from your applet. |
| "IFTTT refused the Webhooks key." | The key may be wrong, or you made a new one on IFTTT. Copy it again. |
| "IFTTT refused the notification: HTTP ..." | IFTTT said no for another reason. Check the event name and that your IFTTT plan includes Webhooks. |
| "Could not reach IFTTT: ..." | No internet, or IFTTT is down. Try again later. |
| The step works but the applet does nothing | The event name must match exactly. Use **Receive a web request with a JSON payload** for the advanced step, and the plain **Receive a web request** for the basic one. |
| The applet runs, but `{{Value1}}` is empty | You used the advanced step with a JSON applet. Use `JsonPayload` there, or switch to the basic step. |

!!! warning "Not checked yet"
    The IFTTT steps are checked by Cuebot's own tests only. Sending to a real IFTTT applet has not been tried yet. See
    [What's experimental](../help/experimental.md).

## How it works (for the curious)

The basic step sends `POST https://maker.ifttt.com/trigger/<event>/with/key/<key>` with `{"value1": "<text>"}`. The
advanced step sends to `.../trigger/<event>/json/with/key/<key>` with the values above. Cuebot hides the key in its
logs.
