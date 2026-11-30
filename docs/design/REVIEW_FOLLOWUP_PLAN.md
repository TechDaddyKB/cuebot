# Follow-up plan for the November 2026 external reviews

- **Status (2026-11-29):** plan agreed with nothing built yet. Kris added two items the same day: automatic updates on
  every operating system (WP8) and collapsible cards (U7). Update the **Status** column below as work lands, and keep
  this file the single place that tracks it.
- **Owner:** Kris. **Builders:** whichever session picks up a work package; one package per branch and PR.
- **Sources:** two read-only reviews of `main` at `a83813b` (2026-11-24, seven commits after v1.0.6), both delivered
  2026-11-29:
  - **Codex (GPT 6.2-sol):** product and UX review: dashboard, diagnostics, import staging, restore, docs drift. It
    includes four UI mockups (first-stream setup, live readiness, run inspector, import review).
  - **Grok:** code, security and UI review. It built the solution, ran 5,829 tests (one environment failure) and
    rendered six before/after mockups (dashboard, overlays, speech, servers, commands, updates).
- **Verification:** every finding was rechecked against `main` at `73a30be` (2026-11-29, after Dependabot PRs 63 to
  66). The **Verdict** column gives the result. The file and line references below are from that commit.

## 1. What the reviews got wrong or overstated

Neither review is the authority; these points were checked and corrected:

| Claim | Finding |
|---|---|
| Grok: `a83813b` is v1.0.6 | No. v1.0.6 is `189ba9f`; `a83813b` is main with the unreleased voice library (PR 62). |
| Grok: the macOS DMG is unsigned | No. It has been Developer ID signed and notarized since 1.0.5. The *docs* still say unsigned (D2). |
| Grok: deleting a whole action cannot be undone | No. It can be undone within the session: the "Undo delete" banner and Ctrl+Z (`ActionsViewModel.cs:470-517`). Nothing lasts across restarts. `PARITY.md:24` is out of date. |
| Codex: import has no protection before overwriting | Partly. A `before-import` backup is on by default (`AppSettings.cs:62`), but the import goes ahead even when the backup fails, and enabled state is kept. |
| Codex: the test trigger goes through the event path | No. It skips `Matches` and the live gate, and publishes no event, so *other* actions do not fire. Its own sub-actions do run for real. |
| Grok: the Overlays "Delete" button is clipped | The clipped button in the widget row is **Remove**. The overflow itself is likely real. |
| Grok: the MediaCleaner test needs Cuebot's ffmpeg build | It needs an ffmpeg with VP9-alpha support; any system ffmpeg on PATH is used. |

## 2. Findings that still apply, by work package

Severity: **H** high, **M** medium, **L** low. Effort is in working days for one session, including tests, docs and
the changelog. Status: `todo`, `doing`, `done (PR #)`, `dropped (why)`.

### WP1. CI back to green and release hygiene (do first; about 1.5 days)

| ID | Sev | Finding | Fix | Status |
|---|---|---|---|---|
| C1 | H | `ObsProtocolTests.Batch_waits_for_its_sleeps_beyond_the_request_timeout` fails on Windows runners. The batch deadline is 300 ms + 900 ms sleep, against a fake server that sleeps 900 ms: 300 ms of slack. It fails on main and on PR 66. | Widen the margin (for example a 1 s request timeout with a 2.5 s sleep). Keep the pure `BatchTimeout` calculation test as the exact check. | done (PR pending) |
| C2 | H | The `voices` workflow failed on both macOS GLaDOS clips: Whisper has to hear "follow" and "white" and heard "bifurcate" (the 0.36 WER the reviews quote is only printed). **What is known:** the clip differs from run to run on every OS, so one take is a lottery. In the six runs checked, it was noticeably garbled in three on macOS, one on Windows and none on Linux. Whether macOS is really worse is open: six takes are too few. | Five takes per OS, and Whisper has to understand three; every other voice still has to pass its single take. Compare the per-OS counts of the next runs: if macOS stays clearly worse, look into its runtime before releasing the voice library. | doing (PR 68) |
| C3 | L | `MediaCleanerTests.Transparent_video_stays_transparent` fails with an ffmpeg that has no VP9-alpha support (`MediaCleanerTests.cs:81-90`). | Skip unless the libvpx-vp9 decoder is present (or `Tools.Bundled`). | done (PR pending) |
| C4 | L | Workflows that hold signing and OAuth secrets pin actions by tag (`build.yml`, `release.yml`, `android.yml`, `ios-release.yml`). Only the two Azure actions are pinned by SHA. | Pin by SHA, starting with those four. Dependabot already updates GitHub Actions. | done (PR pending) |

### WP2. Docs that disagree with the app (about 1 day)

| ID | Sev | Finding | Fix | Status |
|---|---|---|---|---|
| D1 | M | One status table for all channels is missing, so each page drifts on its own (Codex #3). | Add one versioned "Where to get Cuebot" table (desktop per OS and signing, Play, App Store, APK, AUR, Flatpak). Link it from the README, installing, phone-app and what's-new pages. | done (PR pending) |
| D2 | M | The README (`README.md:79`) and `installing.md:47-48,58-59` still say the Mac app is unsigned and describe Open Anyway. | Remove; keep the one-time permission re-grant note. | done (PR pending) |
| D3 | M | `phone-app.md:46,48,245` and `experimental.md:58` say iPhone is not available and offer Android only as an APK. iOS 1.0.6 is live on the App Store. | Add the App Store and Google Play links. Note the Play production rollout, expected around 2026-12-01, and check it before publishing. | done (PR pending) |
| D4 | M | `your-data.md:28` says sign-ins are scrambled "so that only you can unlock them". That is not true for the key file on macOS and on Linux without a keyring. | Reword to what is true (other accounts on the computer cannot read them; anything running as you can). Pair with S3. | done (PR pending) |
| D5 | L | The README hero image (`docs/images/actions.png`) shows 0.1.0-rc.2. README:79-80 says AUR packages "will be published". There is no `.mailmap` (four author spellings). | Retake the image with the screenshot test. Check the real AUR state and reword. Add `.mailmap`. | done (PR pending), except `.mailmap`: dropped, because it would publish personal e-mail addresses to tidy author names |
| D6 | L | `PARITY.md:24` says deleting a whole action cannot be undone. | Say it can be undone within the session, and that a bin across restarts is not built. | done (PR pending) |

### WP3. Security (about 5 days; S1 first)

| ID | Sev | Finding | Fix | Status |
|---|---|---|---|---|
| S1 | **H** | `NetworkPolicy.cs:33` always trusts `Origin: null`, which any web page can send from a sandboxed iframe. With the Streamer.bot WebSocket on (auth off by default; `StreamerBotWebSocketServer.cs:152`), a page can run DoAction, SendMessage and GetGlobals. The Streamer.bot HTTP server (no auth) accepts DoAction from a `text/plain` POST with no preflight (`HttpApiServer.cs:180-188`). Deck button presses (`DeckRoutes.cs`) and `LocalWebSocketServer.cs:105` trust null too. The REST API, MCP and overlay WS need a token, so they are safe. | Stop trusting `null` by default. Add an opt-in "Allow file:// and local overlay pages" setting with a clear warning. HTTP DoAction needs `Content-Type: application/json`. For null or non-loopback origins on the WebSocket, require the password. Offer a generated password when the server is switched on, and warn on the Servers page when a server that can run actions has none. Update the test at `MappingAndPolicyTests.cs:84`. | done (PR pending) |
| S4 | M | The report Worker files public GitHub issues without sign-in. Limits per client-chosen install ID, per IP (`unknown` fallback) and 300/day overall (`services/report/src/index.ts:119-123`). Spamming is easy, and so is using up the daily cap. `dryRun` mints a GitHub token without counting (`:175`). A client-chosen crash signature lets anyone comment on open issues (`:184-191`). | Count dry runs. Limit IPv6 by /64. Send reports to a private triage repo (or Discussions) and promote them by hand. Add an app-signed proof later. A deploy needs Kris's OK. | limits, dry runs, comment cap and private mode: done (PR pending). Switching to a private repository needs Kris (repository + App installation); deploy with 1.1.0 |
| S2 | M | The mod-portal Twitch (confidential) and Google (web app) client secrets are built into every release from CI env (`Cuebot.Core.csproj:24-40`, `PortalProviders.cs:102-122`), and the Twitch exchange has no PKCE. Impact is limited: the redirect is fixed and the scopes only identify the user. Someone could still impersonate the app and get it revoked. | **Not the Worker exchange first proposed here:** the portal treats the relay as untrusted, unable to read content or vouch for who someone is, and a Worker that exchanges codes and signs user IDs would do both. Instead Google and Twitch return an OpenID Connect ID token in the URL fragment and Cuebot verifies it (RS256, JWKS, `iss`, `aud`/`azp`, `exp`/`iat`, one-time nonce bound to this Cuebot, device and invite). No secret and no Worker involvement. Builds that have the secrets keep the code flow for everyone (`CUEBOT_PORTAL_ID_TOKENS=1` tries ID tokens); `CUEBOT_PORTAL_SIGNIN_SECRETS=false` leaves the secrets out. **Owner:** deploy the Worker (return page) first, try real accounts, then switch the secrets off and rotate them (`docs/BUILT_IN_APPS.md`). The YouTube, Kick and TreatStream secrets stay as accepted risk. | built, off until tried with real accounts (PR pending); owner steps open |
| S3 | M | macOS always keeps the secrets key as a plain 0600 file (`Secrets.cs`); there is no Keychain. Windows uses DPAPI; Linux uses Secret Service and falls back to the file. | Keep the key in the macOS Keychain (generic password) and move existing keys there on start, the same way the Linux keyring move works. Pair with D4. Test on the Mac host. | todo |

### WP4. Reliability and data safety (about 5 days)

| ID | Sev | Finding | Fix | Status |
|---|---|---|---|---|
| R1 | M | Any UI-thread exception closes the app, even mid-stream: `CrashCapture.cs:45` never sets `Handled`. There are 22 `async void` methods and about 650 `[RelayCommand]`s, whose exceptions reach the UI thread. | Mark non-fatal UI exceptions handled, log them, keep the crash file and show a toast with "Send report". Keep fatal ones (out of memory, stack overflow, during startup) fatal. Wrap the `async void` bodies. | done (PR pending) |
| R2 | M | Requeue falls back from the action ID to the action *name* (`ActionEngine.cs:193`, `ProfileService.cs:17-19`). If you delete A and rename B to A's old name, B runs with A's inputs. An edited action always runs its current definition. | Drop the silent name fallback: if the ID is gone, ask. Store a definition hash on the run and warn "this action changed since that run". Relabel "Run again with these variables" to say it runs the current action. | done (PR pending) |
| R3 | M | Import defaults are Include + Overwrite (`ImportPlan.cs:47-48`), and imported actions, commands and timers keep their source enabled state (`BundleImporter.cs:140-170`). The profile is saved first, then commands and globals one at a time (`TransferService.cs:51-59`), so a later failure leaves a partial import. The import goes ahead even if the backup returns null. | Default same-name conflicts to **Add as copy**. Import triggers and timers **off**, with an "Enable imported items" step after review; scripts need an explicit review. Do not import when the backup fails without asking. Write commands and globals before the profile commit, or roll back. Keep the import report after Apply. | done (PR pending) |
| R4 | M | Restore deletes the pending marker before restoring (`BackupService.cs:191`), deletes the data files and extracts in place (`:205-237`). A corrupt entry or full disk leaves half-restored data, and the app opens on it (`Program.cs:144-157`). | Extract to a staging folder, check it, then swap folders. Remove the marker only after success. On failure, keep the old data and tell the user at start. | done (PR pending) |
| R5 | M | "Run test" really runs the action's sub-actions (chat, OBS, ...) and the button does not say so (`ActionsView.axaml:569-574`). | Rename it to **Run for real with test values** and add one line saying external effects happen. (The match check and dry run are F3 and F6.) | done (PR pending) |

### WP5. Quick UI fixes (about 3 days)

| ID | Sev | Finding | Fix | Status |
|---|---|---|---|---|
| U1 | M | The Speech page shows "Idle" and "Playing" together: `QueueState` falls through to Playing and `StatusText` to Idle (`SpeechOverviewViewModel.cs:73-97`). The voice-gate wording differs too. | One state property, shown in one place. The Grok mockup also adds Skip and "Mute user" per queued item, which is worth doing. | done (PR pending) |
| U2 | L | Overlays: the widget row (name, X/Y/W/H spinners, Edit/Share/Remove) is about 900 px and overflows at the 960 px minimum window. "Overlay server is not running" is red text with no fix. | Two-line widget rows or a wrap panel, and a **Start overlay server** button in a banner. Grok's canvas preview per overlay can come later. | done (PR pending) |
| U3 | L | On/off controls differ: checkboxes (commands, sub-actions, timers, watchers), toggle switches (triggers), dimmed text only (actions). | ToggleSwitch everywhere, and an "Off" badge on disabled actions. | todo |
| U4 | L | The breadcrumb repeats ("Settings / Settings", "Overlays & Widgets / Overlays & Widgets"), built at `MainWindow.axaml:374-377`. | Hide the group part when it equals the page title. | done (PR pending) |
| U5 | L | The Dashboard shows "0 of 48 connected" counting every registered connection (`DashboardViewModel.cs:106`). One chat message makes several feed rows of raw `key=value` (`TriggerViewerViewModel.cs:24-31`). Quick actions are the six most recent and move around (`:183-198`). | Count only connections in use ("0 of 3 you use", plus **Connect all**). One readable row per event with filter chips. Pinned quick actions stored by action ID. | todo |
| U6 | L | Accessibility: `AutomationProperties` appear in 10 of 81 views. | Name every icon-only button and give status words, not only colour. | todo |
| U7 | M | (Kris, 2026-11-29) Pages made of many cards are long. Finding one app means scrolling through all of them, and low-resolution screens are cramped. On the Assistant page, the settings card keeps taking space from the chat history after setup. | Cards that collapse, starting collapsed on multi-card pages. Details below. | todo |

#### U7. Collapsible cards

Today every card is a `Border Classes="card"` (style in `Styles/Cuebot.axaml:272`). Nothing collapses whole cards;
`Expander` is only used inside 11 views. Pages with the most cards: Settings (13), Servers (11), VTuber apps (9),
Donations (8), Webhooks (7), Kick (7), Commands (7), Integrations (6), Mod portal (6), Chat (6), YouTube (5), Twitch
settings (5), Support (5), plus the other Apps pages.

- **One shared control** (`CollapsibleCard`). The header shows the title, a one-line status ("Connected as
  TechDaddyKB", "Not set up", "Off") and a chevron. It is the same look as today's card, so the pages change little.
- **Collapsed by default** on every page with more than one card. Expanded cards are remembered per card in the app
  settings, not per profile, so a card you use stays open.
- **Problems stay visible.** A card that needs attention shows it in the header (a red "Disconnected" or "Needs
  sign-in"). It does not open by itself, so the page doesn't jump.
- **Finding cards.** Each page gets **Expand all** and **Collapse all**. Ctrl+K page jump, search results and links
  such as "Set up OBS" open the card they point to and scroll to it.
- **Assistant.** Collapse the settings card (model, context, approvals) to one line once a model is set up, so the chat
  history gets the space. Clicking the header opens it again.
- **Left as they are:** single-card pages, editors (the action, command and overlay editors) and the Dashboard, which
  F2 and F5 redesign.
- **Accessibility.** The header is a button with keyboard support and an automation name and state ("OBS, collapsed,
  connected").
- **Tests and docs.** Headless UI tests for collapse, remember and jump-to-card. The docs screenshot test opens the
  cards it photographs, so the screenshots keep showing the content.
- **Effort:** about 3 days, mostly converting about 70 views. Do it before or together with U5, so new Dashboard cards
  use the control from the start.

### WP6. Features both reviews asked for (about 15 to 20 days; in this order)

| ID | Feature | Scope of the first version | Status |
|---|---|---|---|
| F1 | **Experimental badges in the app** (Grok P1, Codex "maturity") | One machine-readable `integrations-status.json` (id, maturity, last verified, notes). A MkDocs hook builds the `experimental.md` tables from it, and the app shows a badge on each integration page and in pickers. Today only Rumble moderation is marked. | done (PR pending) |
| F2 | **First-run checklist on the Dashboard** (both) | Per profile and dismissible: pick a platform and sign in (show who signed in), connect OBS (skippable), make a first command from a starter that creates the action and command together (created **off**, previewed, then enabled), add an overlay to OBS. Each step links to its page. Redoing a step must not duplicate anything. | todo |
| F3 | **Why did (or didn't) this run** (both) | `Explain(event, action)` reusing the `Dispatch` loop (`ActionEngine.cs:99-128`): enabled, event type, platform, live gate, filters. Record dispatch decisions per event, so the Trigger Viewer shows which actions ran and why the others did not. Add a "Check trigger match" button next to the test. | done (PR pending) |
| F4 | **Run inspector** (Codex #7) | Record a small step list per run from `SubActionStarting` and its result: state, duration, error and branch taken. History shows the timeline with a link to the failed step. Capped and in memory; arguments redacted before any export. | done (PR pending) |
| F5 | **Live readiness panel** (both) | The required checks for this profile (chat received, OBS answers a read-only call, overlay connected), each Passing, Blocked, Stale or Unverified with one fix button. The pinned controls from U5 go here. | todo |
| F6 | **Import staging and dependency mapping** (Codex #8) | Building on R3: list the missing OBS scenes, files, voices and accounts, let the user map them, then **Enable** as a separate step. | todo |
| F7 | **Command and action templates** (Grok) | Starter templates in the empty Commands pane: !uptime, !so, !followage, !sr, !points, !quote. They reuse F2's "create off, preview, enable". | todo |
| F8 | **Dry run / preview effects** (Codex #6) | Only after F3 and F4: an allow-list of steps that can be previewed. Anything else (scripts, files, integrations, globals) shows as "not previewed". No external writes. | todo |

### WP7. Parked (needs Kris's decision or demand first)

| ID | Item | Why parked |
|---|---|---|
| P1 | (moved to WP8) | Kris put automatic updates back in the plan on 2026-11-29. |
| P2 | Localization (Grok Q1) | Large: every string is hard-coded and there are no resource files. Do accessibility (U6) first. |
| P3 | TikTok LIVE (Grok) | Large, and there is no official API for live events; needs research on what is allowed. |
| P4 | A bin for deleted actions that lasts across restarts | Undo within the session already exists. |
| P5 | Portable "recipes" (Codex #9) | After R4 and F6. |
| P6 | Leaving MkDocs (Grok Q3) | Material for MkDocs reaches end of life in May 2027; plan the move before then. |
| P7 | Release smoke matrix (Codex) | Start, Twitch and OBS, trigger to overlay, reconnect, import and restore, phone pairing; extends `docs/LIVE_TESTING.md`. Do it with the next release. |

### WP8. Automatic updates on every operating system (Kris, 2026-11-29; about 20 days)

**Goal:** no manual download, unzip or file replacement on any operating system. Users on 1.0.5 and 1.0.6 complain
that on Windows they have to unzip the new version over the old install by hand. Both reviews flagged the same gap
(Grok P2). Today `UpdateChecker.cs` only checks GitHub, and the **Download** button opens the asset in the browser.

[AUTO_UPDATE_PLAN.md](AUTO_UPDATE_PLAN.md) sections 4 and 6 hold the design. In short:
- **Ask first.** One prompt: **Update now**, **After my stream** or **Skip this version**. Never while live.
- **Check the download.** A signed manifest with the SHA-256 of every file, plus Authenticode on Windows.
- **Back up first.** A pinned `before-update` backup.
- **Swap.** A small native helper, `cuebot-update`, swaps the program folder.
- **Recover.** Automatic rollback after two failed starts, and "Go back to vX".

This work package builds that design for every operating system. It does **not** include the phone-compatibility half
of that plan (phases 1, 2, 6 and 7), which stays separate.

What changed since that plan was written (2026-11-17):
- **macOS is no longer blocked.** The app has been Developer ID signed and notarized since 1.0.5, which was its phase
  8 precondition. Swapping `Cuebot.app` keeps the signing identity, so privacy permissions survive the update.
- **Flatpak and AUR.** "All OS" means these must stop needing manual steps too, so they get their package manager's
  automatic route instead of only instructions.

| ID | Piece | Scope | Days | Status |
|---|---|---|---|---|
| A0 | Release manifest | Ed25519 signing key in the release environment, the `cuebot-release.json` + `.sig` + `SHA256SUMS` job, and the channel index (stable and pre-release) on a static host. | 2 | built (branch `v110/wp8-app`, not merged); skipped until the owner makes the key ([CODE_SIGNING.md](../CODE_SIGNING.md#update-signing-key)) and the [rulesets and environments](../CODE_SIGNING.md#protecting-it); workflows linted, never run |
| A1 | Download and prompt | In-app download into `<data>/updates/staging`, resumable and size-capped. Verify the manifest, then the SHA-256, then Authenticode on Windows and the code signature on macOS. Three-button prompt, live deferral, a `system.updating` event to the phones. | 3 | built (branch `v110/wp8-app`, not merged); proven end to end on Linux with the real helper; Authenticode and codesign checks not run on Windows or macOS; the phone apps do not show `system.updating` yet |
| A2 | Helper and swap | `cuebot-update` (Native AOT, signed on Windows and macOS, run from a temp copy). Journal, rename retries, pinned backup, health check and two-start rollback. Platforms: Windows zip folder swap, Linux tarball folder swap, AppImage file swap. | 7 | built (branch `v110/wp8-app`, not merged, with `v110/wp8-helper`): journal, retries, pinned backup, start counting, healthy mark, rollback and resume. Linux folder and AppImage-style swaps are tested end to end with the published helper, and release tarballs of two builds updated and rolled back. Open: Windows (CI and by hand), a real AppImage in a FUSE container, the manual matrix |
| A3 | macOS | Swap `Cuebot.app` for `Cuebot.previous.app` outside the bundle. Check the new bundle's signature and Team ID before swapping. Fall back to the download link when running from the disk image or a read-only (translocated) place. Test on the Mac host. | 3 | built (branch `v110/wp8-app`, not merged): swap, signature and Team ID check, refusal of disk-image and translocated places, download fallback. Never run on a Mac; open: CI and a signed bundle on the Mac host |
| A4 | Flatpak and AUR | **Flatpak:** publish a Flatpak repository (OSTree, signed) on a static host, and have the `.flatpakref` add it, so GNOME Software, KDE Discover and `flatpak update` update Cuebot. Flathub is a later option. Inside the sandbox, Cuebot then shows "Update with your software center" with a button that opens it. **AUR:** check that `cuebot-bin` is published (the README says it is not yet) and stays current from `release.yml`. Cuebot shows the right `yay`/`paru` command. Neither replaces files itself. | 3 | built (branch `v110/wp8-app`, not merged): signed Flatpak repository with `.flatpakrepo` and `.flatpakref` on GitHub Pages, tested locally with a throwaway key (install, update, going back, tampering); skipped until the owner makes the GPG key ([CODE_SIGNING.md](../CODE_SIGNING.md#flatpak-repository-key)); workflow linted, never run; x86_64 only. AUR: neither `cuebot` nor `cuebot-bin` is on the AUR (checked 2026-11-30), so Cuebot names no AUR command until the signed index says it is there. Publishing it needs the owner's AUR account and `AUR_SSH_PRIVATE_KEY` |
| A5 | Go back, withdraw, rollout | "Go back to vX", withdrawn-release banner, staged rollout bucket, `withdraw.yml`. | 3 | built (branch `v110/wp8-app`, not merged); going back proven end to end on Linux; workflows linted, never run |
| A6 | Moving existing users over | 1.0.6 and older cannot update themselves. Release notes and the update prompt in the first updater release explain the one last manual update in a single line, per OS. | 0.5 | docs written (branch `v110/wp8-app`, not merged); the line in the GitHub release notes is added with the first updater release |

**Tests:** AUTO_UPDATE_PLAN section 9:
- update, crash on start (rollback), crash before `Main`, helper killed between renames, locked folder;
- on Windows, Linux and macOS runners, plus an AppImage test in a FUSE container;
- the manual matrix before the first self-updating release: Windows zip in Downloads, on a second drive and in
  Program Files.

**Decisions** (from AUTO_UPDATE_PLAN section 11):
1. decided: custom helper;
2. decided for the channel index and manifests: GitHub Pages, beside the docs site;
3. decided: "Update automatically after my stream" is opt-in and off;
4. decided: a program folder that is not writable gets the checked download and manual steps;
5. decided: three pinned backups;
6. Flatpak repository on GitHub Pages (built in A4); Flathub stays a later option.

## 3. Order of work

1. **WP1 and WP2** together: green CI and true docs. Small, and they unblock everything else.
2. **WP3 S1**, as soon as possible: the only high-severity security finding. S4, S3 and S2 follow (S2 and S4 need Worker
   deploys, so ask Kris).
3. **WP4**: crash handling, requeue, import and restore. R4 (restore staging) also hardens the pinned backups WP8
   relies on.
4. **WP8**: automatic updates (A0 to A6). This is what users complain about most, and every later fix reaches users
   faster once it exists.
5. **WP5**: quick UI fixes, with docs screenshots regenerated in the same PRs. U7 (collapsible cards) goes first, so
   later Dashboard work uses the new control.
6. **WP6** in the F1 to F8 order. F2, F3 and F5 share the Dashboard; build them on one branch at a time.

WP5 and WP8 touch different files and can run in parallel sessions if Kris wants them sooner.

Release whenever a package lands and Kris says to release. Nothing here changes the release process.

## 4. Decisions for Kris

1. **S1 default:** turn null-origin trust off for everyone in the next release (recommended), even though some file://
   overlays will need the new opt-in setting.
2. **S1 password:** generate a WebSocket password automatically when the Streamer.bot server is switched on
   (recommended), or only warn.
3. **S4:** a private triage repo for reports (recommended), or keep public issues with stricter limits.
4. **S2:** decided 2026-11-29: ID tokens checked by Cuebot, no exchange in the Worker (it must not vouch for identities).
   Still Kris's: deploy the Worker, try real accounts, switch the secrets off and rotate them.
5. **R3:** import automation **off** by default (recommended), or keep the source state with a clear warning.
6. **C2:** decided 2026-11-29 (delegated): several takes for GLaDOS instead of a lower bar.
7. **WP8:** the six updater decisions listed in WP8.
8. **U7:** remember expanded cards for each person across all profiles (proposed), or per profile.

## 5. Where the reviews' material is

The archives were kept outside the repo (`/home/kris/GPT6.2-cuebot-review.zip`,
`/home/kris/Downloads/groks-cuebot-review.zip`). They hold the mockups referred to above: Codex's `ui-mockups.md` and
`images/`, and Grok's `images/` and `mockup-sources/`. Use them as reference when building F2, F4, F5, F6, U1, U2, U5
and the Servers page warning in S1.
