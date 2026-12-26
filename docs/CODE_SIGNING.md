# Code signing (maintainers)

Windows release builds sign `Cuebot.exe`, the update helper `cuebot-update.exe` and Cuebot's own DLLs (`Cuebot*.dll`) with **Azure Artifact Signing**
(formerly Trusted Signing), so Windows shows a verified publisher instead of "Unknown publisher". Third-party DLLs are
left as their authors shipped them. Linux packages are not code signed. Every release also gets a signed list of checksums for updates (see [Update signing key](#update-signing-key)). macOS disk images are signed with a Developer ID certificate and notarized by Apple (see
[macOS](#macos-developer-id-and-notarization) below).

Signing does not make SmartScreen's "Windows protected your PC" disappear on day one: SmartScreen trusts a publisher once
its signed files have built download history, typically over a few weeks and a few hundred clean installs. Every
release must be signed with the same identity to keep that reputation.

## How CI signs

The `windows-package` job in `.github/workflows/build.yml`:

1. publishes the Windows build without zipping it (`tools/publish.ps1 -NoZip`),
2. signs `Cuebot.exe`, `cuebot-update.exe` and `Cuebot*.dll` with `azure/artifact-signing-action`, logging in to Azure through OpenID Connect
   (no stored password or secret),
3. checks that `Cuebot.exe` and `cuebot-update.exe` carry a valid signature,
4. zips the signed files (`tools/publish.ps1 -ZipOnly`).

Signing runs only when the variable `AZURE_SIGNING_ACCOUNT` is set, and never for pull requests, so forks and pull
requests still build unsigned packages. The job runs in the GitHub environment **signing**; the Azure login trusts only
that environment of this repository.

### Variables

Set these on the **signing** environment (Settings > Environments > signing > Environment variables). None of them are
secrets.

| Variable | Value |
| --- | --- |
| `AZURE_TENANT_ID` | Directory (tenant) ID |
| `AZURE_SUBSCRIPTION_ID` | Subscription ID |
| `AZURE_CLIENT_ID` | Application (client) ID of the app registration used for signing |
| `AZURE_SIGNING_ENDPOINT` | The signing account's endpoint, e.g. `https://eus.codesigning.azure.net/` (it depends on the region) |
| `AZURE_SIGNING_ACCOUNT` | Signing account name |
| `AZURE_SIGNING_PROFILE` | Certificate profile name |

## Setting it up

Steps 1 to 3 need the account owner (payment and a government ID). The rest can be done by anyone with Owner access to
the subscription.

1. **Azure subscription.** Create an Azure account and a **Pay-As-You-Go** subscription. Free, trial and sponsored
   subscriptions are not supported by Artifact Signing.
2. **Signing account.** In the Azure portal create a resource group (for example `cuebot-signing`), register the
   `Microsoft.CodeSigning` resource provider on the subscription, then create an **Artifact Signing account** in a nearby
   region with the **Basic** plan (US$9.99 a month, billed from creation).
3. **Identity validation.** In the signing account open **Identity validations** > **New identity** > **Public** and
   choose **Individual** (available to individuals in the USA and Canada) or **Organization**. Complete the
   verification Microsoft asks for. The validated name is what Windows shows as the publisher.
4. **Certificate profile.** When the validation is approved, open **Certificate profiles** > **Create** > **Public Trust**
   and pick the validated identity.
5. **App registration for GitHub.** In Microsoft Entra ID create an app registration (for example
   `cuebot-github-signing`). Under **Certificates & secrets** > **Federated credentials** add a credential for GitHub
   Actions: organization `TechDaddyKB` (ID `6316740`), repository `cuebot` (ID `1435222275`), entity type
   **Environment**, environment `signing`. The repository uses GitHub's immutable OIDC subjects, so the subject is
   `repo:TechDaddyKB@6316740/cuebot@1435222275:environment:signing`; check the current format with
   `gh api repos/TechDaddyKB/cuebot/actions/oidc/customization/sub`.
6. **Permission.** On the certificate profile (or the signing account), add a role assignment: role **Artifact Signing
   Certificate Profile Signer**, member the app registration from step 5.
7. **GitHub.** Create the environment **signing** in the repository and set the variables above on it. Optionally limit
   it to the `main` branch and `v*` tags under **Deployment branches and tags**.
8. **Check.** Push to `main` (or re-run the build workflow) and look for "Valid" in the **Check the signature** step of
   the `windows-package` job. In Windows, the signed `Cuebot.exe`'s Properties > Digital Signatures tab shows the
   publisher.

## Cost

Basic plan: US$9.99 a month for up to 5,000 signatures. Each Windows build signs about 25 files, so every push to `main`
and every release fit easily.

## Update signing key

Cuebot installs an update only when it is on a list signed with Cuebot's own Ed25519 key, which is separate from the
Windows and Mac certificates. The list is `cuebot-release.json` (every file of a release with its size and SHA-256), and
each channel has a small signed index (`stable.json`, `prerelease.json`) that says which version is offered. GitHub Pages
serves both under `https://techdaddykb.github.io/cuebot/updates/`; a release also carries `cuebot-release.json`,
`SHA256SUMS` and their `.sig` files. The design is in [design/AUTO_UPDATE_PLAN.md](design/AUTO_UPDATE_PLAN.md).

**The keys were made on 2026-11-30** and the two public ones are in `UpdateKeys.cs`. `UPDATE_SIGNING_KEY` is set on the
environment **update-signing** (required reviewer). The owner keeps the private keys; make sure there is an offline copy of
both. Without the secret, releases carry an unsigned `SHA256SUMS` only and the workflow says so in a warning. The rulesets
below are still to be made.

### Creating it (owner, once)

On your own computer, not in CI. `tools/update-key` writes the private key to a new file that only you can read and prints
only the public key:

```sh
dotnet run --project tools/update-key -- generate --out ~/cuebot-update.key
gh secret set UPDATE_SIGNING_KEY --repo TechDaddyKB/cuebot --env update-signing < ~/cuebot-update.key
dotnet run --project tools/update-key -- generate --out ~/cuebot-update-next.key
```

1. Put the first public key in `Current` and the second in `Next` in `src/Cuebot.Update.Release/UpdateKeys.cs`, and merge
   that. The next release is the first one that can be signed, and the first one that can update itself.
2. Keep offline copies of **both** private keys (the second one is not a secret anywhere yet), then delete the files.
3. Do the steps under [Protecting it](#protecting-it) **before** setting the secret.

### Protecting it

Whoever can run a job with these keys can update every Cuebot, so the keys live in an environment of their own,
**update-signing**, that no build job uses. GitHub makes a missing environment without any protection, so make both by hand
(owner, Settings; nothing in the repository can do this):

| Where | What |
| --- | --- |
| Environment **update-signing** | Secrets `UPDATE_SIGNING_KEY` and `FLATPAK_GPG_KEY` (here only, never as repository secrets). Deployment branches and tags: `main` and `v*`. A **required reviewer**: every release and every change of a channel then waits for a click. |
| Environment **update-rollout** | A required reviewer, branch `main` only. `rollout.yml` and `withdraw.yml` refuse to run without one. |
| Environment **signing** | Deployment branches and tags: `main` and `v*`, if that is not set yet. |
| Ruleset for branch **main** | No force pushes, no deletion, pull request with an approval, the build's checks must pass, also for administrators. |
| Ruleset for tags **v\*** | Only the owner creates them; no updates, no deletion (a moved tag would be a different release under the same name). |
| Ruleset for branch **update-index** | No force pushes, no deletion; only GitHub Actions and the owner push. Once the first signed release has made the branch. |
| Actions > General | Workflow permissions: read. Fork pull requests from outside collaborators need approval. |

### Rotating it

Cuebot accepts both embedded keys. To move to the next one:

1. Set `UPDATE_SIGNING_KEY` to the private key of `Next`, and the variable `UPDATE_PREVIOUS_KEY` (repository or environment)
   to the **public** key that was `Current`. With it the workflows can still read what the old key signed.
2. In the next release make that key `Current` and put a freshly made one in `Next`.
3. Sign what is published again, so that nothing depends on the old key: in a checkout of `update-index`,

   ```sh
   dotnet run --project ../cuebot/tools/update-key -- resign --dir updates --previous-key "$OLD_PUBLIC_KEY" < next.key
   ```

   commit and push it, and start **Docs site**. It checks everything with the old key before it signs anything.
4. Clear `UPDATE_PREVIOUS_KEY`.

Installs that shipped before `Next` was embedded must update by hand once. When a key has leaked, do this at once and never sign with the old one again. Cuebots that still
embed the leaked key would accept it until they are updated.

### Checking a download by hand

```sh
sha256sum --check --ignore-missing SHA256SUMS
{ printf 'MCowBQYDK2VwAyEA' | base64 -d; printf '%s' "$PUBLIC_KEY" | base64 -d; } > cuebot.der   # the key from UpdateKeys.cs
base64 -d SHA256SUMS.sig > SHA256SUMS.bin
openssl pkeyutl -verify -pubin -keyform DER -inkey cuebot.der -rawin -in SHA256SUMS -sigfile SHA256SUMS.bin
```

### Rolling out and withdrawing

- A release tag offers the version to the pre-release channel at once and to 10 % of stable installs. The version in
  `Directory.Build.props` must be the tag, or the release stops. The signed list is made from the final files: the Windows
  zip after its programs were signed, the disk images after notarization, and all of them with the update helper.
- **Actions > rollout** (from `main`, waits for approval) sets the percentage: 50, then 100 after a quiet day or two. 0
  pauses it. **Check now** in Cuebot ignores the percentage, and so does a Cuebot that runs a withdrawn version: the
  release after a withdrawal (the fix) reaches every install still on the withdrawn version at once, and everyone else
  little by little.
- **Actions > withdraw** takes a version back: it is no longer offered, the version before it is, and Cuebots that run it say
  why; the Flatpak repository goes back too. **Critical** makes them install the fix after the stream without asking (with
  the minute to cancel); without a fix they are asked whether to go back, because only the streamer can say what happens to
  the data. The GitHub release becomes a pre-release. The first signed release can be withdrawn too: it is then offered to
  nobody. Run it again with **undo** to take that back. The run's summary lists what is left for the stores and the AUR.
- `packaging/min-update-from` is the oldest version that may update straight to this release. Raise it when a release needs
  an earlier one to have run first; Cuebot then offers that version before.
- The indexes live on the branch **update-index** and are published by `docs.yml`, so a docs build that cannot read the
  branch fails instead of publishing a site without them. Each change raises the index's serial number; Cuebot refuses an
  older one, so never put an old index back by hand. A release build also embeds the serials and dates published at that
  moment (`tools/update-key/floors.sh`), so a fresh install cannot be frozen on an older index, and Cuebot says when the
  index is refused or more than 120 days old.
- Running a release's `update-index` job again keeps the percentage that was rolled out meanwhile.

## Flatpak repository key

Cuebot's Flatpak repository (an OSTree repository at `https://techdaddykb.github.io/cuebot/flatpak/`) is signed with a GPG key
of its own. `packaging/flatpak/repo.sh` makes and checks it, `packaging/flatpak/test-repo.sh` tests that with a throwaway key,
`flatpak.yml` publishes a release into it and `docs.yml` puts it on the site. The repository travels as a
`cuebot-flatpak-repo-*.tar` on the release; `updates/flatpak.json` on the `update-index` branch names the one in use.

**The key was made on 2026-11-30** (`packaging/flatpak/cuebot-flatpak.gpg`, secret `FLATPAK_GPG_KEY` on
**update-signing**). Without the secret or the public key file the workflow says so and publishes nothing. The repository
appears with the first signed release that reaches 100 % of stable installs.

### Creating it (owner, once)

On your own computer, in a GnuPG folder of its own:

```sh
export GNUPGHOME="$(mktemp -d)"
gpg --batch --passphrase '' --quick-generate-key 'Cuebot Flatpak <flatpak@example.com>' ed25519 sign never
gpg --export > packaging/flatpak/cuebot-flatpak.gpg            # public: commit this
gpg --armor --export-secret-keys | gh secret set FLATPAK_GPG_KEY --repo TechDaddyKB/cuebot --env update-signing
gpg --armor --export-secret-keys > cuebot-flatpak-private.asc  # keep offline, then delete it and $GNUPGHOME
```

Use an address you want people to see in the key. Every installed Flatpak keeps this key, and Flatpak has no rotation for it: a
new key means that people add the repository again. Keep the offline copy safe.

### What it does

- A Flatpak repository has no stages, so **rollout** adds a release when stable reaches 100 %, and only stable releases.
- **withdraw** puts the earlier version back as a new commit, because Flatpak refuses to go to an older one.
- It keeps two commits. Measured with Cuebot 1.0.6: 81 MB for one, 87 MB for two that differ little; 160 MB is the worst
  case. `repo.sh` stops above 600 MB and `docs.yml` when the whole site passes 950 MB (GitHub Pages allows 1 GB; the rest
  of the site is about 70 MB).
- Release bundles (`Cuebot-x86_64.flatpak`) are not connected to the repository on purpose: installing such a bundle over
  an older one leaves a remote that does not check signatures. People move over by reinstalling once from the
  `.flatpakref`, keeping their data.

## macOS: Developer ID and notarization

The `macos-package` job in `.github/workflows/build.yml` runs `packaging/macos/build-app.sh`, which signs every Mach-O
file and `Cuebot.app` with a **Developer ID Application** certificate and the hardened runtime (entitlements in
`packaging/macos/Cuebot.entitlements`), submits the app to Apple's notary service, staples the ticket, then builds the
`.dmg`, signs it, notarizes it and staples it too. A downloaded image therefore opens without Gatekeeper's "unidentified
developer" warning, even offline.

Like the Windows job it runs in the GitHub environment **signing**, never for pull requests. Without the secrets (forks,
pull requests) the job builds ad-hoc signed images as before.

### Secrets on the signing environment

| Name | Kind | Value |
| --- | --- | --- |
| `MACOS_CERT_P12_BASE64` | secret | The Developer ID Application certificate with its private key, exported as .p12, base64 encoded |
| `MACOS_CERT_PASSWORD` | secret | The password of that .p12 |
| `MACOS_SIGN_ID` | secret | The identity name, `Developer ID Application: Name (TEAMID)` |
| `NOTARY_KEY_P8_BASE64` | secret | An App Store Connect API key (team key, Developer role) for notarization, the `AuthKey_*.p8` file base64 encoded |
| `NOTARY_KEY_ID` | secret | That key's ID |
| `NOTARY_ISSUER_ID` | secret | The issuer ID shown on the App Store Connect API keys page |

Use a key of its own for notarization, separate from the key used to upload the iOS companion.

### Running it locally

```sh
CUEBOT_MACOS_SIGN_IDENTITY="Developer ID Application: Name (TEAMID)" \
CUEBOT_NOTARY_KEY_PATH=/path/to/AuthKey_XXXX.p8 CUEBOT_NOTARY_KEY_ID=XXXX CUEBOT_NOTARY_ISSUER_ID=... \
  packaging/macos/build-app.sh 1.2.3 osx-arm64
```

Without the `CUEBOT_NOTARY_*` variables the script signs but does not notarize.

### Notes

- Permissions macOS asked for before (Input Monitoring, microphone, Accessibility) are tied to the code signature. The first
  Developer ID release looks like a different app to macOS, so users grant them once more.
- When Apple rejects a submission, the build prints Apple's notarization log. The usual cause is a Mach-O file that is not
  signed with a secure timestamp.
- The Developer ID certificate is valid for five years; renew it before it expires and replace the two certificate secrets.

## iOS: TestFlight and the App Store

`.github/workflows/ios-release.yml` releases Cuebot Companion for iOS without a Mac at hand. The Developer ID certificate
and notarization above do not apply to iOS: App Store builds need an **Apple Distribution** certificate and an **App
Store** provisioning profile.

### Each release

1. Add `clients/ios/release-notes/<version>.txt` (what users see under "What's New", at most 4000 characters). A release
   tag without this file fails before anything is uploaded.
2. Push the tag `vX.Y.Z`. CI builds, signs and uploads the build to TestFlight. Release candidates (`vX.Y.Z-rc.N`) do
   not run this workflow.
3. Approve the waiting `app-store-review` deployment on the workflow run in GitHub.
4. CI waits for Apple to process the build, creates the App Store version, attaches the build, sets the notes, prepares
   App Review Information and submits it to App Review. The version releases automatically once Apple approves it.

App Review needs a way to use the app without a Cuebot, so the submit job also:

- uploads `clients/ios/review/cuebot-review.mp4`, unless the version already has a finished attachment. Replace that file
  when pairing or the main screens change. It is public, so it must show only made-up data.
- adds the [test server](https://cuebot-test.techdaddydigital.com/) pairing steps to the App Review notes if they are
  missing, and keeps the rest of the notes. Keep the test server running for as long as the app is on the App Store. If it
  does not answer, the job warns and still submits, because the video shows the app.

Only one version can be with Apple at a time: while another is waiting or in review, the submit job stops without
changing anything. Re-run that job once the earlier version is live. Re-running is safe at every stage.

Without the secrets, a tag skips this workflow's work with a warning. Screenshots and other store listing changes are
still made in App Store Connect.

### One-time setup

1. Make a certificate request:

   ```sh
   clients/ios/ci/setup-secrets.sh request ~/cuebot-ios-signing
   ```

2. At developer.apple.com, under Certificates, create an **Apple Distribution** certificate from that `.csr` and download
   the `.cer`.
3. Under Profiles, create an **App Store Connect** distribution profile for `digital.techdaddy.cuebot.companion` with that
   certificate and download it.
4. In App Store Connect, under Users and Access, Integrations, create a **team key with the App Manager role**, used only
   for this workflow. Download the `.p8` and note the issuer ID.
5. Store everything (the script prints no secret values):

   ```sh
   clients/ios/ci/setup-secrets.sh install ~/cuebot-ios-signing/ios-distribution.key distribution.cer \
     Cuebot.mobileprovision AuthKey_XXXXXXXXXX.p8 <issuer-id>
   ```

6. Test from `main`: run the workflow by hand with `build-only`, then with `testflight`.

### Secrets

| Environment | Name | Value |
| --- | --- | --- |
| `signing` | `IOS_DIST_CERT_P12_BASE64`, `IOS_DIST_CERT_PASSWORD` | The Apple Distribution certificate and private key |
| `signing` | `IOS_APPSTORE_PROFILE_BASE64` | The App Store provisioning profile |
| `signing`, `app-store-review` | `ASC_KEY_ID`, `ASC_ISSUER_ID`, `ASC_KEY_P8_BASE64` | The App Manager API key |

The `app-store-review` environment must keep a required reviewer and allow only `v*` tags. The workflow refuses to run a
release if the reviewer is gone, because GitHub would otherwise recreate a deleted environment with no protection.

### Renewal

The certificate and the profile each last one year, and the workflow warns 30 days before the profile expires. Repeat
steps 1 to 3 and 5. A Mac is not needed.

## Android: Google Play

A stable release tag publishes Cuebot Companion for Android to Google Play's **production** track, for everyone:
`release.yml` builds and signs the bundle, creates the GitHub release, then calls `.github/workflows/google-play.yml`.
Nobody has to approve it, and it goes live when Google's own review passes. Release candidates (`vX.Y.Z-rc.N`) never go
to Google Play. A Google problem does not hold back the desktop release.

- **Notes:** add `clients/android/release-notes/<version>.txt` before tagging (what users see under "What's new", at most
  500 characters). Without it the version goes out with a warning and no text; a longer file stops the upload.
- **Re-running is safe:** a version that is already in production is left alone, and an older one never replaces a newer one.
- **Changes waiting for Google's review** are taken back and sent again together with the release.
- **Check the setup:** run the **google-play** workflow by hand. Google validates a re-send of the current release and
  nothing is published.
- **Secret:** `PLAY_SERVICE_ACCOUNT_JSON` (repository), the JSON key of a Google Cloud service account that is invited in
  the Play Console with permission to release to production. Without it the upload is skipped with a warning. The upload
  key is in the `ANDROID_KEYSTORE_*` and `ANDROID_KEY_*` secrets.

## Proving that updates work

`.github/workflows/update-proof.yml` lets real Cuebot builds update themselves on Windows, macOS and Linux runners (AppImage and tarball), on every pull request that touches the updater. Its builds trust a key made for that run
instead of the update signing key, take updates from a server on the runner, and publish nothing. `Directory.Build.targets` refuses to make such a build in any other workflow or from a tag, and
`release.yml` stops when it finds one in a release.

Before a release that changes the updater, run it by hand from `main` with **signed** ticked. Its signed jobs use the `signing` environment like `build.yml` does, never the update signing key. Every
proof ends with `PROVEN`; anything else is a failure, and the log then shows the state, the helper's log and Cuebot's log.
