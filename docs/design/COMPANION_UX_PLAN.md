# Cuebot Companion: phone and tablet layout plan (Android and iOS)

The section "Decisions" at the end wins where it differs from the plan above it.

Review of ux/companion at ee6fb54a, 2026-12-26. Read-only design review. The four Android capture sets and mobile guide pictures are visual evidence. iOS recommendations come from SwiftUI and store behavior. No runtime tests were performed. Checks below are acceptance criteria.

**Decision.** Keep Deck as home and the five familiar destinations in order. [Issue #45](https://github.com/TechDaddyKB/cuebot/issues/45) asks for space to monitor chat and events together and for the menu to get out of the way. No permanent bottom navigation. Keep pinning opt-in even on new tablets. This avoids guessing who chose Off. Use existing Material 3 Compose and SwiftUI components and dependencies.

**Layout contract for every item.** Numbers are dp on Android and pt on iOS. Use available window width after side insets for navigation, then remaining content width W after any pinned menu for each screen. Compact C <600, medium M 600–839, wide WIDE ≥840. Short H <480 usable height takes priority for vertical spacing, including keyboard and split windows. Outer margins 12/16/20, 12 between columns. Native safe areas once. Controls at least 48×48 Android or 44×44 iOS, including toggles, icons, dismissals and chip hit areas. Never overlap adjacent hits. Allow taller rows. Use measured text fit to stack before truncating controls, including in M and WIDE. File names below are relative to Android companion/ui (.kt, sibling paths indicated) and iOS CuebotCompanion/Views (.swift, stores under ../Stores). Keep existing labels and outcomes unless a replacement is specified.

## 1. MUST • Make navigation visible without taking the screen

**Problem.** An unlabeled hamburger is the only clue that a new owner can read chat or a mod can join. At 600 a full drawer beside a page can leave phone width. Pending changes are easy to miss on iOS.

**Change.** C, M and WIDE unpinned get a leading ☰ Menu button in the existing top bar, current title and trailing actions. Keep Menu visible when space is tight, shorten the deck name first. Drawer width min(320, window − 48), scrollable, with Cuebot Companion, Deck, Dashboard, Chat, Mods, Settings, current selection and waiting count. Close on selection, scrim, Android Back/swipe or accessibility escape. Restore focus. Add iOS dot like Android and announce “Menu, 2 waiting in Mods”. No persistent hint row.

Keep menu.pinned, including explicit false. Android at ≥600 window width and iOS regular horizontal size class retain pin eligibility, including landscape phones. Use a labeled 112-wide vertical rail below 840, a 220-wide sidebar from 840. Wrap labels and scroll vertically. In compact iOS size class or below Android threshold temporarily use drawer. No preference writes on resize. Pinned selection stays open. Stream mode hides both. Preserve tab, scroll, sheet, chat draft and portal across layout changes. Short windows scroll the menu independently.

**Files.** Android RootScreen, settings/SettingsScreen. iOS RootView, SideMenu, SettingsTab.

**Check.** Fresh, explicit Off and On on each size, rotate twice and resize iPad. Every destination ≤2 taps closed, 1 pinned. Verify waiting count and notification entry from every page, no double menu and no stale scrim.

## 2. MUST • Separate owner setup from accepting an invite

**Problem.** All four unpaired screens assume ownership. Android sends “Pair a Cuebot” to Settings for another identical tap. A mod may ask for a code that grants full control. The guides and old app name the wrong desktop card.

**Change.** C/M center a scrollable block up to 480, aligned to the top when short. WIDE or short with ≥720 use two columns up to 880, actions left, instructions right. Title “Use your phone as a remote”. “Pair only with your own Cuebot. A paired device has full control.” Primary “Pair a Cuebot” opens the actual pairing sheet on both. Secondary “Join with an invite” opens Mods’ existing join sheet directly. “Helping a streamer? Use their invite.” Keep “Try a demo Cuebot” and “Get Cuebot” as visible links. If memberships exist also show “Open my streams” to Mods. Keep Menu. Cancel returns to origin, success from first run opens Deck, from another page returns there. Pairing from Settings remains available.

Use the following copy on the start screen and in pairing help. “On your computer, open Buttons › Pair the Cuebot phone app. Under Phone app and REST API › Pair a phone, turn on Show pairing code. Scan it here. Keep the code off stream.” “Use the same home network as your computer.” In “Can’t find the code?” show “Open Connect › Servers. If Servers is hidden, click Show 1 more. Open Phone app and REST API. Older versions call it REST API. Choose your home network under Address or click Refresh. Follow any orange instructions.” Include the setup checks in item 3. Verified in MainWindowViewModel.NavLayout, CardCatalog, Views/MainWindow.axaml.cs and Views/Servers/ServersView.axaml. The Buttons shortcut is under Looking for… in the page list.

C/M sheet order is Cancel/title/Pair when manual, instructions, scanner (max 300 high or 35% of usable height), “Enter the details instead”, image/photo and paste. Keep image and paste in manual mode. WIDE or short ≥720 shows scanner/form left and alternatives/help right. Scroll with keyboard. No camera or denied access replaces preview with “Camera access is off. Choose a picture, paste a link or enter the details.” Invite variant omits manual entry. Keep native permissions and pickers. Put errors beside the failing option, announce them and rearm scanner after a rejected code. “No QR code found. Choose a picture that shows the whole code.” “Copy the pairing link from Cuebot, then try again.” Keep separate missing field, invalid port, wrong code, newer version and unreadable file errors. External links always ask “Pair with {name}?” and show host and port, full-control warning, Cancel and Pair. Never show secret values in errors.

**Files.** Android RootScreen, settings/{PairingScreen,QrScanner,SettingsScreen,SettingsViewModel}, mod/ModScreen. iOS RootView, SettingsTab (PairingView), QRScannerView, QRImageReader, ModsTab, ../CuebotCompanionApp.

**Check.** Owner and mod from clean install, camera denied/absent, bad then good QR, screenshot, empty clipboard, pasted link, manual fields with keyboard, external link cancel and accept, same computer re-pair. Follow both desktop routes in simple and full views. Retain gate-pair and Settings pair-button separately. Android CompanionUiTest currently taps both in succession. Update that flow to expect the scanner after gate-pair and cover pair-button independently.

## 3. MUST • Recover without deleting the pairing

**Problem.** A refused code, a stopped computer and a broken deck connection call for different actions. “Open Settings” can mean two places. iOS can keep loading after a deck stream error.

**Change.** C/M single scrolling column max 560. WIDE or short ≥720 split reason/actions and checklist, max 940. First show “Can’t reach {name}”, “Tried {address}”, a readable cause, “Retry”, “Paired Cuebots” (app Settings) and “Device settings” (system, where supported). Keep sanitized technical detail below. Show checks in order, with actual saved ports where known.

- “Open Cuebot on your computer. Connect both devices to the same home network.” “Allow Nearby devices for Cuebot Companion” on applicable Android, “Allow Local Network for Cuebot Companion” on iOS.
- “On a trusted network, open Connect › Servers › Network and security. Turn on Allow LAN connections.” Include the hidden Servers hint from item 2.
- “Turn on Phone app and REST API and HTTP server. If HTTP server is hidden, click Show … more settings. Check both Address fields. 127.0.0.1 only works on the computer. Use the computer’s home network address or 0.0.0.0 for all interfaces. Click Apply and restart servers.” Mention that this briefly interrupts connected tools. “Check that the firewall allows the API and deck ports on your home network. The defaults are 7475 and 7474.” Keep Troubleshooting link.
- API refusal → “Pair again” / “{name} no longer accepts this pairing. Scan a fresh code from your computer.” Direct “Pair again” and “Paired Cuebots”. Deck-only refusal → “Can’t open the deck” / “The deck code changed. Pair again with a fresh code.” Same buttons, keep Dashboard and Chat available. Missing deck → “This deck is off or was removed.” Refresh list and offer “Choose deck” when possible. Classify by typed failure when available. Generic failure offers Retry and details without inferring refusal.
- Leave live data in place during transient “Reconnecting…” with automatic recovery. Distinguish “Checking connection…”, initial loading, empty success, update required, server busy and failure. Show “Update Cuebot on your computer to use {Chat/Dashboard}.” only for known unsupported endpoints. Preserve other destinations. Never replay a press or post after a disconnect. Show “Couldn’t confirm {action}. Check before trying again.” on ambiguous outcome.

**Files.** Android RootScreen, ../data/Connection, deck/{DeckScreen,DeckViewModel}, dashboard/DashboardScreen, chat/ChatScreen. iOS RootView, DeckTab, DashboardTab, ChatTab, ../Stores/{ConnectionStore,DeckStore,DashboardStore,ChatStore}.

**Check.** Wrong address, custom ports, permission denial then grant, offline restart, API refusal, deck-only refusal, removed deck, older server, connection limit. Retry must resume live updates, including after initial failure. Check both Settings targets and no lost IDs. Replace Android test’s literal old “Allow LAN” assertion with the actual path, retaining unreachable/retry tags.

## 4. MUST • Give deck buttons the space and make exit obvious

**Problem.** The four-by-two example leaves much of the tall phone blank. The square cap in both DeckLayout implementations limits height. The picker and fullscreen symbols are hard to learn. A transparent exit over a real button can intercept it.

**Change.** All sizes keep the authored row/column coordinates, gaps, intentional blanks and order. Never pack holes. In normal mode use Menu, a tappable “{deck name} ▾” with existing stack symbol and “Choose deck” accessibility name for multiple decks, then “Stream mode” and fullscreen symbol. For one deck use plain name. At large text wrap toolbar into two rows if needed. Keep first-choice list with size and pages, active checkmark, automatic single deck, saved selection and live updates. No disabled fullscreen on unpaired screens. Empty success reads “No deck turned on” / “On your computer, open Buttons › Phone & Web Decks. Click + Deck or turn on a deck.” Offer Dashboard and Chat links.

C/M/WIDE use 12/16/20 normal inset, 8 in Stream mode. Compute available cell width x and height y after gaps and controls. Center cells sized min(x,1.6y) by min(y,1.6x), allowing taller portrait keys and wider landscape keys. Keep icons proportional and titles readable. Preserve all cells at once when possible. If authored density makes minimum targets impossible, retain full overview and direct taps, add “Larger buttons” with minimum-sized scrollable grid and “Fit deck” to return. Provide equivalent accessible list of named keys in row order. Never overlap enlarged hit boxes. In enlarged view use explicit arrows for page changes when horizontal panning is needed. Test extreme grids as a physical exception to minimum size in overview.

Multiple pages only, keep both arrows and swipe, “Live · 1 of 3” or “Page 1 of 3”. Short windows put arrows and counter in spare toolbar space if they fit, else keep footer. Stream mode stays one tap, hides chrome, keeps awake and retains swipe and notices. On entry briefly show “Hold the top-right corner to leave” plus “or press Back” on Android and “Swipe to change pages” when applicable. Keep a quiet corner exit mark, short tap there repeats hint, hold exits, accessibility activation exits directly. Reserve its target in unused margin or a narrow top strip when a key would intersect it. Keep existing hold region, avoid blocking notification dismissal. Restore menu, bars and normal sleep on exit, tab change, loss of usable deck or navigation via notification. Page failure says “Couldn’t change page. Try again.” Keep haptics, press animation, error flash and add spoken result.

**Files.** Android deck/{DeckGrid,DeckScreen,DeckViewModel}, RootScreen. iOS DeckGridView, DeckIconView, DeckTab, RootView, ../Stores/DeckStore.

**Check.** Sparse 4×2, full 4×3, dense, long labels, live values, icon/image, missing deck, multiple pages. Hit upper-right key, swipe without firing it, dismiss notice, hold, Back, rotate, open Mods notification, lose connection. Confirm exact item IDs and page requests, idle timer restored.

## 5. SHOULD • Put live controls first and keep connections honest

**Problem.** The 360 capture starts with gray services and a tall empty Quick actions card. The 1280 capture leaves two empty columns while Activity continues down the third. A disconnected service might be the one a streamer needs most.

**Change.** Full-width compact Profile row when switchable, connection strip, then pinned Quick actions or a single “Pin quick actions” row, timers, goals, Top spenders, This stream, Activity. Preserve server order within groups. Keep profile progress and errors above controls, also report control errors at the affected card. C and M below 720 use one column. At 720–839 and WIDE use two equal columns, spanning Profile, strip and Quick actions. Left timers then goals, right Top spenders then This stream. If one side has no cards distribute remaining cards in reading order. Activity spans both below, newest first, two-up by row from 1000 if text fits. One vertical scroll and pull to refresh. No independent dashboard scroll traps. At accessibility sizes fall back to one column. Keep selected period and platform through refresh. Keep controls when a particular leaderboard is empty. “No spenders for this period.” Omit unavailable leaderboard with no periods as today. Empty totals and activity become compact rows “This stream · Nothing counted yet” and “Activity · No events yet”. Never suppress a genuine zero or TEST entry.

Connections stay a directly tappable horizontal row on all sizes. Show Error, lost connections observed this session, Connecting, Connected, Unknown, then muted Disconnected. Separate the last group with “Disconnected ({n})”. Preserve stable order within groups, defer movement while touching or reading, keep active chip in view. Show a trailing scroll cue and optional “All connections” list for long rows. No service moves behind an extra tap. Preserve full name/state/status on tap. If no entries omit the row.

**Data.** src/Cuebot.Server/Api/ApiOperations.Companion.cs Dashboard() returns every services.Connections entry as name/state/status. No configured or in-use flag, even today. Never infer configuration from English status strings, a gray dot or a name. A definitive “configured only” filter would need new data and is out of scope. Missing/unknown state stays visible. Reset observed history on computer/profile switch. Dashboard also supplies totals, subathon.timers/goals, topSpenders and newest-first feed. Use existing client aggregation and period keys.

**Files.** Android dashboard/{DashboardScreen,DashboardViewModel}. iOS DashboardTab, ProfileSwitcher, ../Stores/{DashboardStore,ProfileStore}.

**Check.** Empty, all disconnected, OBS dropping midstream, unknown state, many connections, several timers/goals, empty Stream but populated Month, long feed and reconnect. Compare order, counts, detail and every chip against payload. Check 600 and 1280 both pinned and closed.

## 6. MUST • Protect live changes without slowing routine taps

**Problem.** Similar-looking buttons have different consequences. Numeric prompts can silently close on invalid input. A lightning icon alone does little to explain pinning.

**Change.** Keep toolbar bolt in place, label “Quick actions” when it fits and retain its accessible name. Add “Edit” at the card header. C/M/WIDE use 2/3/4 buttons per row when each gets ≥144, otherwise reduce count. Editor is a native sheet up to 600, full height on short screens. “Pinned” then “All actions”, group names, explicit “Pin”/“Unpin” and “Ask before running” per pin. “Turn this on for actions like ending a stream.” Retain Android arrows and iOS Edit/drag and Done. Add accessible Move up/down. “No enabled actions. On your computer, open Automation › Actions.” Distinguish loading from failure with Retry. Don’t prune pins on fetch failure. Preserve per-Cuebot order and flags. Show shield and spoken “Asks first” on protected keys. “Run {name}?” with Cancel/Run only when configured. Keep direct runs and normal deck presses. Never guess risk from names. Show “Started {name}” only on acknowledgment and retain failure details.

All widths keep timer and goal shortcuts in place with separate More button. Wrap actions together, then stack if necessary. Put destructive Reset last, separated. Keep “Reset {goal}?” / “This sets points to 0 and starts the steps over.” Cancel / Reset to 0. Keep Switch → “Switch to {profile}?” / “Cuebot restarts with this profile’s accounts, mods and actions. This takes a few seconds.” Cancel / Switch, plus separate live warning naming platforms if known, Cancel / Switch anyway. Preserve timeout and pull-down recovery. Use named submit actions “Add time”, “Add points”, “Set points”, “Set multiplier”. Accept signed amounts with an accessible minus control if the keyboard lacks one, decimal point/comma, reject invalid or nonfinite input inline “Enter a number.” or “Enter a multiplier greater than 0.” Keep text and focus. Preserve all server constraints. Prevent double submission of the same pending confirmation, never debounce intentional repeated increments.

**Files.** Android dashboard/{DashboardScreen,DashboardViewModel}. iOS DashboardTab, ProfileSwitcher, ../Stores/{QuickActionsStore,ProfileStore,DashboardStore}.

**Check.** Pin, reorder, rename upstream, disable, delete, relaunch and switch computers. Exercise protected cancel/run, ordinary repeat, ended timer, negative time/points, comma multiplier, invalid input, every overflow item, canceled reset, live refusal then force, offline action. Verify request counts.

## 7. MUST • Make reading, sending and moderation distinct

**Problem.** The 600 capture offers donation adapters alongside chat platforms. iOS packs everything into a segmented picker. The “All” above the keyboard can send to multiple places while the reader is filtered to one. A tap on a line has no visible cue.

**Change.** All widths use one horizontally scrolling native selection row labeled “Show” with All first, then selected, platforms represented by chat lines/notices or sendable, then other reported platforms in quieter styling. Maintain source order within groups, stabilize while reading, keep selection visible. Use a trailing cut-off/scroll indicator. Keep all chips one tap, no More gate. Hide redundant row for a single unfiltered source. Keep a way back to All if a filter goes stale. “No messages from {platform} yet.” with “Show all” versus “No chat yet. New messages will appear here.” Auto-follow while at bottom only. While reading older lines show “Jump to latest”. Keep deletion marks and ban/timeout notices.

Show “Tap a message to moderate” until first use, beside title when space permits or as a dismissible hint above messages. Keep tap and Android hold, native dialog/sheet up to 560, scrollable. Show user, platform, ID, message and applicable actions with server reasons. Preserve website links, duration adjustments, warning limits, missing ID explanation, Close and Cancel. Separate destructive Ban at end. “Ban {user}?” / “They won’t be able to chat on {platform} until you unban them.” No extra steps for routine tools.

Pin composer above keyboard. “To: All platforms ▾” or “To: {platform} ▾” and “Send as” Broadcaster / Bot on one row if they fit, else wrap. “Send a message” and Send below. M/WIDE may combine into one line with ≥240 for typing. Short windows allow vertical scrolling of non-composer content and temporarily compact events. Keep current default and independent reading/sending selections. If filtering one while sending to All, show “Sending to all platforms” at Send. On loss of a chosen destination or Bot with a draft, retain the draft and require an explicit valid choice before sending, never silently broaden it. Disable blank/in-flight sends. Keep keyboard submit where supported. Clear only submitted text on success. Show “Sent to {returned platforms}” using the client response, especially for partial success. If list unavailable use “Message accepted”. Never auto-resend. Keep failures and website outcomes dismissible.

**Data.** ApiOperations.Chat.cs Chat() and ChatCapabilities(), Core/Chat/ChatHub.cs. platforms lists adapters, sendablePlatforms lists possible senders, botPlatforms indicates bot availability. None proves whether a read-only source is configured. Deduplicate without case, include unknown names, use messages and moderation only for prioritization. Never use events as proof of chat. Missing arrays on older servers → keep reported names plus observed rows, existing All fallback and Broadcaster, no invented bot or permission. Distinguish absent from explicit empty senders before disabling Send for known “No platform can send right now.” Existing parsers can flatten missing arrays to empty, so retain legacy All if presence is unknown. Retain capability fallback and 10-minute preset when absent. All + Bot follows current eligibility when any target has a bot. The server may return only successful platforms. Both clients already return that list.

**Files.** Android chat/{ChatScreen,ChatViewModel}, core/Chat.kt if preserving field presence. iOS ChatTab, ../Stores/ChatStore, CuebotKit chat snapshot decoder if needed.

**Check.** Many adapters with only Twitch busy, read-only source, unknown new platform, old snapshot, no sender, no bot, mixed targets, partial success, offline draft, IME, fast incoming lines during moderation, missing ID, each tool state, warning boundary, Ban cancel/confirm. Verify actual destination and sender in requests independently of filter.

## 8. SHOULD • Keep Events beside the conversation

**Problem.** A 220-high open strip can consume landscape chat. A blank list can mean all categories are off.

**Change.** Keep the issue #45 arrangement. C and M below 800 show a full-width “Events” strip with newest headline, amount when available and expand chevron. Expanded list max min(220, ⅓ of remaining height), independently scrollable. M ≥800 and WIDE use a 320 right panel with count when ≥480 remains for chat. Use strip if text needs more width. Short or keyboard-constrained layouts temporarily show summary if fewer than two message rows would fit. Tap still opens a scrollable list sheet then returns to chat. Never rewrite expansion on resize. “No events yet” vs “No event types selected” / “Choose event types” jumps to Settings. When hidden use all space for chat. Use Dashboard feed, newest first across all platforms regardless of chat filter. Keep TEST, type, platform, title or user fallback, detail, time and amount wherever supplied. Distinguish unavailable feed from empty.

**Files.** Android chat/{ChatScreen,EventsCard}, RootScreen, settings/SettingsScreen. iOS ChatTab, EventsCard, SettingsTab, ../Stores/DashboardStore.

**Check.** 799/800 remaining width, pinned rotation, keyboard, hide/show, all six groups off then on, event from another platform while filtered, test item, no dashboard endpoint. Verify expansion survives relaunch.

## 9. MUST • Distinguish my approvals from streams I help with

**Problem.** Mods without a computer can miss joining. Streamers can mistake an empty queue or a connection failure for the absence of requests. At 1280 approval and invite rows span the screen.

**Change.** C/M one list max 640. WIDE two balanced columns up to 1120 when both sections have content, otherwise one centered 600 column. Put waiting work first or left. “Waiting for your OK · {Cuebot}” with summary, requester, target and relative time when present. Retain seven-day explanation for mod changes only. Differentiate Cuebot’s questions from edits. Show current outcome beside decision. Keep Approve and Reject apart, stack for large text. On conflict “{target} changed since {member} asked. Approve anyway replaces your version.” Require separate Approve anyway, preserve Reject. Disable that item while deciding. Keep expired, already decided and execution-failed outcomes distinct. Only show “Nothing waiting” after a successful, supported empty response, and keep it to one line. Distinguish unavailable, older, unconfigured and unpaired. Never block joining.

“Streamers you mod for” with saved name, signed-in identity and role, “Join with an invite” and “Scan the streamer’s invite or paste their link. No pairing needed.” Invite help “On the computer, open Chat › Mod portal › Invite a mod › Make invite link. Each invite works once for one account.” Retain camera/photo/paste, actual provider choices and purpose, browser/system sign-in, Cancel, retry, same-account reauthentication, portal state and Back. “That’s a pairing code. Ask the streamer for a mod invite.” for recognized mismatch. Keep portal full available width, server-rendered and role-limited. Reconnect banner and update guidance stay visible. Separate local “Forget on this phone” from portal “Sign out on this phone”. Keep overflow/swipe/context paths. Prevent accidental full-swipe deletion. Do not change session or key semantics.

**Files.** Android mod/{ModScreen,ModViewModel,ApprovalsViewModel,PortalWebView}, RootScreen. iOS ModsTab, PortalWebView, RootView, ../Stores/{ApprovalsStore,ModStore,ModMemberships,RequestAlerts}.

**Check.** Mod-only, owner-only, both, multiple memberships, zero/one/many changes, conflict, stale, question, unsupported portal, canceled auth, provider unavailable, sign-in return, offline resume, notification and role restrictions. Confirm leaving retains membership and signing out does what it says.

## 10. SHOULD • Shorten Settings without burying switches

**Problem.** Three captures are needed to read phone settings. On the large tablet the switches sit far from their labels.

**Change.** C/M grouped list max 600. WIDE two groups of columns up to 1100, left device and appearance, right events and support. One scroll. Order “Paired Cuebots” (name, address, In use, Pair a Cuebot), “Appearance” (System, Dark, Light), “Menu” (Keep menu open, “Stays open when there’s room. Stream mode hides it.”), “Chat events” (Show the events card and six existing switches when on), “Help and feedback” (Troubleshooting, Send feedback, Rate where available, Share), “About” (App, Cuebot, API versions when known). Keep choices inline. Replace repeated paragraphs with “On this device only. Events come from all platforms.” Wrap long group labels. Add a directly visible row menu on iOS alongside existing swipe for rename/remove. Disable destructive full swipe. “Remove” stays separate from activation. Preserve public feedback warning, included data, length limits, progress, service errors, issue link and rating availability. Use “Send publicly” on submit. No automatic posting.

**Files.** Android settings/{SettingsScreen,SettingsViewModel,FeedbackDialog}, ../data/Feedback. iOS SettingsTab, FeedbackView, ../Stores/PairedCuebots.

**Check.** Empty and multiple computers, active marker, rename/remove, menu toggle on narrow device then rotate, appearance, events off/on retains groups, offline versions, long text, feedback test double for rate limit/success/error. Never publish a real test issue.

## 11. MUST • Readability, reach and safe updates

**Problem.** In the phone Deck captures the dark deck ends in a pale navigation strip. Android Deck overrides status icons alone. A tiny chat line, filter or corner affordance is easy to hit by mistake. A production update must work with existing preferences and credentials.

**Change.** All widths apply the layout contract to every interactive row, including individual messages, profile choices, More, arrows, keyboard actions and switches. Use one semantic action per row unless it contains distinct buttons. Use platform text styles, Dynamic Type/scaled metrics and sp. At 200% and accessibility sizes stack controls, wrap headings and errors, allow scrolling inside sheets, keep Cancel and submit reachable above the keyboard. Preserve full names in accessible labels, state and value announcements, no per-second timer announcements. Use text or symbols alongside color for errors, live states, selection, TEST and confirmations. Target ≥4.5:1 text contrast, ≥3:1 large text and controls. Preserve authored deck colors, add local text backing where contrast fails. Honor reduced motion.

Draw the actual adjacent surface behind both system insets. Synchronize Android status and navigation icon appearance with that surface, including contrast protection for three-button navigation. Keep OS-required scrims. iOS match toolbar background, color scheme and safe areas, let the system own the home indicator. Restore app appearance after leaving Deck or closing a sheet. Exercise both light and dark decks over opposite app themes.

Do not rename preference keys, change defaults, clear stores or migrate credentials for a layout update. Preserve paired IDs, active selection, host/ports, instance IDs, HTTPS, encrypted tokens, device keys, memberships, pending sign-in, alert deduplication, feedback install ID, deckId, per-computer quickActions, appearance, menu.pinned and event visibility/groups/expansion. Keep per-platform scopes and old decoding. Any new hint state is additive. Do not write preferences because a layout hid something.

**Files.** Android ../MainActivity, RootScreen, theme/Theme, deck/DeckScreen and the screen files above. Verify ../data/{KeyValueStore,PairedCuebots,TokenCipher,ModMemberships}. iOS ../CuebotCompanionApp, Theme, RootView, DeckTab, all affected views and ../Stores/{PairedCuebots,Keychain,DeviceKeys,ModMemberships,RequestAlerts,QuickActionsStore,DeckStore}. Storage changes unnecessary.

**Check.** Install over a seeded previous build without clearing data. Verify all choices and both roles after two launches, offline and online. Test 360×640, 412×892, 600×960, 1280×900, rotated phones, iPhone small/large and iPad full/split. Check System/Dark/Light, gesture and three-button bars, keyboard, large text, TalkBack, VoiceOver, reduced motion. Test big font with pinned menu and smallest content pane. Compare taps and gestures for every row below. No new navigation step for existing tasks.

Keep all Compose testTag and SwiftUI accessibilityIdentifier values on the same logical controls, including dynamic suffixes and platform differences. Keep launch arguments and notification/deep-link routing. Compare identifier inventories before and after and exercise actual taps. Include menu-button, side-menu, tab-*, gate-*, link-pair, pair-*, deck-button-*, page-label, stream-mode, leave-stream-mode, profile-*, quick-action-*, action-*, goal-*, subathon-*, chat-*, mod-*, events-*, pending-*, approve-*, reject-*, membership-*, join-button / join-invite, settings-*, menu-pinned, appearance-* and feedback-*. Preserve testable scrolling parents. Update wording assertions and changed paths deliberately, never remove coverage.

For implementation run Android CI’s ci/gradle.sh :core:test testDebugUnitTest lintDebug assembleDebug and ./gradlew connectedDebugAndroidTest from clients/android. Follow .github/workflows/ios.yml for Swift package tests and CuebotKit and CuebotCompanion xcodebuild tests on iPhone and iPad. Update website/docs/guides/mods/phone-app*.md, especially desktop card labels, direct pairing, iOS recovery and Settings › Chat events, refresh affected pictures and both clients’ release notes. Roll back presentation changes independently, retaining data and old parsers.

## 12. NICE • Find an action in a long list

**Problem.** A streamer with hundreds of actions has to hunt by scrolling while live.

**Change.** When more than 20 enabled actions exist, place “Find an action” above All actions in the same editor on C/M/WIDE. Filter locally by name or group. Keep Pinned intact and keyboard closed until tapped. “No matching actions” and “Clear search”. Short windows scroll the field with the list.

**Files.** Android dashboard/DashboardScreen. iOS DashboardTab.

**Check.** Duplicate names in two groups, empty result, clear, pin, dismiss, reopen. Verify no server query or changed order.

## Preservation checklist

Check each row separately on Android and iOS. “Same” includes existing shortcuts, conditional visibility, cancellation, errors and accessibility actions. Server-supplied labels and user-created content remain verbatim.

| Check | Today | After |
|---|---|---|
| [ ] Navigation | Hamburger, scrim, Android Back/swipe, iOS escape, selected Deck/Dashboard/Chat/Mods/Settings, drawer auto-close | Same destinations and gestures via Menu, pinned rail/sidebar when requested |
| [ ] Waiting alerts | Android dot, both Mods counts, foreground notifications for mod changes and Cuebot questions, tap to Mods, permission handling | Same plus iOS dot, no new background polling |
| [ ] Start | Deck/Dashboard/Chat gate, Pair a Cuebot via Android Settings or iOS sheet, Try a demo Cuebot, Get Cuebot | Same gates, direct pairing, both links, added invite and saved streams routes |
| [ ] Scanner | Settings › Pair a Cuebot, camera access, live QR, choose image/photo, paste link, Cancel | Same sheet from Settings or gate, alternatives always present |
| [ ] Manual | Enter the details instead, computer address or link, API port 7475, deck port 7474, masked API token and optional deck token, optional name, Scan the QR code instead, Pair | Same fields, validation, defaults, toggles and submit |
| [ ] External link | Pair with name and host/port, Pair/Cancel, invalid link OK, separate portal return | Same, never auto-pair an external link |
| [ ] Recovery | Checking, tried URL, reasons, network/firewall/permissions, Retry, App settings/Open Settings, refused pairing, reconnect bar, update prompt | Same information and actions with distinct device/app targets and direct re-pair |
| [ ] Deck list | First chooser, dimensions/pages, automatic single and remembered choice, checked switch menu, disabled/removed/live deck changes | Deck › name/stack menu and chooser, same persistence and updates |
| [ ] Keys | Authored grid, blanks, gaps, colors, images, icon URLs/local icons, title, value, tap, press feedback, failures | Same grid and direct presses, accessible larger view for dense grids |
| [ ] Pages and notices | Previous/Next arrows, name/count, swipe including fullscreen, live page change, title/detail banner tap or auto-dismiss | Same, visible page cue and failure feedback |
| [ ] Stream mode | Top-right, hidden bars/menu, stay awake, hold corner, accessibility exit, Android Back | Same entry and exits plus hint and protected target |
| [ ] Dashboard | Loading, update/unavailable, pull refresh, live changes, reconnect, errors | Same scrolling Dashboard, inline recovery |
| [ ] Profiles | Multi-profile name/color, Switch or iOS row, list/current marker, Close, confirm/cancel, live Switch anyway, progress and reload | Same top row and safeguards |
| [ ] Connections | Scroll all chips, tap name/state/status, OK | Same one-tap details, prioritized complete strip |
| [ ] Editor | Toolbar bolt or empty card, enabled All actions with groups, pin/unpin, Pinned arrows or iOS Edit/move/Done, Ask before running | Same routes plus card Edit, shield and optional search |
| [ ] Run | Tap pin, optional Run/Cancel, feedback, name/deletion sync per Cuebot | Same card, same ask flags and order |
| [ ] Timer | Each name, time left, Running/Paused/Stopped/Ended, time added, multiplier, Start including restart, Pause/Resume, +1 min/+5 min | Same card and direct actions |
| [ ] Timer More | Add or remove minutes, 0.5×/1×/2×, Other multiplier, submit/cancel | Same menu, signed/decimal input |
| [ ] Goals | Each name, points, multiplier, progress, next/all reached, steps/checks, +1/+5/+10 | Same card and shortcuts |
| [ ] Goal More | Add points including negative, Set points, Multiplier, Reset, Reset to 0/Cancel | Same menu and confirmation |
| [ ] Top spenders | Stream/Day/Week/Month/Year/All time as supplied, All platforms or individual, ranks, names, platform, amounts, total, nobody yet | Same filters including empty periods, scroll when needed |
| [ ] Totals and Activity | This stream values/labels/detail, platform badge, event title/user/kind, detail, amount, relative time, TEST and empty states | Same Dashboard information, compact empties, spanning Activity |
| [ ] Read chat | All and each platform, live combined list, platform/name/body, deleted lines, moderation notices, autoscroll and history | Same filters and list, Jump to latest |
| [ ] Moderate | Tap or Android hold, user/ID/platform/message, Delete message, Timeout 1 min/10 min/1 h/1 day/7 days as offered, applied-time notes and fallback | Same dialog/sheet, capability and message-ID rules |
| [ ] More moderation | Ban/Cancel/confirm, Unban, Warn/text limit/submit/cancel, unavailable reasons, On the website, Close, outcome/OK | Same sheet, website links and outcome row |
| [ ] Send | Destination All or individual, Send as Broadcaster/Bot where eligible, text, Send, iOS keyboard submit, pending and failed draft | Same composer, explicit To and delivery feedback |
| [ ] Events | Newest headline strip, toggle/chevron, expanded scroll, wide side list/count, platform/type/test, amount/time, empty | Same Chat surfaces independent of filter, Settings shortcut |
| [ ] Approvals | Mods › Waiting for your OK, summary/time/member/area, expiry, Approve, Reject, conflicts, Approve anyway, notices/dismissal | Same controls first/left, distinguish questions, errors and empty |
| [ ] Memberships | Streamers you mod for, tap resume, identity/role, Android More, iOS swipe/context, Rename/Save/Cancel, Forget on this phone | Same list and routes plus first-run shortcut |
| [ ] Invite | Join with an invite, camera, paste, picture, cancel, invalid/used invite errors | Same Mods flow also reachable from start |
| [ ] Sign-in | Provider buttons as offered including Google/Twitch/Discord, browser or iOS sign-in, account check, cancel/back, retry, expired sign-in | Same provider and return handling |
| [ ] Portal shell | Streamer title, retained page, native Back/leave, More › Sign out on this phone, reconnect, missing UI/old WebView/start failure, external links, role alerts | Same hosted portal and permissions, no native replacement |
| [ ] Portal pages | Role-supplied Home actions/activity/Needs a yes/Connections, Chat/mod log/modes, Assistant, Actions, Commands, Rewards, Sounds, Overlays, Uploads, Audio, Scenes, Queues, Text-to-speech, My changes/Undo | Same portal, preserve every supplied control including newer pages. Compare identical role and server before/after |
| [ ] Computers | Settings › Paired Cuebots name/host/port/current, tap activate, More or swipe Rename/Save/Cancel/Remove, add another | Same first group and gestures, visible iOS More |
| [ ] Appearance and pin | Settings › System/Dark/Light, Keep menu open | Same inline choices, Menu above events |
| [ ] Event switches | Settings › Chat page › Show the events card, Follows, Subs and memberships, Tips/bits/Kicks/Super Chats/rants, Raids, Channel point redemptions, Everything else including live/offline | Settings › Chat events, same six switches, first four default on, last two off, master and expansion retained |
| [ ] Support | About › Troubleshooting browser, Rate the app where available, Share the app, App/Cuebot/API versions | Help and feedback links, versions under About |
| [ ] Feedback | Send feedback dialog/sheet, Problem/Idea, Short summary, What happened/Idea details, public disclosure, included device/version/language/appearance/connection/count information, scrubbing, Send/Cancel, progress, failure/rate limit, issue number, View issue, Done | Help and feedback › Send feedback, explicit public submit, same preview and results |

## Ten blind tasks

Use a disposable demo with two computers, multiple decks and profiles, test chat and simulated approvals. Give only the task, reset relevant state between trials and record first tap, time, wrong turns, help and unintended actions. Repeat one-handed on phone and tablet.

1. You want to use your new phone to control your own stream. Starting at your computer, get the phone ready to run a button.
2. You want to help another streamer. They sent you a picture of an invitation. Get into their stream without giving them control of yours.
3. You want to reconnect after your computer stopped responding. Find what to check, then try again without losing your saved setup.
4. You want to find the “BRB” button on the second page of another button set. Fill the screen with buttons, then get back to the rest of the app.
5. You want to add five minutes to the current countdown and see how close you are to the next goal.
6. You want to keep “End stream” handy, but an accidental tap must ask you first. Set that up and prove you can back out safely.
7. You want to read only Twitch and reply there as your bot without posting anywhere else.
8. You want to stop a disruptive viewer from chatting for ten minutes without banning them permanently.
9. You want to watch for raids while reading messages, hide follow alerts there and keep the list of app sections visible on your tablet.
10. You want to review a helper’s proposed change. You edited the same thing earlier and want to keep your own version.

## Decisions

1. **Connections.** `GET /api/v1/dashboard` now sends `setUp` (bool) for every connection (commit f96505e2 on ux/companion).
   - Dashboard strip: when a connection has `setUp: false`, leave it out. At the end of the strip a quiet chip
     "Show all (n)" / "Show fewer" brings the rest back for this visit. When the field is missing (older Cuebot) show all, as today.
   - Order: Error, Connecting, Connected, then Disconnected. Keep server order inside a group. No "observed history" logic.
   - A connection in Error or set up but Disconnected must be readable without relying on colour (a symbol or the word).
   - If nothing is set up: one line "No apps connected yet. Set them up in Cuebot on your computer."
2. **Chat platform chips.** Show All, then platforms that are set up, sendable, or have a line in the list. Other names the
   server reports only show when the connection information is missing (older Cuebot). No "quieter styling" group.
   With only one platform hide the row unless a filter is active. The name match with connections ignores case.
3. **Menu.** No bottom bar. Phones keep the menu button; add the visible word "Menu" beside the symbol only where it fits
   without squeezing the title (Android and iOS tablets, not small phones). `menu.pinned` keeps its meaning and stored value.
   New installs on a tablet (smallest width >= 600 dp / iPad) start with the menu kept open: write `menu.pinned = true` once,
   when the very first Cuebot is paired (or first membership joined) and the key was never set. Existing users: untouched.
   Pinned width: 112 rail below 840, 220 sidebar from 840.
4. **Deck.** Do cells up to 1.6:1 both ways, as in the plan. Skip "Larger buttons"/"Fit deck" and the separate accessible list.
   Instead titles must never be cut to nonsense: with large system text let the title shrink to fit (never under 10 sp/pt),
   break only between words when possible, and drop the icon before cutting the title.
   Stream mode: show the leaving hint for about 4 seconds on entry; keep a faint corner mark; a short tap on the corner
   shows the hint again only if no deck button is under the finger there (never swallow a press on a deck button: today's
   invisible 64 dp corner area does; fix that with hold detection that lets taps through).
   On Android the system's own "Viewing full screen, swipe down" message cannot be changed; our hint must come after it.
5. **Dashboard columns.** Up to 719 one column, 720 to 1099 two, from 1100 three if there are at least three groups with content.
   Use the space: Activity must not leave empty columns beside it (put it in the shortest column or span).
   Phones sideways count by width, so they get two columns. Accessibility text sizes: one column.
6. **Chat sideways on a phone.** At least three chat lines must stay visible with Events open and without the keyboard. Put Events beside
   chat when the width allows 480 for chat; otherwise cap its height. With the keyboard open, Events folds to its line for
   as long as the keyboard is open (stored choice unchanged).
7. **Item 7's "Tap a message to moderate" hint**: dismissible, remembered. Keep the send destination and "Send as" on one row
   where they fit.
8. **Item 9**: do as written but only with data the app already gets; no invented fields.
9. **Item 12** (find an action): do it, it is small.
10. **Not now:** two-up Activity rows, "Can't confirm" for ambiguous presses beyond an error text, high-density overview.
11. Words: the desktop places named in plan item 2 and 3 must be checked against the desktop source in this branch.
12. Everything the plan's preservation checklist lists must still be there. Existing test tags/identifiers stay.
13. Both apps use the same texts. Android texts are the reference; iOS conventions may change controls, not wording.

## Seen in the sideways pictures (must be fixed; check the same on iOS)

14. First start, phone sideways: the buttons are below the fold, so there seems to be nothing to do. The main button must be
    visible without scrolling at 640x360.
15. Menu, phone sideways: Settings is cut off below the edge with no hint that it scrolls. All five sections must fit at 640x360
    (smaller header, tighter rows, still 48 dp / 44 pt).
16. Chat, phone sideways at 640x360: one line of chat is visible, and with Events open neither chat nor the message box is.
    See decision 6; also use one row for Events + platform chips, or for "To"/"Send as"/text, when the height is short.
17. Deck, phone sideways: the page bar and top bar eat half the height, so keys are tiny. When short, put the page arrows and counter
    in the top bar and drop the footer.
18. Quick actions editor sideways: the sheet opens half-height and shows one action. Open it fully when short.
19. Scanner sideways: the camera picture fills the screen and hides "Paste" and "Choose a picture". Put them beside it.
20. Large phone sideways: the top bar keeps clear of the camera cut-out, the page content does not, so they don't line up. Use the same
    side insets for both.
21. Moderation on a platform that can't do it from here (Rumble): the same sentence and "On the website" link are repeated for every
    tool. Say it once at the top with one link when all tools share the same reason; list only the tools that differ.
22. Top spenders chip says "Youtube": use the platform's own spelling (YouTube).
23. Tablet upright: Settings, Mods and Choose a deck stretch across the whole width; use the width caps from the plan.
24. Dashboard tablet upright: with Activity in one column the other is empty for most of the scroll. See decision 5.
