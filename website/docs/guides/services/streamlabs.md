# Streamlabs

Cuebot connects to Streamlabs for donations, charity donations, merch, Cloudbot loyalty store redemptions and Prime
gifts. Example: Night Owl donates $10, and Cuebot thanks them in chat. If you also connect your own Streamlabs app,
Cuebot can control your Streamlabs alert box (skip, pause, mute, custom alerts, alert profiles), spin the wheel, empty
the tip jar, roll the credits, drive media share, read and change Cloudbot loyalty points, and fetch donations it
missed while the connection was down.

Streamlabs Desktop (the streaming app) is a separate connection: see [Streamlabs Desktop](../apps/streamlabs-desktop.md).

!!! tip "Where to find it"
    **Connect** (left rail) › **Donations** › **Streamlabs** in the **Services** list. Or press ++ctrl+k++ and type
    "donations".

![Connect > Donations with Streamlabs picked: the Socket API token box, the own-app section opened, Connect and Send test event](../../assets/shots/donations/connect-donations.png)

## Set it up (donations only)

1. Copy your **Socket API Token** from Streamlabs (see [On the Streamlabs side](#on-the-streamlabs-side)).
2. In Cuebot, click **Connect** in the left rail, then **Donations**.
3. Click **Streamlabs** in the **Services** list.
4. Paste the token into the **Socket API token** box. The line below it shows the saved token as dots.
5. Click **Connect**. The status line says **Connected**.
6. Pick **donation** in the list and click **Send test event** to check that your actions react. Nothing is sent to
   Streamlabs.

That is all you need for the donation triggers.

## Connect your own Streamlabs app (optional)

The Streamlabs steps (category **Streamlabs** when you add a step) and the missed-donation back-fill use Streamlabs'
REST API, which needs an app of your own. Streamlabs does not let a desktop program ship its secret, so you register
your own app once.

1. Register the app on Streamlabs (see [On the Streamlabs side](#on-the-streamlabs-side)).
2. In Cuebot, open the Streamlabs panel. If the section is folded, click
   **Optional: connect your own Streamlabs app (alerts, wheel, points, back-fill)** to open it. (It starts open once
   a Client ID is saved or you are signed in.)
3. Paste the **Client ID** and the **Client secret**.
4. Check that the address next to **Redirect port** (`http://localhost:8914/callback`) is the redirect URL you gave
   your Streamlabs app.
5. Click **Connect with Streamlabs**. Your browser opens. Log in there and allow your app.
6. The text next to the buttons says *Connected as …*, with your linked Twitch and YouTube accounts. The socket token
   is filled in too.

!!! info "5 requests a minute until Streamlabs approves your app"
    An app Streamlabs has not approved (their *testing* tier) may make **5 requests a minute**. Cuebot waits instead
    of failing when you press buttons faster than that. If you submit the app and Streamlabs approves it, raise
    **Requests per minute** (up to 2400). Cuebot also holds custom alerts and added donations to 2 a minute, on top
    of that limit.

!!! warning "Experimental"
    The REST features were built from Streamlabs' documentation and tested against a pretend Streamlabs. They have not
    been tried with a real Streamlabs app yet. See [What's experimental](../help/experimental.md).

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Socket API token** | The secret code that lets Cuebot hear your donations. Hidden as dots. | empty |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | ticked |
| **Also publish the Twitch/YouTube events Streamlabs relays (follows, subs, bits, raids, Super Chats)** | Also runs the "Relayed …" triggers. Leave it off if Twitch or YouTube is connected to Cuebot directly, or they run twice. | off |
| **Client ID** | The public id of your own Streamlabs app. | empty |
| **Client secret** | The secret code of your own Streamlabs app. Hidden as dots. | empty |
| **Redirect port** | The port Streamlabs sends you back to after you allow the app (1024 to 65535). Change it only if another program already uses 8914, and then change the redirect URL in your Streamlabs app to match. | `8914` |
| **Connect with Streamlabs** | Opens Streamlabs in your browser to allow your app. | |
| **Forget app connection** | Forgets the app sign-in on this computer. The socket token stays, so donations keep arriving. | |
| **Fetch donations missed while the connection was down** | After a reconnect, Cuebot asks Streamlabs for donations made meanwhile and runs them. Needs your app. | ticked |
| **Points channel** | The channel Cloudbot loyalty points belong to. Filled from your linked Twitch account when you connect. | empty |
| **Requests per minute** | How many requests Cuebot sends to Streamlabs a minute (1 to 2400). Extra requests wait. | `5` |
| **Show a Streamlabs test alert** | Asks Streamlabs to play a test donation alert in your Streamlabs alert box (on stream). | |
| **Connect** / **Disconnect** | Starts or stops listening. Your settings stay. | |
| **Send test event** | Sends a pretend event to your own actions: **donation**, **charity**, **merch** or **loyalty**. There are no test samples for relayed events or Prime gifts. | |

## Triggers

All are under **Streamlabs** when you add a trigger. The full list of variables is in the
[Streamlabs trigger reference](../../reference/triggers/streamlabs.md).

| Trigger | Runs when | Main variables |
| --- | --- | --- |
| **Donation** | Someone donates. Also has **Include donations fetched after a reconnect**. | `%user%`, `%amount%`, `%currency%`, `%formattedAmount%`, `%message%`, `%donationId%`, `%isBackfill%` |
| **Charity donation** | Someone gives to your Streamlabs charity campaign. | `%user%`, `%amount%`, `%formattedAmount%`, `%message%`, `%charityName%` |
| **Merchandise** | Someone buys from your Streamlabs merch store. | `%user%`, `%product%`, `%message%`, `%imageUrl%` |
| **Loyalty store redemption** | A viewer spends Cloudbot points in your loyalty store. | `%user%`, `%product%`, `%message%` |
| **Prime gift** | Someone gives away a Twitch Prime sub. | `%user%`, `%recipient%`, `%gift%` |
| **Relayed follow** | Streamlabs passes on a follow. | `%user%`, `%platform%` |
| **Relayed subscription** | Streamlabs passes on a sub. | `%user%`, `%months%`, `%tier%`, `%subType%`, `%gifter%`, `%isGift%`, `%isResub%` |
| **Relayed bits** | Streamlabs passes on a cheer. Setting **Minimum bits**. | `%user%`, `%bits%`, `%message%` |
| **Relayed raid** | Streamlabs passes on a raid. Setting **Minimum viewers**. | `%user%`, `%viewers%` |
| **Relayed Super Chat** | Streamlabs passes on a YouTube Super Chat. | `%user%`, `%amount%`, `%formattedAmount%`, `%message%` |
| **Relayed host (legacy, never sent)** | Never: Twitch removed hosting in 2022 and Mixer closed in 2020. Kept so older actions load. | |
| **Connected** / **Disconnected** | Cuebot connects to or loses Streamlabs. | `%service%`, `%reason%` |

The money triggers have **Minimum amount**, **Maximum amount (0 = no limit)**, **Currencies** and **Include test
events**. **Merchandise**, **Loyalty store redemption** and **Prime gift** have only **Include test events**. The
relayed triggers run only when the **Also publish…** box is ticked.

On YouTube, a relayed **follow** is a new YouTube subscriber, and a relayed **subscription** is a channel member
(`%tier%` holds the membership level).

## Steps

You need your own Streamlabs app connected for these.

| Step | What it does |
| --- | --- |
| Control Streamlabs alerts | Skip the alert on screen, pause or resume the queue, mute or unmute alert sounds, show or hide the media share video |
| Get Streamlabs alert queue status | Sets `%slAlertsPaused%` |
| Show a custom Streamlabs alert | Your own text, image, sound and duration in the alert box, styled like a donation, follow, subscription or host alert |
| Send Streamlabs test alert | Streamlabs' own test alert, shown on stream. Twitch: follow, subscription, donation, host, bits, raid. YouTube: new subscriber (**Follow**), subscription, membership, Super Chat, donation |
| Switch Streamlabs alert profile | By profile name, e.g. a calmer set while Just Chatting |
| Spin the Streamlabs wheel / Empty the Streamlabs tip jar / Roll the Streamlabs credits | One click each. Credits only roll while you are live |
| Control Streamlabs media share | Play, pause, skip, volume up or down (**Change by**, 1 when empty), and requests, autoplay, auto-show or moderation on/off |
| Get latest Streamlabs donations | Up to 100. With a **Currency** the amounts are converted to it. Sets `%slDonationCount%` and, numbered from 0, `%slDonation0User%`, `%slDonation0Amount%`, `%slDonation0FormattedAmount%`, `%slDonation0Message%` … |
| Get top Streamlabs donors | Adds up the last 100 donations, converted to one currency (default USD). Sets `%slTopDonorCount%`, `%slTopDonor0User%`, `%slTopDonor0Total%`, `%slTopDonor0FormattedTotal%` … |
| Add a donation to Streamlabs | Records cash or another offline donation so goals count it |
| Get / Add / Set Streamlabs points, Give everyone Streamlabs points, Reset everyone's Streamlabs points | Cloudbot loyalty points; uses the **Points channel** |
| Get Streamlabs points leaderboard | Sets `%slPointsLeaderCount%`, `%slPointsLeader0User%`, `%slPointsLeader0Total%` … |

See the [Streamlabs step reference](../../reference/sub-actions/streamlabs.md). Script functions:
`streamlabs.alertQueue`, `streamlabs.createAlert`, `streamlabs.getDonations`, `streamlabs.getPoints`,
`streamlabs.addPoints`, `streamlabs.widget` and `streamlabs.isSignedIn` (see the
[script function reference](../../reference/script-functions/streamlabs.md)).

## Missed donations

With your app connected and **Fetch donations missed while the connection was down** ticked, Cuebot asks Streamlabs for
the donations made while the socket was reconnecting (for example after a Wi-Fi blip) and runs them. They carry
`%isBackfill%` = True, and the **Donation** trigger has an **Include donations fetched after a reconnect** box if you
would rather skip them. Donations already heard live are never run twice. Event lists, goals and totals count them;
the alert box does not pop them up (see [Missed alerts](../overlays/alerts.md#missed-alerts-catch-up)).

## On the Streamlabs side

You need a free Streamlabs account.

**The Socket API Token** (for donations):

1. Log in to streamlabs.com and open your dashboard's API settings:
   [streamlabs.com/dashboard#/settings/api-settings](https://streamlabs.com/dashboard#/settings/api-settings).
2. Open the **API Tokens** tab and copy **Your Socket API Token**.

Streamlabs' developer docs do not show this page; they only describe the token
([Socket API](https://dev.streamlabs.com/docs/socket-api)). The address above is the one Streamlabs users share. If
Streamlabs moved it, look in your dashboard settings for "API Settings" and a "Socket API Token". Or connect your own
app (below): that fills the token in for you.

**Your own app** (optional, for the steps and back-fill), as in
[Register your application](https://dev.streamlabs.com/v1/docs/register-your-application):

1. Open [streamlabs.com/dashboard#/oauth-clients/register](https://streamlabs.com/dashboard#/oauth-clients/register).
2. Fill in a **name** and **description** (any text, like "Cuebot for CozyCass").
3. Set the **redirect URI** to the address shown in Cuebot: `http://localhost:8914/callback`.
4. Add your own Streamlabs account to the **whitelisted users**. Until Streamlabs approves an app, only up to 10
   whitelisted users can use it.
5. Save, then copy the **Client ID** and **Client Secret** into Cuebot.

Limits ([API tiers](https://dev.streamlabs.com/v2.0/docs/tiers)): an app in the testing tier may make 5 requests a
minute; an approved one up to 2400. Rolling the credits only works while you are live: Streamlabs refuses it
otherwise.

## Good to know

- **Relayed bits**: `%bitsId%` is the cheer's id. Streamlabs' sample sends no user id, so `%userId%` is usually empty.
- **Charity donations, merch, loyalty store redemptions and Prime gifts** are not documented by Streamlabs; Cuebot reads
  them from a best guess at their shape. If one of their variables comes out empty, please report it.
- Relayed subscriptions carry `%subType%` (like `resub` or `subgift`), `%isGift%`, `%isResub%` and `%emotes%`.

## Something wrong?

| Problem | What to do |
| --- | --- |
| No donations arrive | Copy the Socket API Token again (it changes if you reset it on Streamlabs) and click **Connect**. |
| **Connect with Streamlabs** fails or the browser shows an error | The redirect URL in your Streamlabs app must be exactly the address next to **Redirect port**. Your Streamlabs account must be a whitelisted user of the app. |
| Port 8914 is already in use | Pick another **Redirect port**, then change the redirect URL in your Streamlabs app to the new address. |
| Steps are slow | Your app is in the testing tier (5 requests a minute). Cuebot waits instead of failing. |
| **Roll the Streamlabs credits** does nothing | Streamlabs only rolls credits while you are live. |
| Follows or subs run twice | Untick **Also publish the Twitch/YouTube events Streamlabs relays**. |
| A charity, merch, loyalty or Prime gift variable is empty | These events are not documented by Streamlabs. Please report it. |
