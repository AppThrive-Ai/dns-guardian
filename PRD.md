# DNS Guardian for Windows - Product Requirements Document

**Owner:** AppThrive  
**Product type:** Native Windows desktop utility  
**Distribution goal:** Microsoft Store + GitHub  
**Business model:** Free/open-source, donation and sponsorship supported  
**Primary platform:** Windows 11  
**Technology:** C#, .NET 11, WinUI 3, Windows App SDK  
**License:** To be finalized before public release

## 1. North Star

> DNS Guardian is an independent, open-source Windows utility that tells users who answers their DNS lookups and whether Windows is set to encrypt them, and changes that setting on request, without inserting itself into their network traffic.

Trust and truthful status reporting take precedence over a reassuring green icon.

(Owner's revisions, 2026-12-08: "open-source" was removed from this sentence while no licence was chosen, and restored the same day when the owner chose the GNU General Public License, version 3 only. The repository is not public yet; `docs/store-release.md` holds the check that it is before anything published says "open source".)

## 2. Product vision

DNS Guardian answers one question: **Is Windows set to encrypt my DNS lookups right now?**

It observes Windows DNS state, explains it, verifies it, and when requested safely configures an approved encrypted DNS profile using Windows-native capabilities.

DNS Guardian is not a resolver, VPN, DNS proxy, DNS query logger, packet filter, ad blocker, or network traffic inspection product.

## 3. Core platform principle

Do not recreate Windows functionality that Windows already provides adequately.

- Windows determines network connectivity.
- DNS Guardian consumes Windows native connectivity state.
- Windows provides the DNS client and secure DNS mechanisms.
- DNS Guardian configures and verifies those capabilities.
- DNS Guardian adds understanding, safety, restoration, policy evaluation, and UX.

DNS Guardian MUST NOT implement its own general-purpose Internet connectivity detector or depend on AppThrive-controlled connectivity probes.

## 4. Primary consumer states

The product exposes exactly four top-level states. (Revised 2026-12-05 by the owner: a fourth state, `DNS Partly Secured`, was added, and the states no longer depend on a selected policy.)

(Revised 2026-12-10 by the owner, request 10.) There is a fifth, `DNS via VPN`, shown while Windows asks a VPN or virtual network first for lookups. It is not a verdict and has no place in the order of the other four: DNS Guardian cannot see inside a VPN. The state of the person's own connections is still worked out as before, the weakest of them, shown on their cards with their own marks, and it decides what the app offers; it is the state at the top again the moment the VPN is no longer asked first. `No Internet` comes before `DNS via VPN`. Its mark is not a lock and has none of the four state colors: two angle brackets with three dots between them, in the color of text. "Asked first" is established from evidence only: among the connected adapters that have DNS servers the VPN or virtual network has the lowest interface metric, alone; or a name-resolution rule for every name sends lookups to DNS servers Windows reaches through it. A tie in the metrics, or a metric Windows did not report, establishes nothing. This follows what was measured on Windows 11 with two ordinary connections (revised 2026-12-27 by the owner; it said "the order Microsoft states: name-resolution rules first, then the preferred interface, then all interfaces after a timeout"): Windows sends each lookup to both connections' DNS servers at the same moment and uses the answer of the one with the lower interface metric, unless that one says the name does not exist or does not answer; a name-resolution rule sends the names it covers to its own servers alone. "Asked first" therefore names whose answer Windows prefers, never an order of asking, and the person reads "preferred". It is never a claim about where a given lookup went.

(Revised 2026-12-10 by the owner, request 12.) There is a sixth, `DNS via Rule`, shown while a name-resolution rule for every name is in effect whose DNS servers are not reached through a VPN or virtual network. Windows looks at its name-resolution rules before any connection's own DNS servers, so the settings of the person's connections are then not the ones used first, and a verdict on them at the top would be false comfort. Such a rule is made by a program the person installed, by an organization's policy, or by something unwanted; DNS Guardian cannot tell which and cannot see how lookups are handled at the rule's servers, so it says what Windows holds and nothing about who made the rule. Like `DNS via VPN` it is not a verdict, shares its neutral mark, and leaves the state of the person's own connections on their cards. Order: `No Internet`, then `DNS via VPN`, then `DNS via Rule`, then the four. `Secure my DNS` is never the recommended action while such a rule is in effect. The rule's appearing, a change of its servers and its going are each told by a notification, under the same guards and the same ten-minute limit as a VPN that is asked first, and each recorded in the history with origin unknown. This is configuration drift (section 14B): recorded, never repaired. Rules for particular names that lead to no VPN are listed on Details and change nothing else.

(Revised 2026-12-10 by the owner, request 13, part B.) Home draws the path a lookup takes as a strip under the state, in place of the connection cards, which stay on Details: this PC, a stop where lookups are handed over (the router or another DNS server on the local network), and the DNS service, with a mark on each stretch: a lock where it is encrypted, the Partly Secured lock where Windows may fall back, an eye where it is readable, a question mark where nothing tells the app, and the letters VPN in a pill inside a VPN or virtual network. From this PC a mark comes from Windows' settings; beyond a local first stop it comes from Quad9's test, for the way Windows asks first only, and is said with the time of the test. There is a line per path when a VPN or a rule is involved, numbered no further than the measurement goes (revised 2026-12-27 by the owner; it said "in the order Microsoft states", with "asked next"): each connection with DNS servers is numbered 1, 2, 3 by its lowest interface metric, which Windows prefers, with no metric shown on Home (revised 2026-12-27 by the owner, decision 183), and the strip says "Windows uses 1's answer if it has one, and may ask 2 and 3 at the same time."; connections with equal metrics carry no number; beside a rule for every name, a VPN such a rule sends every name to, or a VPN asked for some names, it carries no number. One or two sentences under the strip say the same as the drawing, and nothing is conveyed by the drawing alone. The state is unchanged by all of this: it is how lookups leave this PC. With Quad9 already answering through the router, `Secure my DNS` stays the recommended action, because the first stretch is still readable, and says what setting it here would gain.

(Added 2026-12-27 by the owner, decision 183; belongs to sections 4 and 14A.) `How a lookup travels` is a page of its own, opened from a link in Home's footer, beside `DNS options` and `Preferences`, and from `See what it changes` under `Secure my DNS`, which opens it on `After Secure my DNS`. It draws this PC's route in Home's marks, larger: an app, Windows, the hosts file (when it lists any name), Windows' name rules, then a row for each connection that has DNS servers, with its first stop and its DNS service, a lock where a stretch is encrypted, an eye where it is readable, a question mark where nothing tells the app, and the letters VPN inside a VPN. Home's numbering of connections is the page's. A rule for every name sends the example, and only the example, to that rule's server, as Home says. An example lookup, `example.com`, labelled as an example, travels the route, down a fork from Name rules to each connection it is sent to, once when the page opens and again each time `Send an example` is pressed, never looped; where a name rule sends some names elsewhere, each such rule has a pass of its own after the example's, with that rule's name on the dot, and each sentence lights when the dot of its pass reaches the stop it speaks of. With Windows' animation effects off the finished drawing appears at once. One line under the drawing always says it is an example; sentences under it say the same as the drawing, and a screen reader reads them. `Now` and `After Secure my DNS` switch the drawing; `After` changes only what `Secure my DNS` would change (the person's own connections, encrypted to Quad9), leaves a VPN and a rule as they are, and offers the button itself. The animation uses the Composition animations Home's drawing already uses, with no package; at Text size 200% the drawing scrolls sideways inside its card instead of cutting a label. The one new thing read from Windows is the names in the hosts file, counted, held in memory while the page is open and never stored, logged or put in History; no browser setting is read, and nothing is fetched from the network. Home's drawing and words, and every path that changes DNS, are unchanged.

(Same revision as the fifth state.) The name-resolution rules in effect are read with their content: each rule's names and the DNS servers it sends them to, from policy or, when policy sets none, from this PC, and for each rule's first server the adapter Windows would reach it through (`GetBestInterfaceEx`). A connected VPN or virtual network that rules send particular names to is "asked for some names": it has a card, with that tag, and does not change the state. Rule content is shown in the window and nowhere else: it is not written to the history and no rule's name appears in a notification. (Revised 2026-12-11 by the owner: a rule for particular names that leads to no VPN is written to the history with its names and DNS servers when it appears or goes; see the paragraph added that day before section 21. No rule's name appears in a notification.)

The app states whether DNS is secured and, where it can tell, by whom. It does not speak to the user about policies.

**Revised 2026-12-09 by the owner (request 9 of the design session): the state is the state of the person's own connections.** These are the active Wi-Fi and Ethernet connections, and any other active connection with its own DNS servers that is not a VPN or virtual network, such as a tethered phone. When several are active the state is the weakest of them, because Windows by default sends lookups over every connected network at once (Microsoft, policy "Turn off smart multi-homed name resolution"). A VPN or virtual network with its own DNS servers is judged by the same rules and shown with its own assessment on its own card, but it no longer lowers the state: lookups to a tunnel's DNS server may be protected by the tunnel itself, which Windows' DNS settings do not show, and the person cannot act on it here. "Every DNS server in use" in the definitions below therefore means every DNS server on those connections. While such an adapter is active the app says so beside the state ("A VPN or virtual network also uses its own DNS."), and tells the person once when one connects (section 14A).

### DNS Secured
Windows reports normal Internet access AND DNS Guardian verifies that every DNS server in use is set up for encrypted lookups with no unencrypted fallback. This holds whoever the provider is. The provider is named when DNS Guardian recognizes it.

### DNS Partly Secured
Windows reports normal Internet access and every DNS server in use is set up for encrypted lookups, but Windows is allowed to fall back to unencrypted DNS. Presented as encrypted with a possible fallback to unencrypted DNS (owner's revision of 2026-12-08: on Home, "Encrypted, but Windows may fall back to unencrypted DNS" replaces "Not fully private: ...", which implied that DNS Secured is fully private). Earlier wording: presented as not fully private, because the fallback is not private. (Revised 2026-12-07 by the owner: "not fully private" replaces "potentially unsafe".)

### DNS Not Secured
Windows reports normal Internet access but some DNS lookups are not set up to be encrypted, or DNS Guardian could not establish that they are.

### No Internet
Windows does not report normal Internet access.

Internally, retain more detailed state for diagnostics, including Windows connectivity level, DNS resolution status, configured resolver, encryption status, VPN state, managed/corporate indications, and verification outcome.

Unknown or inconclusive DNS security checks MUST NOT become `DNS Secured` or `DNS Partly Secured`.

## 5. Native Windows connectivity requirement

Implement `WindowsConnectivityMonitor` using native Windows connectivity APIs and connectivity-change notifications.

The application should preserve Windows-reported connectivity distinctions internally, including no connectivity, local-only access, constrained Internet access, and Internet access.

Requirements:

- Event-driven monitoring.
- Debounce rapid network transitions.
- No periodic pings merely to recreate Windows connectivity state.
- No AppThrive connectivity endpoint.
- No public-site polling as the normal mechanism for connectivity determination.
- Diagnostic UI may explain the Windows-reported state.

Native Internet connectivity and DNS security are separate concepts. Windows connectivity state never by itself means `DNS Secured`.

## 6. Transactional DNS changes and rollback

Every DNS change initiated by DNS Guardian is a safety transaction.

### Before change

1. Read native Windows connectivity state.
2. In the normal consumer workflow, proceed only when Windows reports normal Internet access.
3. Capture the complete relevant DNS configuration.
4. Persist enough state for reliable rollback.
5. Record the configuration as the pre-change known-good candidate.

If baseline Internet access is unavailable, do not change DNS in V1. Explain that the change was withheld because a working baseline could not be established.

### Apply

1. Apply only an approved, validated DNS profile.
2. Apply the intended DNS encryption policy.
3. Wait for Windows networking state to settle using event-driven state changes and bounded timeouts.

### Post-change

1. Read native Windows connectivity state again.
2. If Internet access remains available, perform DNS-specific verification.
3. Verify configured DNS servers.
4. Verify expected encryption configuration.
5. Verify any provider-specific checks that are documented and reliable.
6. Commit the new state only when required checks succeed.

### Automatic rollback

If Windows reported Internet access before the DNS change and no longer reports normal Internet access after it, automatically attempt to restore the captured DNS configuration.

After rollback:

1. Observe Windows connectivity state again.
2. Verify the restored DNS configuration where possible.
3. Report whether rollback and connectivity recovery were verified.

Never claim that Internet connectivity was restored unless Windows reports the appropriate state.

A rollback whose outcome cannot be verified is a high-severity application condition.

## 6A. Captive portal and roaming Wi-Fi safety

Captive portals are a first-class consumer scenario, especially on hotel, airport, conference, coffee-shop, and guest Wi-Fi networks.

DNS Guardian must rely on native Windows connectivity/captive-network state rather than implementing a competing captive-portal detector. Windows may report constrained or non-Internet connectivity until the user completes the portal workflow.

Requirements:

- Treat constrained/local-only connectivity as `No Internet` at the top level.
- Never describe the DNS as secured merely because a secure resolver remains configured while Windows does not report normal Internet access.
- Never automatically reapply Quad9 or another public resolver while Windows is in a constrained/captive state.
- Never interfere with the Windows captive-portal experience or attempt to replace Windows' portal UI.
- Preserve enough pre-change DNS state to restore DHCP/network-provided DNS safely.
- Recognize that a guest network may require its network-provided DNS behavior for portal discovery or authentication. When Internet access is constrained after joining a new network, DNS Guardian must favor compatibility and user recovery over enforcing the preferred public resolver.
- When policy and implementation can do so safely, provide a user action that restores automatic/network-provided DNS for the active network so the user can complete the portal (owner's revision, 2026-12-08: as built this is `Use automatic DNS`; it is not temporary, and the settings stay until the user changes them again; the earlier working name was `Temporarily use network DNS`). This action is a DNS mutation and follows the normal snapshot/elevation/verification rules.
- After Windows reports a transition to normal Internet access, trigger a debounced DNS-security reevaluation. Do not silently reapply the preferred secure DNS profile.
- If the resulting DNS is not secure, report `DNS Not Secured` and let the user explicitly re-enable the preferred secure profile.

A network-change event is an observation trigger, never authorization to mutate DNS.

Quad9 on Wi-Fi is scoped to the network in use (2026-12-21):

- `Use Quad9` writes Quad9 (the same servers, the same DNS-over-HTTPS address, fallback not allowed) to the connected Wi-Fi network's own DNS setting and leaves the setting for all Wi-Fi networks automatic. Another Wi-Fi network then uses its own DNS servers, which is what a guest network's sign-in needs. Wired connections are unchanged.
- The saved settings, the automatic rollback and `Restore previous settings` hold both settings; on Wi-Fi the saved setting is put back only while the network it was saved on is connected, and a move from one Wi-Fi network to another is not reported as a settings change. The reader and the evaluator judge the setting Windows uses: the all-networks setting when it has servers, otherwise the connected network's own.
- A PC that already has Quad9 for every Wi-Fi network keeps it until the person changes it. `DNS options` says which it is and offers the move as one approved change.
- A Wi-Fi network not seen before reads `DNS Not Secured` with `Secure my DNS`, and one notification is shown for it, once per network. The notification only informs. Networks are told apart by a one-way digest of the saved name, never stored as a name.
- `Use Quad9` is still refused without normal Internet access, and nothing changes DNS automatically.

### Captive-portal user experience

Example flow:

1. User joins hotel Wi-Fi.
2. Windows reports constrained/local-only rather than normal Internet access.
3. DNS Guardian displays `No Internet` and, when appropriate, explains that the network may require sign-in or acceptance of terms.
4. DNS Guardian does not fight Windows by continuously restoring Quad9.
5. If network-provided DNS is needed, the user can restore/use automatic DNS through an explicit action.
6. Windows handles the captive-portal experience.
7. When Windows signals the network-state change and reports normal Internet access, DNS Guardian reevaluates DNS security.
8. If secure DNS is not active, DNS Guardian transitions to `DNS Not Secured` and may notify the user once.
9. The user can explicitly select `Use Quad9` to run the normal transactional provider-switch workflow. (Owner's revision, 2026-12-08: the action's name as built; the earlier working name was `Secure my DNS`.)

## 7. Platform requirements

Target Windows 11 only for V1.

Choose the minimum supported Windows 11 build based on the actual APIs and Windows App SDK release used. Do not claim support for a release until tested.

## 8. Technology stack

Use:

- C#
- .NET 11
- WinUI 3
- Windows App SDK
- XAML
- async/await for I/O
- nullable reference types
- solution-wide analyzers
- no log file (owner's revision, 2026-12-08: replaces "structured local logging"; the app writes no log, and adding one would add stored data and need a privacy review)
- dependency injection only where it materially improves boundaries or testability

Prefer Microsoft-supported Windows APIs over shelling out or adding dependencies when practical.

## 9. Native DNS architecture

DNS Guardian configures and observes Windows DNS rather than becoming part of the DNS traffic path.

MUST NOT:

- operate a local DNS proxy;
- install a packet interception driver;
- run an AppThrive resolver;
- tunnel user traffic;
- require traffic to pass through an AppThrive process.

## 10. Primary UI and tray experience

DNS Guardian normally lives in the Windows notification area/system tray and does not require a persistent taskbar window.

Top-level visual states:

- Teal: DNS Secured, with any provider
- Amber: DNS Partly Secured
- Orange: DNS Not Secured
- Grey: No Internet
- Red: errors only

(Revised 2026-12-07 by the owner; before: green, yellow, red and grey. `DNS Not Secured` is the ordinary state of a home network, so it no longer uses red.)

Color is never the sole accessibility signal. Always provide text.

Opening the app shows, on Home:

- The state
- Who answers lookups, as the far end of a line from this PC, for the connection that decides the state
- One sentence about the state
- Last evaluation time

One step away, on the Details page: why, in one sentence, and every connection with its encryption setting and its DNS server addresses. The full lists are on the Technical details page: Internet connection, active connection, IPv4 and IPv6 DNS servers, VPN or virtual network, and signs of an organization.

(Revised twice on 2026-12-08 by the owner. First: Home showed the state, who answers, why, and one evidence row per connection. Before that, opening the app showed all of these as separate items: overall state, resolver, encryption, IPv4 status, IPv6 status, active connection, unexpected resolver status, VPN indication, corporate/managed DNS indication, last evaluation time.)

Primary actions:

- Check again (named `Verify now` until the owner's revision of 2026-12-08)
- Details, which holds the explanation (owner's revision, 2026-12-08: the explanation is no longer a page or an action of its own)
- Change DNS provider
- Restore previous settings
- Settings

## 11. Explain My DNS

Provide deterministic, local, plain-language explanations derived from observed state.

No cloud AI is required. No DNS configuration details are sent to AppThrive.

Advanced technical details should be expandable.

Owner's revision, 2026-12-08: the explanation is part of the Details page, as closed sections ("What this means", "What you can do", "When settings change") under the settings it explains. The technical details are a page behind Details.

## 12. DNS provider model

Provider support must be data-driven where practical and independent of a single company.

A DNS profile should contain at least:

- provider ID;
- display name;
- description;
- IPv4 resolvers;
- IPv6 resolvers;
- DNS-over-HTTPS template;
- supported encryption behavior;
- filtering characteristics;
- documented verification capability;
- official documentation URL.

(Revised 2026-12-07 by the owner; this replaces the revision of 2026-12-05 and the earlier sentence that Quad9 is "not the product identity".) DNS Guardian sets Quad9 and no other provider: Quad9 with malware blocking, which is recommended, and Quad9 without it. The user cannot add a provider to DNS Guardian. A user who wants another provider sets it in Windows Settings; DNS Guardian then reports on it as on any other, by the rule of section 5, and names it when it recognizes it. The app recognizes the addresses of a few well-known providers so that it can name them. Recognizing a provider is not offering it.

Quad9 was chosen because it is a non-profit that states it does not keep a record of the user's IP address. DNS Guardian cannot verify what any provider does with lookups. (Revised 2026-12-21, decision 178: where a provider is named, the app says what that provider's own policy states about logging IP addresses, as "states", with the quote, the page and the day it was read from `docs/dns-providers.md`; it still does not rank providers, and says "Not known" where it cannot name who answers.)

## 13. Encryption policy

Profiles may support:

- **Encryption Required** - do not silently downgrade to plaintext.
- **Encryption Preferred** - encryption is preferred and plaintext fallback is explicitly permitted.

The UI must explain the difference. DNS Guardian MUST NOT display encrypted/secured status when required encryption is not observed.

(Revised 2026-12-05 by the owner.) When unencrypted fallback is permitted, the state shown is `DNS Partly Secured`, never `DNS Secured`.

## 14. DNS monitoring

Observe DNS and network changes without continuously rewriting configuration.

Relevant triggers include adapter, address, DNS, Wi-Fi, Ethernet, VPN, and resume changes.

Debounce event bursts.

Monitoring runs unelevated when possible.

## 14A. Network-change reevaluation and announcements

Windows network-change notifications are a primary trigger for DNS protection reevaluation.

When Windows reports a network status change, DNS Guardian must:

1. Debounce rapid or duplicate notifications so the network has time to settle.
2. Re-read native Windows connectivity state.
3. If Windows does not report normal Internet access, set the primary state to `No Internet`.
4. If Windows reports normal Internet access, reevaluate the effective DNS configuration and required encryption policy.
5. Recalculate the primary state as `DNS Secured`, `DNS Partly Secured`, or `DNS Not Secured`.
6. Update the tray icon, tooltip/status text, and open UI.
7. Notify the user only when the effective protection state materially changes.

Network-change events are observation triggers. They never authorize an automatic DNS mutation.

### Notification policy

DNS Guardian should remain quiet when a network change occurs but the effective protection state is unchanged.

Material examples:

- `DNS Secured` -> `DNS Not Secured`: notify once that DNS is no longer secured and offer to open DNS Guardian.
- `DNS Not Secured` -> `DNS Secured`: a brief recovery notification may be shown.
- Any state -> `No Internet`: update status; avoid framing ordinary connectivity loss as a security incident.
- `No Internet` -> `DNS Secured` or `DNS Not Secured`: update immediately after Windows reports normal Internet access and DNS reevaluation completes. Notify when useful, especially when protection has not returned.

Notification suppression must prevent repeated alerts for the same unchanged effective state during event bursts.

(Added 2026-12-09 by the owner.) One further notification: when a VPN or virtual network with its own DNS servers connects while the app is running, the person is told once, "VPN or virtual network connected", with the adapter's name in quotation marks, where it comes from as far as Windows reports it, and its assessment. It comes from the debounced reevaluation, never from the first reading after the app starts, is not repeated while the adapter stays connected, and nothing is said when it disconnects. The state does not change with a VPN (section 4), so without this nothing would say that some lookups may now go elsewhere. It only informs: nothing is changed or put back because a VPN connected. The notifications switch governs it.

(Revised 2026-12-10 by the owner, after the re-check of build 0.1.1110.0.) That notification is sent once for each VPN or virtual network: at the debounced reevaluation in which DNS Guardian sees it with DNS servers for the first time, the same comparison that gives it its "First seen" entry in the history. It is not sent at later connects of the same one, also not after DNS Guardian was closed and started. The very first observation on a PC announces nothing. And a connection of the person's own that is seen for the first time is not said to have changed: when it lowers or raises the state, the notification's cause reads "<name> is a new connection." in place of "The DNS settings of <name> changed." A VPN or virtual network is never named as the cause of a change of state.

(Added 2026-12-10 by the owner.) One case is announced every time, whether the VPN was seen before or not: a VPN or virtual network connects and Windows now puts its DNS servers first, ahead of the person's own Wi-Fi, Ethernet or cellular connection. "First" is the order Windows holds: among the connected adapters that have DNS servers, the one with the lowest interface metric, read with `GetIpInterfaceEntry` and never set. The notification "A VPN's DNS now comes first" names the tunnel, where it comes from as far as Windows reports it, and the person's own connection with who answers there, and says that the person's settings are unchanged and come first again when the VPN disconnects. It replaces "VPN or virtual network connected" for that connect. It is sent only when the order changed since the observation before; the order found at the first observation after the app starts is taken as known; nothing is said when the order goes back; and nothing is claimed when the order cannot be told (a metric Windows did not report, or two adapters with the same lowest metric). It describes Windows' settings, not where a given lookup went. It only informs: nothing is changed or put back.

(Revised 2026-12-10 by the owner, request 10, which replaces the notifications about a VPN above where they differ.) When a VPN or virtual network starts to be asked first, the notification's title is the state's name, `DNS via VPN`, with the same sentence. When one starts to be asked for some names: "A VPN is now asked for some names", with its name and where it comes from, and no rule's name. One with its own DNS that is neither is announced once, the first time it is seen, as before. When `DNS via VPN` ends and the state shown again is `DNS Secured`, nothing is said; when it is `DNS Not Secured` or `DNS Partly Secured`, that state is said once, because the icon changes to it. Nothing is said for what is found at the first observation after the app starts, for a tunnel that brings neither DNS servers nor rules, or while nothing changes.

(Amended 2026-12-10 by the owner, the same day.) The person is told whenever the connection that is asked first changes, in either direction. When `DNS via VPN` ends, a notification is raised whatever state follows: its title is the name of that state, and its text says that the VPN disconnected (or, when it is still connected, that it is no longer preferred), which of the person's connections comes first again with who answers there, and how that connection is set when it is not secured. This replaces the two sentences above about the end of `DNS via VPN`. A VPN that stops being asked for some names still raises nothing. So that a tunnel that reconnects again and again does not repeat the same pair, at most two notifications about who is asked first are raised within ten minutes; further ones are held back, and when the ten minutes are over Windows is read again and what is then true is said if it differs from what the person was last told.

## 14B. DNS configuration drift and change attribution

DNS Guardian must detect when the effective Windows DNS client configuration changes after a previously observed or verified state. This is a core product capability.

### Required V1 behavior

When a DNS configuration change is observed, DNS Guardian must:

1. Capture the newly observed DNS configuration.
2. Compare it with the previous observed configuration.
3. Record a concise local configuration-change event.
4. Reevaluate the current protection state.
5. Update the tray/UI accordingly.
6. Notify the user when the change materially reduces DNS protection.
7. Never automatically undo an externally initiated DNS change solely because drift was detected.

Configuration events may record:

- timestamp;
- stable adapter identity;
- previous resolver configuration;
- new resolver configuration;
- previous/new encryption state;
- reevaluation trigger;
- whether DNS Guardian itself initiated the mutation;
- attribution evidence and confidence when available.

Configuration history is not DNS query history. Never store domains queried or browsing history.

### Change attribution

DNS Guardian must never claim that a specific process changed DNS unless reliable evidence supports that conclusion.

Attribution states should be explicit and conservative:

- **DNS Guardian** - confirmed because the change was made by a DNS Guardian transaction.
- **System/network context** - evidence supports association with a network, DHCP, VPN, policy, or similar system transition without proving a specific process.
- **Process identified** - use only if a supported Windows mechanism provides sufficiently reliable process attribution.
- **Unknown** - DNS changed but reliable attribution is unavailable. This is a normal and acceptable state.

Do not infer attribution merely because a process was running at the same time. Correlation is not attribution.

### Attribution feasibility requirement

Milestone 0 must investigate current Windows-supported mechanisms for DNS-configuration-change observation and process attribution, including their permission, performance, privacy, packaging, and Microsoft Store implications.

Do not install, configure, or depend upon a system-wide auditing product solely to obtain attribution unless a later explicit product/security decision approves it.

V1 must ship with DNS drift detection even if reliable process attribution is not feasible.

## 15. Adapter policy

Default management candidates are active physical Wi-Fi and Ethernet adapters.

Treat VPN, Hyper-V, WSL, loopback, Bluetooth, tunnel, disabled, and clearly virtual adapters conservatively.

Do not identify adapters solely by display name. Provide diagnostic reasons for inclusion/exclusion.

## 16. Corporate and managed Windows safety

Before applying public DNS, assess whether organization-managed DNS may be required.

Investigate signals including AD domain membership, Entra join state, hybrid join state, enterprise suffixes, organization-provided DNS, VPN DNS, NRPT, and policy-managed networking.

No single ambiguous signal should be treated as definitive.

If organization-managed DNS appears likely, do not automatically replace it. Explain the risk and leave configuration unchanged.

Split DNS and enterprise DNS rewriting are outside V1.

## 17. VPN awareness

Do not assume DNS Guardian owns DNS while a VPN is active.

Reevaluate state, identify potentially VPN-managed DNS, avoid automatic repair, and never call a different resolver malicious merely because it is unexpected.

(Revised 2026-12-09 by the owner.) A VPN or virtual network with its own DNS servers is shown apart from the person's own connections, with where it comes from as far as Windows reports it, and with its own assessment. It does not lower the state (section 4). Where Windows holds no encryption setting for its DNS servers the app says exactly that, "no encryption set in Windows", and not "not encrypted": the tunnel may encrypt those lookups itself. Where the tunnel comes from is attribution and follows section 14B: only what a supported Windows mechanism reports about that adapter, never an inference from what is running or from the adapter's name, and "Not identified" otherwise.

## 18. Privilege model

Use two privilege zones.

### Normal WinUI application
Runs unelevated and owns UI, tray interaction, monitoring, evaluation, diagnostics, provider metadata, explanations, preferences, and orchestration.

### Elevated configuration helper
Runs only when a DNS mutation is required (owner's revision, 2026-12-14, decision 149 in `docs/product-decisions.md`: the administrator helper check, added here on 2026-12-08, is taken out of the app; the helper still answers the status question, which changes nothing, and nothing in the app asks it), and exposes only validated operations such as:

- `ApplyApprovedDnsProfile`
- `RestorePreviousDnsConfiguration`
- `ResetToAutomaticDns`

Owner decision, 2026-12-07 (this withdraws the decision of 2026-12-06 that let the helper apply a provider the user added): the helper sets only the profiles compiled into it. No request to the helper can carry a server address.

No arbitrary shell, PowerShell, executable, registry, or command interface.

Terminate after the privileged operation unless future security review compellingly justifies a persistent component.

## 19. UAC

Request elevation only when Windows configuration actually needs modification.

Reading state, monitoring, viewing diagnostics, explanations, and ordinary verification should not trigger elevation when the platform allows them unelevated.

Explain why elevation is needed before Windows displays the UAC prompt.

## 20. Snapshot and restoration

Before mutation, capture enough state to restore the previous DNS configuration, including stable adapter identity, interface metadata, DNS source, IPv4/IPv6 resolvers, relevant encryption state, timestamp, and app version.

Do not rely on interface index as a stable identity.

`Restore previous DNS configuration` and `Use automatic DNS` are separate operations.

(Revised 2026-12-10 by the owner, request 16; belongs to sections 4 and 14A.) The strip on Home is drawn as rows. "This PC" is gone: each row starts with the connection it belongs to, the Ethernet or Wi-Fi icon and its name, or the VPN icon and the device as Windows names it (the adapter's name when Windows does not identify the device, and added in quotation marks when two rows would read the same); the caption under the state names a VPN the same way. Nothing is drawn in a circle except a row's number. The mark at the end of a row is the app's own DNS lock, earned by how the lookup arrives, for any provider: the `DNS Secured` lock when it arrives encrypted, the `DNS Partly Secured` lock when Windows may fall back, the `DNS Not Secured` lock when it arrives as plain DNS; inside a VPN, or behind a rule, a plate with the letters DNS, and when not known the same plate as a dashed outline. A row's end can therefore be the closed lock while the state at the top is `DNS Not Secured`, with Quad9 only on the router: the state is how lookups leave this PC, and the eye on the first stretch and the explainer say why. A number names a row for the explainer (revised 2026-12-27 by the owner; it said "the order where Microsoft's stated order supports one"): every connection with DNS servers is numbered 1, 2, 3 by its lowest interface metric, which Windows prefers, and Windows may ask the rows behind 1 at the same time (revised again 2026-12-27, decision 183: it was only a VPN Windows prefers that was 1 and the person's own connection 2); the numbering stops at the first metric two connections share, which carry none; a rule for every name is 1, as is a VPN such a rule sends every name to, and the rows beside them carry none; a single path has none. On Details each connection's card has a row `Preference` with its place, its metric and the one before it, or why it has no number; Home shows no metric. One short explainer is centered at the bottom of the card. Home shows only where ordinary lookups go: a VPN or virtual network asked only for some names has no row on Home and stays on Details, and the notification "A VPN is now asked for some names" is removed, which replaces that part of the revision for request 10. The facts shown and where they come from do not change, with one addition: for a VPN's or virtual network's adapter the app reads which driver Windows reports for its device, and draws the tunnel's stretch in the color of an encrypted stretch only when that is WireGuard's own kernel driver, which cannot carry anything unencrypted. Any other VPN or virtual network stays neutral; nothing is decided by a name; and the reading informs the drawing only.

(Revised 2026-12-13 by the owner; belongs to sections 4, 14A and 23.) On every row of the person's own connections (Wi-Fi, Ethernet, cellular) the path has the same three parts, whatever the state: the connection, the first stop on the network, and the DNS service, with a mark on each of the two stretches. The first stop is "Your router" when a DNS server of the connection is its default gateway; "A DNS server on your network" when a DNS server is at a local-network address that is not the gateway; and, when no DNS server is on the local network and lookups go straight to a provider, "Your router" when the gateway is at a private or link-local address and "This network" otherwise (no gateway, or one in a provider's range such as 100.64.0.0/10). Where lookups go straight to a provider, both stretches carry the mark of Windows' setting, which covers the whole way; where a DNS server on the network answers, the second stretch comes from Quad9's test or from what the service names itself, and is otherwise "not known", as before. The mark at the end of a row and the mark at the top keep their rules. A VPN's row and a rule's row keep their shape: no middle stop. The hover text and the spoken description say what the stop does: it passes these lookups on and cannot read them, passes them on and can read them, or answers them and passes them on. For this the app reads each connection's default gateway address from Windows, the gateway only; it is shown on Details ("IPv4 default gateway", "IPv6 default gateway") and not stored. This revises the sentence of 2026-12-10 that a stop is drawn only where lookups are handed over.

(Revised 2026-12-10 by the owner; belongs to section 10.) The window is 640 units wide multiplied by Windows' Text size factor (so that Home's lines break in the same places at every Text size) and as tall as Home's content, at every display scale, within the smallest size and the work area less the usual margin; it is fitted when shown and when Home's content changes height. The window is never made smaller than Home's fitted size, on any page (revised 2026-12-22, decision 181); a size the person sets by hand is kept until the app exits and is made larger only where Home needs more room, a maximized window is left alone, and the other pages never resize the window.

(Revised 2026-12-10 by the owner; belongs to sections 4 and 10.) The mark of `DNS via VPN` and `DNS via Rule` is a square tile with the letters DNS cut out of it, in the app's neutral colors (white on a dark taskbar or theme, near-black on a light one), in place of the Virtual Network symbol: on Home, in the notification area, in notifications and on the line. The same square ends a row of the strip where the app cannot see. It has no lock shape, because the app judges nothing in these states. The top mark is the state's mark and follows the weakest stretch of the first row; it is not a copy of the row's end mark.

(Revised 2026-12-10 by the owner, on accepting request 16; belongs to section 14B.) The configuration history gets an entry when a VPN or virtual network starts or stops being asked for some names by name-resolution rules. The entry holds the adapter's identity and name and the number of names, never a name and no DNS server address, and no notification is raised for it.

(Revised 2026-12-11 by the owner, request 17, "Home reviewed"; belongs to sections 4, 10 and 16.) Home is read in one order. The header is the state, one sentence, and two lines of small text (owner, 2026-12-11, later the same day: kept apart, not one line): "Checked today at {time}" with `Check again`, and under it the latest change in short form with the link `History`. The action and its reason stand together in one card: a title, the tag `Recommended`, the reason, and the button. In `DNS Not Secured` and `DNS Partly Secured` that card is directly under the header and its button is the filled one, unless the change is confirmed first, when there is no tag and the button is an ordinary one. In `DNS via VPN` and `DNS via Rule` it comes after the strip, never with the tag. Without Internet access the same card carries `Use automatic DNS` when DNS servers are set by hand. Under `DNS Not Secured` the sentence gains a second one that says what follows: who can see which websites are looked up (the wording by case is in `docs/ux-brief.md`, section 6, decision 64). Under `DNS Secured` the sentence is "Lookups go to {provider}, encrypted." The card about a VPN, a work account or DNS rules is no longer shown on Home; the dialog after `Use Quad9` carries that warning as before, and the card about an organization stays. The strip's sentence is not shown where it would only repeat the header, and is one short line behind a router. (Since 2026-12-14, by the owner, decision 151 in `docs/product-decisions.md`: the button `Use automatic DNS` reads `Use Windows Defaults` wherever this document names it, and its row on the page reads `Windows default`.) `Change DNS` is renamed `DNS setting` (and `DNS options` on 2026-12-14 by the owner, decision 150 in `docs/product-decisions.md`: the card on Home then carries the owner's sentence and no longer says what is in use): its card on Home says what is in use, and its page lists the choices as a flat list, marks the one in use, shows saved previous settings as a row with `Restore`, and links to Windows Settings for another provider. Nothing about when or how DNS is changed, what is read, or what is stored is changed by this; every confirmation, the Windows prompt, the rollback and "no filled button on a downgrade" are as before.

(Revised 2026-12-14 by the owner, decision 171 in `docs/product-decisions.md`; belongs to sections 4, 10 and 16.) Home is one card. The state's mark stands centered above the state and its sentence; under them stand the path, then the action with its reason in one line, then "Checked today at {time}" with `Check again` and the latest change with `History`. The action has no title, no tag `Recommended` and no accent border: the filled button is the recommendation, and it is an ordinary button where the change is confirmed first and in `DNS via VPN` and `DNS via Rule`. It is under the path in every state. Under the card one line of links, `DNS options` and `Preferences`, replaces their cards; `About` is a card on `Preferences`. After a kept change Home shows one line, "Quad9 is set on {connection}.", with `Restore previous settings`; the rest of what the card said is a paragraph on Details until the line is closed. A result that needs attention keeps its card. Home does not use the words DHCP, non-blocking, protective service or DNS over HTTPS; Details and Technical details keep the exact terms. Nothing about when or how DNS is changed, what is read, what is stored or what is sent is changed by this.

(Revised 2026-12-10 by the owner, request 14; belongs to section 14B.) For a configuration change DNS Guardian did not make, the history, the "Last change" line and the notification say how the change came about as far as the connection's recorded settings before and after show it: changed by the network; switched to automatic, set, or changed on this PC, outside DNS Guardian; only the encryption setting changed; first seen; or that how it changed is not known; and that it happened while DNS Guardian was not running, when it was found at the first reading after a start. This replaces "origin unknown". The attribution rule is unchanged: no program is ever named or guessed, nothing is inferred from what happened at the same time, and nothing new is read to find out more.

(Added 2026-12-11 by the owner; belongs to sections 16 and 17.) A name-resolution rule that Windows stores under the label it gives rules it makes for its own use (a name that starts with `DNS_RESILIENCY_`), for particular names, has its own description on Details and is not a sign of a VPN or an organization: by itself it does not take `Recommended` from the card on Home and does not make `Use Quad9` ask first. The label is what is seen, not proof of who made the rule, and the app says so: "Set by: Not identified". Every other rule set on this PC, any rule for every name, and any rule set by policy count as before (`docs/security-model.md`, "Organization and VPN signals").

(Added 2026-12-11 by the owner, later the same day; belongs to section 14B.) The configuration history gets an entry when a name-resolution rule for particular names appears or goes, if the rule's DNS servers are not reached through a VPN or virtual network. The entry holds every name of the rule and its DNS servers, and where Windows kept it (by policy, on this PC, or on this PC under Windows' own label); the opened row lists every rule in full. Nothing is cut to save room; only a bound far above what a PC is expected to hold keeps the file readable, and an entry says so when it is reached. A rule that is still there and only changed which adapter reaches its servers neither appeared nor is gone. No notification is raised for the entry, the state does not follow from it, nothing is repaired, and who made the rule is never said. Rules that lead to a VPN or virtual network keep their entry with a count and no name. The rules found at the first comparison are where the history starts.

## 21. DNS-specific verification

After Windows connectivity is established, evaluate DNS security separately.

Verification should cover, where reliable:

- expected resolver addresses;
- expected encryption state;
- unexpected resolver configuration;
- IPv4/IPv6 policy requirements;
- provider-specific documented verification.

`Configured` is not synonymous with `Verified`.

(Added 2026-12-10 by the owner, request 11.) One provider-specific documented verification is built: Quad9's protocol test. Windows is asked to look up the text record of `proto.on.quad9.net`, through its normal resolver with the cache bypassed; only Quad9 answers it, with how the lookup reached Quad9. It is made once after a change to Quad9 was kept, as a second lookup that takes no part in the rule that keeps a change or puts it back, and whenever the person presses `Test` on the card "Ask Quad9" on Details; never on a timer, at a network change, at the start of the app or by `Check again`. When a test started with the button is not answered by Quad9, one lookup of Akamai's documented name `whoami.ds.akahelp.net` and one reverse lookup say which DNS service answered; of Akamai's answer only the DNS service's address is read, and the parts about the person's own network are discarded unread. A provider is named from a reverse name only on documented evidence. The test is information beside the state: it never decides the state and never leads to a change. These are network contacts beyond the one of decision 72, and every place that lists the app's network contacts says so.

(Revised 2026-12-10 by the owner, request 15.) The lookup of Akamai's name and the reverse lookup after it are removed: no third party is contacted. In their place, when Quad9 did not answer and the first stop is on the local network, the DNS service behind it is asked to name itself: an SVCB lookup of `_dns.resolver.arpa` (RFC 9462), made by Windows through its normal resolver like the others. The host names of the answers are matched against the built-in list of providers, which is extended and holds each provider's encrypted-DNS host names, every entry read from its operator's own page (`docs/dns-providers.md`). The app says the service "names itself", never that it "is" so. No answer is ordinary, because a forwarder is told not to pass the question on, and is never shown as a fault. It may run with the test made by itself.

(Revised 2026-12-10 by the owner, request 13, part A.) Quad9's test is also made by itself: after the debounced reevaluation that follows a network or DNS change, when what the app observed has changed; when `Check again` is chosen; and at the first reading after the app starts. Never on a timer. Only while Windows reports normal Internet access, so not without Internet access and not on a network that still needs sign-in. At most once in ten seconds by itself; a change within those seconds is tested once, when they are over. Only while the app's window is open: a test that falls due while it is not is made when the window is opened. (Both revised 2026-12-13 by the owner, decision 145 in `docs/product-decisions.md`: once a minute, and also with the window closed, until then.) Until a test for the settings as they are has answered, Home shows the end of the path as being checked, not as not known. By itself it is Quad9's test and, under its condition, the question that makes the DNS service name itself (request 15); nothing that involves a third party. It raises no notification, writes nothing to the history, and does not decide the state. A result belongs to the observation it was made for and is no longer shown as current when the observation changes. This is not a connectivity check: Windows alone says whether there is Internet access, and the test is not made without it.

(Revised 2026-12-09 by the owner.) The verification that decides the state covers the person's own connections (section 4). A VPN or virtual network's DNS servers are checked the same way, and the result is reported for that adapter only.

(Revised 2026-12-11 by the owner, request 17, part F.) The card on Details is named "Checked with Quad9" and has no `Test` button: `Check again` makes the same test, under the same limits. The paragraph of request 11 above that names the button is replaced in that respect; the test is still made by itself and after a change to Quad9 was kept.

## 22. Browser DNS awareness

Investigate reliable local detection of browsers or applications bypassing Windows DNS. Do not manipulate browser settings or install extensions in V1.

(Added 2026-12-11 by the owner, request 17, parts F and H.) The app cannot see what a browser does with DNS, and it does not look. When the app's own test says Quad9 answered, a link, "See Quad9's own check page", opens `https://on.quad9.net/` in the person's browser: on Details (since decision 171 no longer on the result after `Use Quad9`). The page reports what that browser uses. The app hands the fixed address to the Windows launcher and makes no request itself; Quad9's web server then sees that browser's request. The text beside the link names the app Windows opens web addresses with, read through Windows' documented default-app lookup and never kept; it carries a caution for that browser (Firefox and Brave have their own, because Quad9's page names them) and says what a "No" on that page means. A second link on Details, "Try another browser", opens the same address through Windows' own Open with chooser. Never, for this: reading any file in a browser's profile or installation, reading a browser's settings or policies, listing installed browsers, or starting a browser by the path of its program.

## 23. Privacy

V1 requirements:

- no account;
- no ads;
- no behavioral tracking;
- no DNS query collection;
- no browsing-history collection;
- no domain logging;
- no third-party analytics SDK;
- no AppThrive cloud dependency for normal operation;
- no AppThrive connectivity probe.

Logs may record configuration/application events necessary for support, but not domains visited or DNS queries made by the user.

## 24. Telemetry

No application telemetry. (Owner's revision, 2026-12-08: "Default:" is removed; there is no telemetry and no switch for it.)

Any future crash reporting or optional diagnostics require a separate privacy review and explicit design decision.

## 25. Local data

Store only settings, selected profile, adapter preferences, rollback snapshots, required application state, and non-sensitive diagnostics.

Prefer understandable application data formats over registry-heavy configuration when practical.

## 26. Startup behavior

Start-with-Windows is optional. On startup, observe and evaluate first. Do not mutate DNS merely because the app launched.

Owner's revision, 2026-12-08 (replaces the decision of 2026-12-06): there is no choice to undo DNS settings when the app is closed, and nothing is offered at start or asked at exit. Settings applied through DNS Guardian are Windows settings: they stay when the app is closed or uninstalled. Exit from the notification-area menu exits. The app may offer once, as a card on Home, to turn on Start-with-Windows; that only starts the observer.

Owner's revision, 2026-12-14 (replaces the offer above): Start-with-Windows is on by default. The app turns it on once, at its first start, and makes no offer on Home. It stays optional: the person turns it off in Preferences or in Windows, and the app never turns it on again. It still only starts the observer.

## 27. Microsoft Store goal

Microsoft Store distribution is a first-class goal.

Target MSIX packaging. Declare only capabilities actually required. Validate Store/package feasibility early, including WinUI 3 packaging, tray lifecycle, startup, elevation helper architecture, clean uninstall, and restoration behavior.

Do not defer Store feasibility testing until release.

## 28. GitHub distribution

GitHub must contain complete source, tagged releases, release notes, build instructions, security policy, contributor guidance, architecture documentation, and reproducible-build guidance where achievable.

Packaging may differ from Store distribution, but core application behavior must not fork.

## 29. Open-source and code quality requirements

The repository must remain understandable without AI.

Optimize for readability, correctness, security, testability, maintainability, then performance.

Use descriptive names. Avoid unexplained abbreviations, clever control flow, speculative frameworks, reflection, dynamic execution, and generic privileged command systems.

Comments explain why, security boundaries, Windows behavior, and non-obvious decisions. They do not narrate syntax.

Public APIs and security-sensitive interfaces receive useful XML documentation.

## 30. Proposed solution

- `DnsGuardian.App` - WinUI 3 UI, tray, lifecycle, presentation
- `DnsGuardian.Core` - provider models, state evaluation, explanations, adapter policy, snapshots, transaction orchestration
- `DnsGuardian.Windows` - Windows connectivity integration, adapter discovery, DNS inspection, DoH inspection, network events, managed-environment signals
- `DnsGuardian.ElevatedHelper` - validated privileged mutation and restore operations
- `DnsGuardian.Core.Tests`
- `DnsGuardian.Windows.Tests`

Privilege separation is mandatory even if project boundaries evolve.

## 31. Test philosophy

Tests should read like documentation. Examples:

- `WindowsInternetAccessAndSecureDns_IsDnsSecured`
- `WindowsInternetAccessAndPlaintextDns_IsDnsNotSecured`
- `WindowsNoInternet_IsNoInternetRegardlessOfDnsConfiguration`
- `FailedDnsChange_RestoresPreviousDnsConfiguration`
- `MissingBaselineInternet_PreventsAutomaticDnsChange`
- `VpnManagedAdapter_IsNotAutomaticallyModified`
- `CorporateDnsConfiguration_IsNotAutomaticallyReplaced`

## 32. Required scenarios

Test Ethernet, Wi-Fi, simultaneous adapters, Wi-Fi switching, sleep/resume, DHCP/static DNS, IPv4-only, working/broken IPv6, VPN transitions, Hyper-V, WSL, captive portals, unavailable resolvers, DoH failure, encryption fallback policies, UAC rejection, helper failure, crash/reboot, upgrade/uninstall, domain-joined, Entra-managed, and policy-managed environments where test infrastructure permits.

## 33. Accessibility and design

Use a native Windows 11/Fluent feel. Support keyboard use, screen readers, accessible status names, scalable UI, adequate contrast, and light/dark themes.

Keep the product calm. Avoid dashboards, vanity metrics, security theater, gamification, and repetitive notifications.

## 34. Notifications

Notify only for material state changes or requested operations. No marketing or donation notifications.

## 35. Donation model

All consumer privacy/security functionality remains free. Provide an unobtrusive `Support this project` action, potentially linked to GitHub Sponsors and the project site.

Donation status must not affect functionality, privacy, resolver support, security, or updates.

## 36. Future commercial opportunity

Enterprise deployment assistance, Intune integration, managed policy, fleet reporting, organization-specific DNS configuration, SLA support, and custom engineering are future possibilities, not consumer MVP requirements.

## 37. Competitive differentiation

DNS Guardian is not trying to become Cloudflare WARP, NextDNS, Control D, AdGuard, YogaDNS, dnscrypt-proxy, or a self-hosted DNS server.

Its differentiated role is independent visibility into Windows DNS privacy plus safe configuration of native Windows DNS capabilities.

## 38. Documentation requirements

Maintain:

- `README.md`
- `START-HERE.md`
- `AUTONOMOUS-DEVELOPMENT.md`
- `.github/copilot-instructions.md`
- `docs/owner-acceptance-testing.md`
- `LICENSE`
- `SECURITY.md`
- `CONTRIBUTING.md`
- `CODE_OF_CONDUCT.md`
- `AGENTS.md`
- `CHANGELOG.md`
- `docs/architecture.md`
- `docs/security-model.md`
- `docs/dns-behavior.md`
- `docs/provider-profiles.md`
- `docs/windows-dns.md`
- `docs/privacy.md`
- `docs/building.md`
- `docs/testing.md`
- `docs/store-release.md`
- `docs/troubleshooting.md`
- `docs/product-decisions.md`

## 39. Implementation milestones

### M0 - platform feasibility
Validate .NET 11 + WinUI 3, Windows App SDK, tray lifecycle, MSIX, Store path, startup, native connectivity monitoring, read-only DNS discovery, narrowly scoped elevation, IPC with helper, install/uninstall. Produce a feasibility report before product implementation.

### M1 - read-only DNS Guardian
Implement tray/UI, `WindowsConnectivityMonitor`, adapter/DNS discovery, IPv4/IPv6 and DoH state, and diagnostics. No DNS mutation.

### M2 - state evaluation
Implement the consumer states and detailed diagnostic model.

### M3 - explanation engine
Implement deterministic local `Explain my DNS`.

### M4 - provider profiles
Implement profile architecture and Quad9 Secure.

### M5 - transactional safe configuration
Implement baseline check, snapshot, elevation, approved profile application, post-change Windows connectivity observation, DNS verification, automatic rollback, and rollback verification.

### M6 - monitoring
Implement event-driven connectivity/network reevaluation and useful notifications. No automatic DNS repair.

### M7 - corporate/VPN safety
Implement conservative signals and warnings.

### M8 - additional providers
Add only after architecture and verification are stable. (Owner, 2026-12-07: none are added beyond Quad9 without malware blocking; see section 12.)

### M9 - release hardening
Accessibility, privacy review, threat model, security review, packaging, upgrades, uninstall/recovery, documentation, GitHub release process, Store submission preparation.

## 40. MVP exit criteria

A normal Windows 11 user can:

1. install DNS Guardian;
2. immediately see one of four understandable states;
3. understand which resolver Windows is configured to use;
4. understand whether DNS is set to be encrypted (owner's revision, 2026-12-08: replaces "meets the selected privacy/security policy"; there is no selectable policy);
5. see why a state is not secured;
6. safely select an approved provider;
7. approve elevation only when required;
8. have a pre-change DNS snapshot created;
9. have connectivity reevaluated using native Windows state after the change;
10. have a failed change automatically rolled back when the pre-change state had Internet access;
11. restore previous DNS settings manually;
12. survive normal network changes without constant rewriting;
13. uninstall without leaving unexplained broken networking.

A technical reviewer must be able to audit every security-sensitive step in the source repository.
