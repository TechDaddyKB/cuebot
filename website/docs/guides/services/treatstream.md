# TreatStream

TreatStream lets viewers send you a real treat, like a pizza or a coffee, delivered to your door. Cuebot listens to
TreatStream, and each treat becomes a trigger. Example: Night Owl sends you a pizza, and Cuebot thanks them in chat and
shows a tip alert that says "Pizza".

!!! tip "Where to find it"
    **Connect** (left rail) › **Donations** › **TreatStream** in the **Services** list. Or press ++ctrl+k++ and type
    "donations".

![Connect > Donations with TreatStream picked: Sign in with TreatStream, the Advanced section opened, the access token box and Connect](../../assets/shots/donations/connect-donations-treatstream.png)

## What you need

- A TreatStream account.
- A web browser on the same computer, to sign in once.
- Only for copies of Cuebot without a TreatStream app of their own (mostly ones built from the source code): your own
  TreatStream "API app" (see [Your own TreatStream app](#your-own-treatstream-app)). Cuebot's release
  downloads have one built in.

## Set it up

1. In Cuebot, click **Connect** in the left rail, then **Donations**.
2. Click **TreatStream** in the **Services** list.
3. Look at **Advanced: use my own TreatStream app**. If it is open when you first come here, this copy of Cuebot has
   no TreatStream app of its own: set up your own first (next section), then come back.
4. Click **Sign in with TreatStream**. Your browser opens TreatStream. Log in there and allow Cuebot.
5. The browser shows "Cuebot is signed in to TreatStream. You can close this tab." In Cuebot, next to the buttons, it
   says **Signed in (token valid until** *date***)**, and Cuebot connects by itself.
6. The status line says **Connected** and "Connected to TreatStream".
7. Pick **treat** in the list and click **Send test event** to try your actions. Nothing is sent to TreatStream.

Each time Cuebot connects and the sign-in has less than a day left, it renews it by itself. A connection that stays
open is not renewed in the middle, but the next connect renews it. You only sign in again if TreatStream says no.

## Your own TreatStream app

An **API app** is a small entry in your TreatStream account that lets a program like Cuebot sign in. If this copy of
Cuebot has none built in, you make your own:

1. Create the app on TreatStream (see [On the TreatStream side](#on-the-treatstream-side)).
2. In Cuebot, open **Advanced: use my own TreatStream app** (click it if it is folded).
3. Paste the app's **Client ID** and **Client secret**.
4. Check that the address next to **Redirect port** (like `http://localhost:8913/callback`) is the Redirect URL of
   your TreatStream app.
5. Click **Sign in with TreatStream** again.

Leave both boxes empty to use Cuebot's own app, when this copy has one. With Cuebot's own app, the **Redirect port** box
is greyed out and says "(used only with your own app)": that app is registered with port 8913.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Sign in with TreatStream** | Opens TreatStream in your browser to sign in and allow Cuebot. | |
| **Sign out** | Forgets your TreatStream sign-in on this computer. | |
| **Client ID** (Advanced) | The public id of your own TreatStream app. Empty: Cuebot's own app. | empty |
| **Client secret** (Advanced) | The secret code of your own TreatStream app. Hidden as dots. | empty |
| **Redirect port** (Advanced) | The port TreatStream sends your browser back to after signing in (1024 to 65535). Only used with your own app. Change it only if another program uses 8913, and then change the Redirect URL of your app to match. | `8913` |
| **Access token (filled in by signing in)** | The pass Cuebot gets when you sign in. You normally never type here. Hidden as dots. | empty |
| **Connect automatically on startup** | Ticked: Cuebot connects by itself every time it starts. | ticked |
| **Connect** / **Disconnect** | Starts or stops listening. Your settings stay. | |
| **Send test event** | A pretend **treat** inside Cuebot. | |

## Triggers

All are under **TreatStream** when you add a trigger. Full details:
[TreatStream triggers](../../reference/triggers/treatstream.md).

| Trigger | When it runs | Useful variables |
| --- | --- | --- |
| **Treat** | A viewer sends you a treat. | `%user%`, `%treat%` (like "Pizza"), `%message%`, `%receiver%`, `%senderType%` |
| **Authenticated** | Cuebot has signed in to TreatStream. | `%service%` |
| **Connected** / **Disconnected** | Cuebot connects, or the connection ends. | `%service%`, `%reason%` |

The **Treat** trigger has two settings:

| Setting | What it does | Default |
| --- | --- | --- |
| **Treat** | Type `Pizza` to run only for pizzas: the whole treat name, capital letters do not matter. Empty: any treat. | empty |
| **Include test events** | Also run for **Send test event**. | ticked |

`%type%` holds the same value as `%treat%`. `%senderType%` says where the sender is from. TreatStream sometimes sends
a word (like `Twitch`) and sometimes a one-letter code (like `t`), so check both if you use it.

TreatStream sends no money amount, only the treat. So a treat shows a **Tip / donation** alert in your
[alert box](../overlays/alerts.md) with the treat as its text, and the credits list the treat under tips. Script
functions: [treatstream.*](../../reference/script-functions/treatstream.md).

## Examples

**Thank for every treat**

1. Make an action called "Treat thanks".
2. Add the trigger **TreatStream > Treat**.
3. Add the sub-action **Send chat message (any platform)** with `Thank you %user% for the %treat%! %message%`.
4. Click **Send test event** on the TreatStream panel to try it.

**Pizza party**

1. Make an action called "Pizza party".
2. Add the trigger **TreatStream > Treat** and type `Pizza` into **Treat**.
3. Add a sound or an OBS scene change just for pizzas.

## On the TreatStream side

You need a TreatStream account. With Cuebot's own app, you only log in and allow Cuebot in the browser.

**Your own API app** (only if this copy of Cuebot has none), as TreatStream's
[API details](https://treatstream.com/api/details) page describes:

1. Log in to treatstream.com and open your **Account Settings** page.
2. Find the **API settings** there and create an app.
3. Set its **Redirect URL** to the address Cuebot shows next to **Redirect port**, like
   `http://localhost:8913/callback`.
4. Copy the **Client ID** and **Client Secret** into Cuebot.

TreatStream's sign-in lasts about 10 days (TreatStream's page says 30 days in its text, but its example says 10; Cuebot
uses what TreatStream actually sends).

## Something wrong?

| You see | What to do |
| --- | --- |
| "This build has no TreatStream app of its own; enter the Client ID and Client Secret of your TreatStream API app under Advanced." | Set up [your own TreatStream app](#your-own-treatstream-app). |
| "Enter the Client Secret of your TreatStream API app under Advanced, or clear its Client ID to use Cuebot's." | You typed a Client ID but no secret. Add the secret, or empty the Client ID. |
| "Port 8913 is in use, so the TreatStream sign-in cannot start. Close the program using it, or use your own TreatStream app (Advanced)." | With Cuebot's own app the port cannot change. Close the program that uses port 8913, or set up your own app with another port. |
| "Could not listen on http://localhost:…/ for the TreatStream sign-in (...)" | With your own app: another program uses that port. Pick another **Redirect port**, and change the Redirect URL of your TreatStream app to match. |
| "The TreatStream sign-in timed out. Try again." | You did not finish in the browser within 5 minutes. Click **Sign in with TreatStream** again. |
| "Sign-in was cancelled on TreatStream." | You clicked no in the browser. Sign in again and allow Cuebot. |
| "The sign-in response did not match this request (state mismatch). Please try again." | An old browser tab answered. Close it and sign in again. |
| "TreatStream rejected the access token. Sign in again." | The sign-in ran out or was taken back. Click **Sign in with TreatStream**. |
| "Sign in to TreatStream first (or paste an access token)." | You clicked **Connect** before signing in. |

!!! warning "Not checked yet"
    Signing in and connecting to TreatStream has not been confirmed with a real account, and no real treat has come
    in through Cuebot. Cuebot was built from TreatStream's own documentation. Please tell us if it does not work. See
    [What's experimental](../help/experimental.md).

## How it works (for the curious)

Signing in uses OAuth: your browser asks TreatStream for permission, TreatStream sends the browser back to
`http://localhost:<port>/callback`, where Cuebot is listening, and Cuebot gets a pass (a token). With that pass it asks
TreatStream for a "socket token" and opens a Socket.IO connection (an always-open line) to TreatStream's server, which
pushes each treat as it happens. The tokens are stored locked in `donations.json` in your
[profile folder](../help/your-data.md) and are never written to the log.
