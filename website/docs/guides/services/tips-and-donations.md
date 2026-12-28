# Donations

People can support you on many tip sites. Cuebot listens to those sites and turns each tip or donation into a
trigger: the start of an action. Example: CozyCass tips $5 on Streamlabs, and Cuebot thanks her in chat and shows an
alert on your overlay. You connect each site once, and then it works by itself.

!!! tip "Where to find it"
    **Connect** (left rail) › **Donations**. Pick a service in the **Services** list on the left; its settings open on
    the right. Or press ++ctrl+k++ and type "donations".

![Connect > Donations with Streamlabs picked in the Services list and its settings on the right](../../assets/shots/donations/connect-donations.png)

Keys and tokens you type in are hidden on screen, stored locked (encrypted) on your computer, and never written to the
log.

## Pick your service

The **Services** list shows the services in this order. Each one has its own page with the full steps:

| Service | What you need | Page |
| --- | --- | --- |
| **Streamlabs** | The **Socket API Token** from Streamlabs (or connect your own Streamlabs app). | [Streamlabs](streamlabs.md) |
| **StreamElements** | The **JWT token** of your StreamElements channel. | [StreamElements](streamelements.md) |
| **TipeeeStream** | The **API key** from your TipeeeStream account. | [TipeeeStream](tipeeestream.md) |
| **DonorDrive** (Extra Life and other charities) | No key: the charity and your **participant or team id**. | [DonorDrive](donordrive.md) |
| **TreatStream** | Nothing to paste: **Sign in with TreatStream** in your browser. | [TreatStream](treatstream.md) |
| **Pally.gg** | An **API key** from Pally.gg. | [Pally.gg](pally.md) |

Ko-fi, Patreon, Throne, Fourthwall, Shopify and Buy Me a Coffee work differently: they send webhooks, through a relay.
See [Webhooks](webhooks.md).

### What the list tells you

Each service in the list has a dot, its state, and sometimes a small tag:

| You see | It means |
| --- | --- |
| Green dot | Connected: tips can arrive. |
| Red dot | Something went wrong. The service's panel shows the error in red. |
| Grey dot | Not connected (yet). |
| The line under the name | The state, like **Connected**, **Connecting** or **Disconnected**. |
| A tag like **Untested** | How well this connection has been checked. See [What's experimental](../help/experimental.md). |

## Set it up

The steps are the same for every service:

1. Click the service in the **Services** list.
2. Paste the key (or click **Sign in with TreatStream**, for TreatStream).
3. Click **Connect**. The dot turns green and the status line says **Connected**.
4. Leave **Connect automatically on startup** ticked, so it connects every time Cuebot starts.
5. Pick a kind of event in the list next to **Send test event** (for example **donation**) and click
   **Send test event**. Your actions run with `%isTest%` = True. Nothing is sent to the real service.
6. Click **Last events** (below the service) to open the card, if it is folded. The test is listed there, newest
   first.

**Disconnect** stops listening. Your saved settings stay.

The **Last events** card keeps the last 50 events of each service while Cuebot runs.

## What a tip does

Each tip, donation or treat then:

- starts its triggers: see the service's page, or the [trigger reference](../../reference/triggers/index.md) under
  the service's name;
- shows an alert in your [alert box](../overlays/alerts.md#which-events-become-which-alert):
    - tips are **Tip / donation** alerts. A TreatStream treat is a tip alert too, with the treat as its text;
    - charity donations (DonorDrive, and charity gifts through Streamlabs or StreamElements) are **Charity
      donation** alerts;
    - merch bought through Streamlabs or StreamElements is a **Merch** alert;
- goes into the activity feed, the [credits](../chat/credits.md) and spoken events.

**One action for every site:** the **Activity (any platform)** trigger with **Kind** set to **Tip** runs for tips from
all of them, and from Twitch, Ko-fi and the rest. Its **Platform** box picks one site if you want. See the
[trigger reference](../../reference/triggers/chat-all-platforms.md#activity-any-platform).

### Trigger settings every service shares

| Setting | What it does | Default |
| --- | --- | --- |
| **Minimum amount** | Only run for at least this much. Lets one action handle small tips and another the big ones. | `0` (any) |
| **Maximum amount (0 = no limit)** | Only run up to this much. | `0` (no limit) |
| **Currencies** | Only these currency codes, with commas, like `USD, EUR`. Cuebot does not convert between currencies. | empty (any) |
| **Include test events** | Ticked: **Send test event** also runs this action. Untick it to run only for real tips. | ticked |

Triggers for tips and donations (and Super Chats and the StreamElements tip moderation triggers) have all four. Some
triggers without an amount, like Streamlabs **Merchandise**, **Loyalty store redemption** and **Prime gift**,
StreamElements **Store redemption**, TreatStream **Treat** and DonorDrive **Profile updated**, have only **Include test
events** (plus an item or treat filter). The service pages list every trigger.

## Relayed events

Streamlabs, StreamElements and TipeeeStream also pass on follows, subs, cheers and raids from Twitch or YouTube. Each
has an **Also publish…** box for this, off by default. Leave it off if Cuebot already hears Twitch or YouTube
directly, or each event runs your actions twice.

On YouTube, a relayed "follow" is a new YouTube **subscriber**, and a relayed "subscription" is a **channel
membership** (Streamlabs' own docs say so).

Hosts never arrive any more: Twitch removed hosting in 2022. The **Relayed host (legacy, never sent)** triggers stay
only so older actions still load.

## More than tips

- **Streamlabs** can do more (alert box control, the wheel, jar and credits, media share, loyalty points and fetching
  donations missed while the connection was down) once you connect your own Streamlabs app: see
  [Streamlabs](streamlabs.md).
- **StreamElements** also does tip moderation, going live, session data, its chatbot, store, contests and song
  requests: see [StreamElements](streamelements.md).
- **Pally.gg**'s **Replay Alert** button plays an old tip again: see [Pally.gg](pally.md#replay-alert).
- **DonorDrive** also tells you about incentives and the total raised: see [DonorDrive](donordrive.md).

!!! warning "Partly checked"
    Some of these connections have not been tried with a real account yet, and no real tip has come in through Cuebot.
    Use **Send test event** to check your actions. See [What's experimental](../help/experimental.md).

## Something wrong?

| Problem | What to do |
| --- | --- |
| The dot stays grey after **Connect** | Read the status line under the buttons. Most often the key is missing or wrong: copy it again from the service. |
| The dot is red | The red text in the service's panel says why. Fix it and click **Connect** again. |
| Follows or subs run twice | Untick the **Also publish…** box of that service. |
| **Send test event** runs an action you only want for real tips | Untick **Include test events** in that action's trigger. |
| A trigger with a currency filter never runs | **Currencies** must match the code the service sends, like `USD`. Leave it empty for any currency. |
| Nothing arrives after a restart | Tick **Connect automatically on startup**, or click **Connect**. |
