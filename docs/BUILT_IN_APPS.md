# Built-in sign-in apps (maintainers)

Release builds sign users in with OAuth apps registered for Cuebot itself, so streamers just click **Sign in**. The
apps' IDs and secrets are not in the repository: CI compiles them in from repository secrets
(`src/Cuebot.Core/Cuebot.Core.csproj` writes `BuiltInApps.g.cs` from the environment variables below).

A build without them (a fork, a pull request, a local or AUR source build) still works: each page then opens
**Advanced: use my own … app** and asks for the user's own app, as before. Users can always enter their own app there;
an own app, once entered, is used instead of the built-in one until it is cleared.

Desktop apps cannot keep a secret: anyone can extract these values from the program. That is the accepted risk of
this setup (no token server). What it means in practice: someone could build a program that presents itself as
"Cuebot" on the consent screens. The platforms can revoke the app if it is abused; if that happens, rotate the secret
and ship a new release. Never reuse these apps for anything that needs the secret to stay confidential.

## Secrets

Set them under GitHub → repository → Settings → Secrets and variables → Actions, or with `gh secret set NAME`.
Unset ones only produce a warning in the release run; that service then asks users for their own app.

| Secret | Service |
| --- | --- |
| `CUEBOT_TWITCH_CLIENT_ID` | Twitch (no secret needed) |
| `CUEBOT_GOOGLE_CLIENT_ID`, `CUEBOT_GOOGLE_CLIENT_SECRET` | YouTube browser sign-in and Google Drive backups ("Desktop app" client) |
| `CUEBOT_GOOGLE_DEVICE_CLIENT_ID`, `CUEBOT_GOOGLE_DEVICE_CLIENT_SECRET` | YouTube "sign in with a code" (optional; "TVs and Limited Input devices" client) |
| `CUEBOT_KICK_CLIENT_ID`, `CUEBOT_KICK_CLIENT_SECRET` | Kick |
| `CUEBOT_TREATSTREAM_CLIENT_ID`, `CUEBOT_TREATSTREAM_CLIENT_SECRET` | TreatStream |
| `CUEBOT_PORTAL_GOOGLE_CLIENT_ID`, `CUEBOT_PORTAL_GOOGLE_CLIENT_SECRET` | Mod portal sign-in with Google ("Web application" client; the secret only for older devices, see below) |
| `CUEBOT_PORTAL_TWITCH_CLIENT_ID`, `CUEBOT_PORTAL_TWITCH_CLIENT_SECRET` | Mod portal sign-in with Twitch (Confidential app; the secret only for older devices, see below) |
| `CUEBOT_PORTAL_DISCORD_CLIENT_ID` | Mod portal sign-in with Discord (Public Client, no secret) |

For a local build with the apps, export the same variables before `dotnet build` / `tools/publish.sh`. Values may only
contain URL-safe characters (`A-Z a-z 0-9 . _ ~ + / = -`); the build fails otherwise, without printing the value.

## Registering the apps

### Twitch

[dev.twitch.tv/console](https://dev.twitch.tv/console) → Register Your Application: name "Cuebot", OAuth redirect
`http://localhost`, category **Chat Bot**, client type **Public**. Copy the Client ID. Cuebot signs in with the
device-code flow, which needs no secret.

### Google (YouTube and Drive)

One Google Cloud project for both:

1. Enable **YouTube Data API v3** and **Google Drive API**.
2. Google Auth Platform → Branding: app name "Cuebot", support e-mail, a homepage and a **privacy policy** URL on a
   domain you own and verify in Search Console. Audience: **External**, then **Publish app**.
3. Data access: `https://www.googleapis.com/auth/youtube` (sensitive) and
   `https://www.googleapis.com/auth/drive.file` (non-sensitive). Do not add `youtube.force-ssl`: Cuebot does not
   request it, and every extra sensitive scope has to be justified in Google's verification.
4. Clients → Create client → **Desktop app** → `CUEBOT_GOOGLE_CLIENT_ID` / `_SECRET`. Optionally a second client of
   type **TVs and Limited Input devices** → `CUEBOT_GOOGLE_DEVICE_CLIENT_ID` / `_SECRET` (without it, YouTube offers
   browser sign-in only). No redirect URLs: Cuebot uses a random `http://127.0.0.1` port with PKCE.
5. Submit the app for **verification** (the YouTube scopes are sensitive: Google asks for a demo video and the privacy
   policy). Until it is verified, users see an "unverified app" warning and at most 100 users can sign in in total.

**Quota.** All users of the built-in app share the project's YouTube quota: 10,000 units a day by default. With
default settings Cuebot streams chat (`liveChatMessages.streamList`), so one live stream uses roughly 1,100 units
an hour, mostly reopening the chat stream; a user who turns streaming off, or whose stream falls back to polling, uses
about 2,350 (see `src/Cuebot.YouTube/YOUTUBE.md`). Even so the default quota covers only about nine streaming hours a day across
all users: request a higher quota (the YouTube API Services audit) before relying on it, and point heavy users to
the YouTube page's **Your own Google Cloud project** card, which gives them their own quota.

### Kick

kick.com → Settings → Developer (Kick shows it only after two-factor sign-in is on) → Create app: redirect URL `http://localhost:47582/callback` exactly (the built-in app
always uses port 47582; users with their own app may pick another), scopes as listed in
`src/Cuebot.Kick/Auth/KickScopes.cs`. Copy the Client ID and Client Secret.

### TreatStream

TreatStream account settings → API apps: redirect URL `http://localhost:8913/callback` exactly (the built-in app
always uses port 8913). Copy the Client ID and Client Secret.

### Mod portal sign-in

Mods sign in on `https://portal.techdaddydigital.com`; every provider returns to
`https://portal.techdaddydigital.com/auth/return`, and the streamer's Cuebot checks who signed in
(`src/Cuebot.Portal/SignIn`, docs/design/MOD_PORTAL_PLAN.md section 4). Google and Twitch send an ID token, which needs
only the client ID; Discord, and Google and Twitch with an older phone app, send a code that Cuebot exchanges. These
apps only identify the mod, and Cuebot revokes any access token. A build without them cannot let mods sign in (the Mod portal page says so); there is no "own app"
option for the portal yet.

- **Google:** project `cuebot-mod-portal` ("Cuebot Mod Portal"), kept apart from the YouTube project so its
  verification cannot affect sign-in. Branding: the same home, privacy and terms links on techdaddydigital.com,
  authorized domain `techdaddydigital.com`, audience External, **published**. Scopes `openid email profile` are not
  sensitive, so no verification is needed. Client: **Web application** "Cuebot mod portal (web)" with the return
  address as its only redirect URI.
- **Twitch:** app "Cuebot Mod Portal", category Website Integration, client type **Confidential** (Twitch does not let
  Public apps use the ID-token flow), redirect the return address. "New Secret" makes the secret.
- **Discord:** application "Cuebot Mod Portal", OAuth2 → **Public Client** on (PKCE, no secret) and the return
  address under Redirects.

#### Taking the Google and Twitch secrets out of the builds (owner)

The secrets are still compiled in, and a build that has them signs mods in with codes as before, because the ID-token
flow has not been tried with real accounts. Setting the environment variable `CUEBOT_PORTAL_ID_TOKENS=1` before starting
such a Cuebot uses ID tokens for devices that can. Setting
`CUEBOT_PORTAL_SIGNIN_SECRETS=false` for a build leaves them out (unset or `true` compiles them in; anything else fails
the build). CI reads it from the repository **variable** of that name. In this order:

1. Deploy the portal Worker (`services/portal`) first: the return page has to know fragments before anyone uses ID
   tokens.
2. Build with `CUEBOT_PORTAL_SIGNIN_SECRETS=false` and the client IDs set, and run the live test below with a real
   Google and a real Twitch account, in a browser and in both phone apps. Also sign an existing member in again.
3. Release Cuebot and the phone apps, and wait until mods have the new apps. A device signs in again every 30 days. An
   older phone app with a Cuebot without the secrets is offered Discord only; the web portal is always current.
4. `gh variable set CUEBOT_PORTAL_SIGNIN_SECRETS --body false`, and release.
5. When the releases that still use a secret are no longer supported, **rotate** both: Google Cloud project
   `cuebot-mod-portal` → Clients → "Cuebot mod portal (web)" → add a new secret, then disable and delete the old one;
   Twitch console → "Cuebot Mod Portal" → **New Secret**. That ends the code flow in those older releases. Keep the new
   values out of CI, delete the two repository secrets, and do not change the client IDs: Google and Twitch sign-ins
   are for them.

To try sign-in with real accounts, build with these variables set and run
`CUEBOT_PORTAL_SIGNIN_LINKS=<file> dotnet test tests/Cuebot.Portal.Tests --filter PortalSignInLiveTests`, then open each
link it writes (one per account).
