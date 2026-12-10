# Changelog

## Unreleased

### After Milestone 9

- New design, in progress on `ux/implementation` (owner decision 83): one window with Home and five pages; Home shows the state, who answers, why, and one row per connection. A short introduction is shown once. The result of a DNS change is shown on Home as a card, and the Change DNS page says where a running change stands. A card on Home says when signs of an organization or a VPN were found.
- Home is reduced (owner decision 89): a line from this PC to who answers your lookups with the state's lock in the middle, the state, one sentence, and `Use Quad9` when it would change the state. `Verify now` is a refresh button in the footer, beside `Details` and a More menu with `Change DNS` and `Settings`. Why, every connection and the last change are on the new Details page; the former Details page is `Technical details`. Change DNS shows Quad9 first and the other three actions under "Other options". Exit is only in the notification-area menu. `Restore previous settings` is on Change DNS (and, since decision 91 below, on the result card of a change).
- History shows one row per change, grouped by day: who answered before and after ("Your router → Quad9"), the connection, what is known of the origin, and the time. A row opens to show the addresses, the settings and the DNS over HTTPS address (owner decision 90). Explain my DNS has a new last section, "When settings change".
- Home's line stays at the same height in every state. No focus rectangle is drawn unless the keyboard is in use. In a narrow window the state title is smaller so that it stays on one line, and the title-bar text ends with an ellipsis.
- From the acceptance pre-check of build 0.1.1092.0 (owner decision 94): `Restore previous settings` is offered only after a change DNS Guardian made and kept, so no longer on a fresh PC, and no longer disappears when another adapter changes. On Home nothing covers the state or `Use Quad9` any more: the card is part of the page and scrolls with it, the empty space above the lock gives way first, and after `Use automatic DNS` or a change that was put back the result stands in for `Use Quad9` until it is closed. A change that was put back has a row in History. Pages open with their sections closed. A second attempt at the Close button that stays red after the window is closed and opened again (the first did not work; with this one the button is not red on the owner's PC, and is still red on the acceptance machines). The Start with Windows offer no longer appears while a change is running, and a change that was put back with the cable pulled now gets its History row.
- **A VPN is told from your own connection (owner decision 97).** The state at the top is now the state of your Wi-Fi and Ethernet connections: a VPN or virtual network with its own DNS no longer turns it to `DNS Not Secured`, and the two notifications that came with every VPN connect and disconnect are gone. The sentence under the state adds "A VPN or virtual network also uses its own DNS." Connection cards carry the icon of their kind as Windows shows it, say whether Windows reports Internet access for that connection (not on a VPN card, where Windows' answer is about the tunnel itself; "Limited Internet access" on a network that asks for sign-in), and have a small mark of their own state; with a VPN they stand under `Wi-Fi and Ethernet` and `VPN or virtual network`. A VPN card says where the tunnel comes from, as far as Windows reports it (for example "WireGuard Tunnel"), and "no encryption set in Windows" where it said "not encrypted", because the tunnel may encrypt those lookups itself; its mark is neutral. On Details each connection's facts are rows with labels. One new notification, "VPN or virtual network connected", when one connects while the app runs. History no longer calls a tunnel's DNS server "Your router", the caption under the state never shows an adapter's name, and an adapter's name in a sentence is introduced by its kind and set in quotation marks.
- **A sixth state, `DNS via Rule` (owner decision 102).** When a name-resolution rule on the PC sends every lookup to DNS servers of its own, as a DNS filter, an encrypting DNS program, an organization's policy or something unwanted can set it, Home no longer shows a lock for settings that are not the ones used first. It says `DNS via Rule` and where the rule sends lookups, shows the rule as a card above your connections, and keeps each connection's own state on its card. The rule's appearing, changing and going are each told by a notification and listed in History. DNS Guardian does not say who made the rule, and never removes it.
- **Ask Quad9 (owner decision 101).** A new card on Details with a `Test` button: Windows looks up a name that only Quad9 answers, and the card says whether Quad9 answered and how the lookup reached it, for example "Quad9 answered, and received the lookup over DNS over HTTPS." When Quad9 did not answer, one more lookup, of a name Akamai runs, and a reverse lookup say which DNS service did. After `Use Quad9` the result card says the same in one sentence. These are new network contacts, made only then; `docs/privacy.md` lists them and what each receiver learns. The test is information: it does not decide the state.
- **A fifth state, `DNS via VPN` (owner decision 100).** While Windows asks a VPN or virtual network first for your lookups, the state at the top, the window's title and the notification-area icon say `DNS via VPN`, with a mark of its own that is not a lock: DNS Guardian cannot see inside a VPN, so this is not a verdict. Your own connections keep their state and their marks on their cards, and `Use Quad9` is still offered when they are not secured. A VPN's card is tagged `Asked first` or `Asked for some names`; a VPN that only name-resolution rules point to, such as Tailscale, now has a card, and Details lists the names. DNS Guardian now reads the content of those rules; it stays on this PC, out of the history and out of notifications (`docs/privacy.md`). The notification about a VPN whose DNS comes first is now titled `DNS via VPN`; a new one, "A VPN is now asked for some names", names no names. When a VPN stops being asked first, a notification now says so whatever state follows, for example `DNS Secured`: ""Quad9" (WireGuard Tunnel) disconnected. Quad9 on Ethernet 2 comes first again." A tunnel that reconnects again and again raises one pair of these in ten minutes, not one per reconnect.
- New notification (owner decision 99): every time a VPN or virtual network connects and Windows puts its DNS servers ahead of your own connection's, "A VPN's DNS now comes first" names the tunnel and says that your settings are unchanged and come first again when it disconnects. DNS Guardian reads the order Windows holds and changes nothing.
- From the acceptance re-check of build 0.1.1110.0 (owner decision 98): the notification "VPN or virtual network connected" comes the first time a VPN is seen and not at every later connect. A connection that is new is no longer announced as changed: "Ethernet 2 is a new connection. DNS was secured before." One name, "VPN or virtual network", also where the app said "VPN or other connection". On History a VPN's row has the gray information mark; on Home the marks of the connection cards stand in one column, level with the arrows. Fixed: a tooltip "Close" opened by keyboard on the X of a result card (issue 30); Tab reached "Close this offer" before `Turn on` (issue 31); Technical details could not be scrolled to its end with the mouse wheel in the smallest window with "All network adapters" open (issue 32).
- From the acceptance pre-check of build 0.1.1107.0: the smallest window is 360 by 480 at every display scale, also after the scale is changed while the app runs, wider at a larger Text size (460 wide at 200%) and never larger than the screen's work area (issue 29). In the title bar "DNS Guardian" is shown whole and "Preview" only where both fit. The tooltips of Back, `Check again` and a card's X no longer open over the page when the keyboard focus arrives; they are shown under the pointer (issue 30). A screen reader gets the description of the `Notifications` and `Start with Windows` cards with their switches.
- Fixed: minimize, maximize and close could be white on the light title bar after the app had been dark (issue 28). Fixed: a click on the notification-area icon did nothing visible when the window was open behind another window.
- Pages are built the way Windows Settings builds them (owner decision 96): a large title and a stack of cards, each with a title, a description and at most one control. Home is a status row (the lock, the state, its sentence, who answers and when it was checked, `Check again`, and the one action) followed by cards: one per connection, then `Change DNS`, `History` and `Settings`. The line from This PC to the provider, the footer, the `Details` button and the More menu are gone. Settings uses switches; Technical details has a `Copy` button for the DNS servers, which puts their text on the clipboard and sends nothing anywhere. Back is in the title bar, which shows the app's name; the state stays in the window's title for the taskbar and Alt+Tab. The cards are the Windows Community Toolkit's settings controls (MIT). Nothing about DNS changes.
- The notification-area icon (owner decision 95): a left click now opens the window at once, at the corner of the screen where the icon is; before, it waited for a possible double-click and then showed the menu, which could look like nothing happening. Enter and Space on the icon open the window too. The right-click menu no longer has `Check again` (the window checks again when it comes back); it has the state, then `Use Quad9…` or `Use automatic DNS…` when the window offers that, then `Exit`, and each item shows a short tooltip. Nothing in the menu changes DNS: the two new items open the window where the change is confirmed. A screen reader reads the items' names, not the tooltips.
- The licence is the GNU General Public License, version 3 only (owner decision 93). `LICENSE` and `THIRD-PARTY-NOTICES.md` are new.
- Inside the window the accent is now the brand teal, whatever accent color is set in Windows: `Use Quad9` is the one filled button, links are teal and underlined, and no button in a dialog is filled. With signs of an organization or a VPN, `Use Quad9` is an ordinary button on Change DNS too. Contrast themes are unchanged.
- Settings has an About block: the publisher, and the privacy policy, terms of use, license agreement and source code, each marked "(not published yet)" until it has an address. Change DNS says that DNS Guardian is not connected with Quad9. The documents no longer call DNS Guardian open source: no license is chosen yet.
- `Verify now` is now `Check again`, in the window and in the notification-area menu. `DNS Partly Secured` reads "Encrypted, but Windows may fall back to unencrypted DNS" on Home. Details says that the provider still sees your lookups and that some apps use their own DNS. What Quad9 blocks is given as what Quad9 states. The result of `Use Quad9` says the setting stays if DNS Guardian is closed or removed; Settings says how to go back first; Technical details says where the saved settings are kept and what Windows keeps after going back. The first time you close the window, one notification says DNS Guardian is still running. The Start with Windows card shows the result of `Turn on`.
- Wording corrected where it said more than the code does: what Quad9 does with your IP address is given as what Quad9 states; the confirmation on a work PC or with a VPN is "before it sets Quad9", not "before changing DNS"; the watch after a change is "less than a minute"; settings are put back if the Internet stops working "right after the change"; "Your lookups are still set to be encrypted" in the dialog for Quad9 without malware blocking. The documents now describe the one test lookup, the registry values read, and when `Restore previous settings` is offered.
- **Removed (owner decision 92): "Keep my DNS settings when DNS Guardian is closed".** Gone with it: the question on exit, going back to automatic DNS on exit, and the card "Set your DNS provider again?". The settings you apply are Windows settings and stay when DNS Guardian is closed or uninstalled. If you had turned the choice off, nothing changes in Windows; you are no longer asked. Exit from the notification area exits, except while a DNS change is running.
- Explain my DNS is no longer a page: Details holds "What this means", "What you can do" and "When settings change" as closed sections. Home offers once to turn on Start with Windows.
- From a review against two kinds of user (owner decision 91). Under `Use Quad9` on Home: "Sets encrypted DNS from Quad9, a non-profit." and "Windows asks you first, and you can undo it." Every button that leads to the Windows prompt carries a shield. A change no longer moves the window to Change DNS: Home shows "Waiting for your approval", then "Checking that the Internet still works", then the result, which carries `Restore previous settings` after a change that was made and kept. On Change DNS a choice that is already set says "In use" in place of its button, and "Previous settings" is offered only when there may be something to restore, so Windows no longer asks for approval of a change that changes nothing. Result cards that need no attention have no "Technical detail" line. Shorter texts in the two confirmation dialogs and on Settings. Home says "Website lookups are (not) set to be encrypted" and "DNS cannot be checked without a connection".
- From the acceptance pre-check of build 0.1.1086.0: minimize, maximize and close follow a switch between light and dark while the app runs (issue 21); a caption of two or more lines under an icon on Home no longer moves the lock or lies over the icons (issues 22 and 24); the "Alt+Left" tooltip no longer appears over the page (issue 23); "Why DNS Guardian sets only Quad9" wraps at large text sizes (issue 24). Known and open: since that fix the app can end when a contrast theme is turned on or off while it runs (issue 27).
- Links are underlined, so they can be told from plain text with any Windows accent color. `Explain my DNS` sits beside `Verify now`. After an upgrade, Home shows `Restore previous settings` when the most recent change in the history was made by DNS Guardian (owner decision 86).
- The card about a VPN, a work account or DNS rules is on Home only when Home offers `Use Quad9`; the card about an organization running the PC is always shown. "Already set to Quad9" is checked against what Windows reports again. History entries are cards, dated "Today", "Yesterday", then the date (owner decision 87), with the settings before and after on a "From" and a "To" line (owner decision 88).
- The summary for `DNS Partly Secured` now opens with "Not fully private." instead of "Potentially unsafe." (owner decision 82).
- Faster reaction to a DNS change (owner decision 81). The window and the tray icon now follow a change within a moment, and the notification comes after about one to four seconds; before, everything waited two to ten. A notification and a history entry are still made only once Windows has finished writing the change.

### Milestone 9 - release hardening (in progress)

- **Removed (owner decision 80): adding your own DNS provider.** DNS Guardian now sets Quad9 only, with or without malware blocking. Gone: the `Add a provider` form, `Use <name>` buttons for added providers, removing a provider, the second confirmation window, and `Forget confirmed providers`. Entries below that describe these are history. If you prefer another provider, set it in Windows Settings: DNS Guardian still names it and reports `DNS Secured` when it is encrypted without fallback, and adds that it was not set by DNS Guardian.
- If you had added a provider with an earlier preview build and Windows is set to it, nothing changes in Windows. The provider is no longer listed in DNS Guardian, and its files are no longer read.
- Only administrators can read DNS Guardian's folder under the program data folder again (decision 78 reversed).

- Accessibility: the protection state, the result of a DNS change and the messages of `Add a provider` are announced to screen readers; keyboard focus returns to the button pressed; the `Add a provider` form shrinks with the window; sub-headings are headings; `Exit DNS Guardian` is also under `Settings`; the tray menu has access keys.
- Dialog buttons are shorter: `Change anyway`, and `Yes, go back` / `No, just exit` / `Don't exit` when exiting.
- Security review of the elevated helper. Fixed: provider names are limited to plain English letters, digits and a few marks; a name containing Quad9, Cloudflare, Google or AdGuard needs that provider's own DNS over HTTPS domain; lookalike addresses are refused; the helper's confirmation window has OK and Cancel so that no letter key answers it. Open, recorded in `docs/threat-model.md`: the confirmation window can be covered by another program's window; a user can block changes by creating the data folder first.
- Removing a provider you added now also removes its confirmation, after a Windows prompt, so its servers cannot be set again without the confirmation window. No prompt is shown for a provider that was never used.
- When a DNS change fails because the folder for saved settings is not protected, the message now names the folder and says how an administrator recovers.
- From the acceptance pre-check of Milestone 5: the offer to set your provider again is now directly under the status, so it is on screen when the app opens (issue 11); a DNS over HTTPS address with a numeric address as its host is refused when adding a provider, because Windows does not accept it (issue 13); the exit question's buttons are short enough for a 1280x800 screen (issue 15); the result of `Check administrator helper` starts with the plain sentence.
- After you set a provider, DNS Guardian now has Windows make one test lookup of the provider's own name, and puts your previous settings back when nothing answers (issue 12). Before, a provider whose servers did not answer was kept and shown as `DNS Secured`. This is the app's only network contact; `docs/privacy.md` describes it.
- Removing a provider, or forgetting confirmed providers, while Windows is set to a provider you added now asks first and switches to Quad9 before removing anything. Before, the provider disappeared from the list and stayed set in Windows.
- The status now says when the provider Windows is set to is not in DNS Guardian's list of providers (set outside DNS Guardian, or removed from the list).
- With `DNS Not Secured`, the status now says who answers your lookups, as far as the settings show it: a provider by name, your router, or an address DNS Guardian does not recognize.
- Notifications now stay in the Windows notification center after they leave the screen, and have an `Open DNS Guardian` button. Before, a notification you were not there to see was gone.
- Fixed: every exit left an `Application Error` entry for `DnsGuardian.App.exe` in Windows' Application log. Nothing was visible and no setting was affected.
- Fixed: removing a provider that was never confirmed no longer asks for Windows approval. Users of the PC can now read (not change) DNS Guardian's folder under the program data folder, so the app can see what was confirmed.
- Fixed: `Add provider` clicked with the mouse while a server field had the focus showed no reason when it refused.
- Fixed: `Clear this list` is disabled when the list is empty; the title bar is no longer a Tab stop; after `Restore previous settings` brings a provider back, Exit asks about going back to automatic DNS again.
- New: `Forget confirmed providers` under `DNS providers`. Servers you confirmed once used to stay confirmed for good, even after removing the provider; this makes DNS Guardian ask again. It needs a Windows prompt and changes no DNS setting.
- New: `Use Quad9 without malware blocking` now asks for confirmation first, with `Cancel` as the default.
- New: `SECURITY.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `docs/threat-model.md`, `docs/releasing.md`, a privacy review in `docs/privacy.md`, Store preparation in `docs/store-release.md`.
- New workflow: pushing a version tag creates a draft pre-release with the test package. Nothing is published without a person publishing the draft.

### Milestone 8 - well-known providers in "Add a provider"

- Quad9 stays the only provider DNS Guardian offers (owner decision). No other provider gets a built-in button.
- `Add a provider` now accepts Cloudflare and Google Public DNS, which Windows also knows, but only as themselves: their own servers, under their own name, with their own DNS over HTTPS address. Before, their servers were refused outright.
- When a DNS server of one of them is entered in the form, DNS Guardian fills in the name, the other servers and the DNS over HTTPS address for the user to check. Nothing typed is overwritten, and nothing is added until `Add provider` is chosen.
- Entering one of those providers' DNS over HTTPS addresses fills in the form in the same way.
- New button `Use Quad9 without malware blocking` under `Change DNS`, next to `Use Quad9 (recommended)`. It sets Quad9's `9.9.9.10` service: same provider, encryption and privacy, but no website is blocked. The text beside each button explains the difference, and the status names it `Quad9 (no malware blocking)`. It cannot also be added by hand.
- AdGuard (its default service) is recognized in the same way as Cloudflare and Google: named when found in use, filled in when one of its servers or its DNS over HTTPS address is entered, and never given a button unless the user adds it. Its details are the ones AdGuard publishes; Windows does not carry them.
- The form names no other provider until the user has typed one of its DNS servers or its DNS over HTTPS address.
- The details come from a fixed list inside DNS Guardian that matches what Windows ships. The list Windows holds on the PC is not read, because programs with administrator rights can add to it.
- Known limitations: the form fill and the resulting `Use <name>` button have not been tried by hand; the app does not describe how these providers handle query data and points to their own privacy policies.

### Milestone 7 - organization and VPN safety

- DNS Guardian now looks for signs that an organization or a VPN may need this PC's DNS left as it is: a domain join, a Microsoft Entra ID join, device management enrollment, DNS settings or name-resolution rules made by policy, an added work or school account, locally set name-resolution rules, and an active VPN or virtual adapter with its own DNS servers.
- Added `Organization or VPN` to the main page and `Signs of an organization` under `Diagnostics`.
- `Use Quad9`, `Use <name>` and the offer to set a provider again now explain the risk and ask for confirmation first when such a sign is found. `Cancel` is the default. `Restore previous settings` and `Use automatic DNS` are not questioned.
- Signs that personal PCs also show (a VPN, a work account, local rules) are only ever treated as a possibility. A signal Windows cannot report counts for nothing.
- The signals are read on the PC, without administrator rights. No domain, tenant or account name is kept or shown, and nothing is stored or sent.
- Known limitations: the warning is advice and can be overridden; not tested on a real domain-joined, Entra-joined or Intune-enrolled PC; a VPN or virtual adapter with its own DNS servers causes the question every time; split DNS is outside this version.

### Milestone 6 - monitoring

- DNS Guardian now notices when DNS settings change: it compares each check with what it saw before, including the last check before the app was closed, so a change made while it was not running is found at the next start.
- Added notifications, shown through the tray icon, for material changes only: DNS no longer secured, DNS only partly secured, DNS secured again, and a different provider put in place by something other than DNS Guardian. Selecting a notification opens the app. An unchanged state, loss of the Internet connection, the first check ever, and a change made through DNS Guardian are not announced.
- Added `Recent DNS changes` to the window: the last changes of DNS settings, newest first, with the settings before and after and what is known about who made the change (DNS Guardian, the network, or not known). No program is ever named. The list keeps 100 entries, stays on the PC, holds settings only, and can be cleared.
- Added `Notify me when DNS protection changes` and `Show a test notification` under `Settings`. Notifications are on by default.
- Waking from sleep now leads to a fresh check.
- Monitoring only reads. A change that is noticed is reported, never undone automatically.
- Known limitations: the app must be running to notice a change as it happens; notifications have no buttons, and one selected later from the Windows notification center may not open the app; the notification itself, selecting it, and waking from sleep are checked by hand only; no organization or VPN checks before a change (Milestone 7).

### Milestone 5 - transactional safe configuration

- Added `Change DNS` to the window: `Use Quad9`, `Restore previous settings`, and `Use automatic DNS`. This is the first build that changes a Windows setting, and only when the user chooses one of these.
- A change is a transaction: Windows must report Internet access, the current settings are saved, the change is applied to the active Wi-Fi and Ethernet connections, Windows connectivity is watched, and the previous settings are put back automatically if Windows stops reporting Internet access.
- The elevated helper now changes DNS through `SetInterfaceDnsSettings`. It chooses the adapters itself, keeps its snapshot in a folder only administrators can change, reads back every write, and rolls back by itself if the app does not confirm the change within 60 seconds.
- The helper that ships is compiled to native code and refuses to change DNS otherwise, or when run from outside a protected folder. The pipe to it now admits administrators only.
- Quad9 is applied with encryption required. After a change the app reports what Windows shows, not what the helper said.
- A provider the user added can be applied too, with its own `Use <name>` button (owner decision, replacing "Quad9 only"). The first time its servers are used on a PC, the elevated helper shows them in its own window and sets them only when an administrator answers Yes. The confirmation is remembered for exactly those servers in a folder only administrators can change.
- Added the checkbox `Keep my DNS settings when DNS Guardian is closed`, on by default. When it is off, the app asks on exit whether to go back to automatic DNS, and offers the last provider again at the next start. These are offers only: nothing changes without the user's answer and a Windows approval prompt (PRD section 26 amended by the owner).
- Known limitations: Windows Administrator Protection and standard-user elevation are not tested yet; the write path has run only on the CI virtual machine before the owner's checks; the confirmation window for a user-added provider relies on the administrator reading it; no notifications (Milestone 6) and no organization or VPN checks before a change (Milestone 7).

### Milestone 4 - provider profiles

- Added the provider profile model. Quad9 is the one provider DNS Guardian offers.
- Added `DNS providers` to the window: the user can add and remove their own secure DNS provider. Details are checked, encryption is always required, and only an https DNS-over-HTTPS address is accepted.
- A user-added provider is named in the state and the explanation when Windows is set to use it.
- Adding or removing a provider does not change DNS. Still no DNS changes and no notifications.

### Milestone 3 - Explain my DNS

- Added `Explain my DNS`: a plain-language explanation of the current state, who answers DNS lookups, why the state is not Secured, and what the user can do, with expandable technical details.
- The explanation is written on the PC from observed settings. Nothing is sent anywhere and no AI service is used.
- Still no DNS changes and no notifications.

### Milestone 2 - state evaluation

- Added four states, shown as text in the window and the tray tooltip: `DNS Secured` (green), `DNS Partly Secured` (yellow), `DNS Not Secured` (red), and `No Internet` (gray). The PRD was revised from three states at the owner's direction.
- `DNS Partly Secured` is shown when lookups are set up to be encrypted but Windows may fall back to unencrypted DNS.
- The app says who provides DNS when it recognizes the provider (Quad9, Cloudflare, Google Public DNS). Encrypted DNS from any provider is Secured; an unrecognized provider is described as such, never as unsafe.
- Added tray icons that differ by symbol as well as color for the four states.
- Added `DnsProtectionEvaluator`, which lists every reason the state is not Secured. Anything missing, unreadable or not understood results in Not Secured.
- Added reading of the computer-wide Windows policy for DNS over HTTPS. A policy that forbids it results in Not Secured.
- Still no DNS changes and no notifications.

### Milestone 1 - read-only DNS Guardian

- Added adapter classification from facts the network driver reports through Windows (interface type, hardware flag, physical-connector flag, Bluetooth medium), read with `GetIfEntry2`. Display names are never used.
- Added `AdapterPolicy`: only an active hardware Wi-Fi or Ethernet adapter is a management candidate. Every other adapter is left alone with a stated reason.
- Added the read-only observation: connectivity as Windows reports it, every adapter with its assessment, and each DNS server paired with the encryption Windows is configured to use.
- Added `DnsObservationMonitor` and `ObservationDebouncer`. Change signals from Windows are debounced (2 seconds quiet, 10 seconds maximum) and cause a fresh read only, never a DNS change. Connectivity is read first.
- Added plain-language wording rules: "configured", never a claim that lookups are encrypted; a constrained network "may require you to sign in"; a VPN is an indication ("Possibly in use").
- Replaced the feasibility page with a status page: Internet connection, Active connection, DNS servers and encryption settings for IPv4 and IPv6, VPN or virtual network, Last checked, and `Verify now`.
- Added Settings (start with Windows) and Diagnostics (all adapters with reasons, change notification counters, build information, `Check administrator helper`) sections.
- The tray tooltip now shows a short status line.
- Added tests for adapter policy, debouncing (with a controllable clock), the observation monitor, and wording.
- Known limitations: adapter classification is verified on one PC only; there is no secured/not-secured verdict yet (Milestone 2); notifications (Milestone 6), corporate or managed-DNS indication (Milestone 7), and DNS drift history are not built yet; the interface is intentionally plain, with visual polish planned for Milestone 9.
- This build never changes DNS.

### Milestone 0 - platform feasibility

- Added the solution: `DnsGuardian.App`, `DnsGuardian.Core`, `DnsGuardian.Windows`, `DnsGuardian.ElevatedHelper`, and two test projects, on .NET 11, WinUI 3, and Windows App SDK 2.7.
- Added `WindowsConnectivityMonitor`, which relays the connectivity level Windows reports and its change notification.
- Added read-only discovery of per-adapter DNS servers, DNS source, and DNS-over-HTTPS settings.
- Added an event-driven hint that Windows DNS configuration may have changed.
- Added the elevated helper skeleton with a closed operation list and a validated single-request protocol. Its only operation reports status and changes nothing.
- Added a tray-first packaged app with single instancing, an opt-in startup task, and a diagnostics page.
- Added test-signed MSIX packaging, install and uninstall scripts, and a CI workflow that uploads an installable package.
- Added `docs/feasibility-report.md`, including an open owner decision about Microsoft Store acceptance of on-demand elevation.
- This build never changes DNS and does not evaluate whether DNS is secured.

### Specification

- Defined three-state consumer model: DNS Secured, DNS Not Secured, No Internet.
- Made Windows native connectivity state authoritative instead of implementing custom Internet detection.
- Added transactional DNS switching with pre-change snapshot and automatic rollback on connectivity loss.
- Added captive-portal and roaming guest-Wi-Fi behavior, including compatibility with network-provided DNS.
- Added event-driven DNS-security reevaluation after Windows network changes.
- Added state-transition notification policy with debouncing and duplicate suppression.
- Clarified that network-change events trigger observation, never automatic DNS mutation.
- Added DNS configuration drift detection as a core V1 requirement.
- Added bounded local DNS configuration-change history without query/domain logging.
- Added conservative, evidence-based change attribution with Unknown as a valid result.
- Added Milestone 0 research for supported Windows process-attribution mechanisms and Store/privacy/performance implications.
- Prohibited automatic repair solely in response to externally detected DNS drift.
- Added owner `START-HERE.md` with Git/GitHub/Copilot bootstrap instructions.
- Added `AUTONOMOUS-DEVELOPMENT.md` execution contract and escalation rules.
- Added persistent GitHub Copilot repository instructions.
- Added specialized engineer, security reviewer, test reviewer, and release engineer agent profiles.
- Added owner acceptance-testing checklist.
- Expanded `START-HERE.md` with exact local Git initialization, GitHub CLI authentication/repository creation, push, verification, remote-recovery, and routine Git commands.
