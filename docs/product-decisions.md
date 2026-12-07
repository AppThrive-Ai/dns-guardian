# Product Decisions

These decisions are normative unless the PRD is explicitly revised.

1. Windows 11 consumer utility; C#, .NET 11, WinUI 3, Windows App SDK.
2. Microsoft Store/MSIX and GitHub are first-class distribution goals.
3. The consumer app is free/open source and donation/sponsorship supported.
4. Quad9 Secure is the recommended initial provider, not the product identity.
5. Exactly three top-level states: DNS Secured, DNS Not Secured, No Internet. (Superseded by decision 25.)
6. Windows owns Internet/connectivity determination; DNS Guardian does not reinvent it.
7. DNS Guardian independently evaluates DNS configuration and encryption.
8. Windows network changes trigger debounced DNS-security reevaluation.
9. Notify only on material effective-state changes; suppress duplicate notifications.
10. A network-change event never authorizes DNS mutation.
11. Captive portals and guest Wi-Fi are first-class safety scenarios.
12. Do not fight captive networks, VPNs, or organization-managed DNS.
13. DNS changes are explicit transactions with baseline, snapshot, apply, observe, verify, commit/rollback.
14. No local DNS proxy, VPN, network interception driver, DNS query logging, account, ads, or default telemetry.
15. Elevated code is short-lived, narrow, validated, and incapable of arbitrary command execution.
16. Source must be human-readable and auditable without AI.

17. DNS configuration drift detection is a core V1 capability.
18. Maintain bounded local DNS configuration-change history, never DNS query/domain history.
19. DNS drift triggers reevaluation and notification when protection materially degrades; it does not authorize automatic repair.
20. Process attribution is evidence-based and may legitimately be Unknown. Correlation must never be presented as definite attribution.
21. Milestone 0 must research native/supported Windows attribution feasibility and its Store, permission, privacy, and performance implications.
22. Elevation is requested only when the user starts a DNS change, never at install or startup.
23. Keep on-demand elevation through the in-package helper for the Store edition, and ask Microsoft to confirm its acceptability before Store submission (decided 2026-12-05; options in `docs/feasibility-report.md`).
24. The elevated helper treats every request as hostile: profiles are named by identifier, and rollback snapshots are captured and kept by the helper (see `docs/security-model.md`).
25. (Owner, 2026-12-05) Four top-level states, replacing decision 5: DNS Secured (green), DNS Partly Secured (yellow), DNS Not Secured (red), No Internet (gray).
26. (Owner, 2026-12-05) DNS Partly Secured is shown when lookups are set up to be encrypted but Windows may fall back to unencrypted DNS. It is presented as potentially unsafe because the fallback is not private.
27. (Owner, 2026-12-05) The app states whether DNS is secured and, where it can tell, by whom. It does not speak to the user about policies.
28. (Owner, 2026-12-05) Encrypted DNS with no unencrypted fallback is DNS Secured whoever provides it. The provider is named when recognized; otherwise it is described as not recognized, with its address, and never as unsafe.
29. (Owner, 2026-12-05) Quad9 is the only provider offered by default. The user can add another secure DNS provider themselves.
30. `DNS Secured` means verified configuration. Windows cannot report how an individual lookup travelled.
31. The state is DNS Secured only when the evaluation raised no finding at all, and anything inconclusive allows at best DNS Not Secured.
32. (Owner, 2026-12-06; superseded the same day by decision 39) The elevated helper applies Quad9 only. A provider the user added is recognized and named, and the user sets it in Windows Settings themselves.
33. A DNS change is kept only when Windows reports normal Internet access after the connection has been watched for at least 8 seconds. If Windows has not reported Internet access by 30 seconds, the previous settings are put back.
34. A profile is applied only while Windows reports normal Internet access. `Use automatic DNS` is allowed without it, because it is the way out on a network whose sign-in page will not open. It is confirmed in the app first because it lowers protection.
35. `Restore previous settings` is a single step without a connectivity watch. The app reports what Windows shows afterwards.
36. If a change is kept but Windows does not then report the provider with encryption, that is reported plainly and the change is not rolled back. Rollback is for lost connectivity.
37. DNS settings applied through DNS Guardian are Windows settings and stay in place after the app is closed or uninstalled. This is the default; decision 41 lets the user choose to be asked instead.
38. The saved "previous settings" hold, per adapter, only the settings from before the most recent change. They are kept by the elevated helper in a folder only administrators can change.
39. (Owner, 2026-12-06, replacing decision 32) DNS Guardian can set a provider the user added. Each one has its own `Use <name>` button under `Change DNS`. The first time its servers are used on a PC, the elevated helper shows them in its own window and an administrator must confirm them there. After that the same servers are set without the question.
40. The confirmation belongs to the servers and the DNS-over-HTTPS address, not to the name. Changing any address asks again. The confirmed list is kept by the elevated helper in a folder only administrators can change.
41. (Owner, 2026-12-06) A checkbox, `Keep my DNS settings when DNS Guardian is closed`, is on by default. On: settings stay in place and the app never asks. Off: on exit the app asks whether to go back to automatic DNS, and on the next start it offers to set the last provider again.
42. (Owner, 2026-12-06) These are offers, never automatic changes. Each accepted offer is an ordinary change with a Windows approval prompt. Nothing changes if the app crashes, is ended by Windows, or the PC shuts down. A permanently running administrator service that would avoid the prompts was declined.
43. The provider is offered again at start only while Windows reports normal Internet access, and only until the user closes the offer. Using `Restore previous settings` or `Use automatic DNS` by button makes the app forget the last provider, so it is not offered again.
44. (Engineering, Milestone 6; the owner can overrule) Notifications are shown through the tray icon (`Shell_NotifyIcon`), not as Windows App SDK app notifications. It needs no COM activation registration in the package, and selecting a notification can only open the app. To be revisited in Milestone 9.
45. (Engineering, Milestone 6; the owner can overrule) A notification is also shown when DNS stays secured but something other than DNS Guardian changed the settings and a different provider now answers.
46. (Engineering, Milestone 6; the owner can overrule) The first evaluation DNS Guardian ever makes on a PC is not announced, whatever the state. A state seen for the first time is not a change.
47. (Engineering, Milestone 6; the owner can overrule) A change DNS Guardian made at the user's request is recorded in the history and not announced.
48. (Engineering, Milestone 6; the owner can overrule) The settings last seen and the change history are kept between runs, so a change made while the app was closed is noticed, recorded and announced at the next start.
49. (Engineering, Milestone 6; the owner can overrule) Attribution has three answers only: DNS Guardian, the network, or unknown. No program is ever named.
50. (Engineering, Milestone 6; the owner can overrule) Notifications are on by default. `Notify me when DNS protection changes` under `Settings` turns them off; the tray icon and the window still show every change.
51. (Engineering, Milestone 7; the owner can overrule) On a PC that an organization likely runs, `Use Quad9` and `Use <name>` show a warning with `Cancel` as the default button, not a hard block. PRD section 16 forbids replacing organization DNS automatically; an explicit, informed choice by the user is still allowed, and still needs the Windows approval prompt.
52. (Engineering, Milestone 7; the owner can overrule) A domain join, an Entra device join, device management enrollment, and DNS settings made by policy each make an organization "likely". A VPN or virtual adapter with its own DNS, an added work or school account, and locally set name-resolution rules are only ever "possible", however many are present, because personal PCs show them too.
53. (Engineering, Milestone 7; the owner can overrule) `Restore previous settings` and `Use automatic DNS` are never questioned on these grounds. They move DNS back toward what the network supplies.
54. (Engineering, Milestone 7; the owner can overrule) DNS suffixes and DNS servers at private addresses are not treated as signs of an organization. Home routers hand out both.
55. (Engineering, Milestone 7; the owner can overrule) The names of the domain, tenant and account are not read into anything that is kept or shown. The assessment needs only yes, no, or a count.
56. (Owner decision, 2026-12-06) Milestone 8 adds no built-in providers. Quad9 stays the only provider DNS Guardian offers. Cloudflare and Google, although Windows knows their DNS-over-HTTPS servers, are not offered alongside it, because listing them would present them as equivalent to Quad9 when their handling of query data differs. A user can still add any provider by hand. The app keeps naming other providers when it finds them in use, without recommending them.
57. (Owner direction, 2026-12-06) In `Add a provider`, when the user enters a DNS server of a provider Windows already knows (Cloudflare, Google Public DNS), the form fills in the rest. Such a provider can be added only as itself: its own servers, name and DNS-over-HTTPS address.
58. (Engineering, Milestone 8; the owner can overrule) The fill uses a fixed list inside DNS Guardian that matches what Windows ships, not the list Windows holds on the PC, which any program with administrator rights can extend. The app says it does not recommend these providers and points to their own privacy policies; it makes no statement about their logging.
59. (Owner decision, 2026-12-06) Quad9's service without malware blocking is a second built-in choice, `Use Quad9 without malware blocking`, with text that explains the difference from `Use Quad9 (recommended)`. Its name is always `Quad9 (no malware blocking)`, so the app never implies blocking the user does not have. Being built in, it needs the Windows prompt but not the extra confirmation window that a provider the user adds needs. (Engineering wording; the owner can change the text.)
60. (Owner decision, 2026-12-06) `Add a provider` gives no hint of Cloudflare's or Google's name until the user has typed one of their DNS servers or their DNS-over-HTTPS address.
61. (Owner decision, 2026-12-06) DNS Guardian does not switch to other Quad9 addresses or services when the configured servers do not answer. Windows already moves between the four configured servers; the other Quad9 services are either the same network or a different service. The alias address `149.112.112.9` is not recognized as Quad9: Quad9's service-addresses page does not list it.
62. (Owner decision, 2026-12-06) AdGuard's default service is a recognized provider: named when in use and filled in by `Add a provider` when one of its details is typed. It is not offered with a button of its own. Its details are the ones AdGuard publishes; Windows does not carry them, so a connection relying on Windows' own list for its servers is not reported as encrypted.
63. (Engineering, Milestone 9; the owner can overrule) The name of a provider the user adds can hold only plain English letters, digits, spaces and the marks . - ( ) & '. This keeps lookalike and invisible characters out of the elevated confirmation window. The cost: a provider cannot be given a name in another alphabet.
64. (Engineering, Milestone 9; the owner can overrule) A name that contains the name of a provider DNS Guardian names (Quad9, Cloudflare, Google, AdGuard) is accepted only when the DNS-over-HTTPS address is in that provider's own domain, so "Quad9 ECS" on `dns11.quad9.net` is possible and "Quad9 Secure" on other servers is not.
65. (Engineering, Milestone 9) The helper's confirmation window has OK and Cancel, not Yes and No, because the Y key answers a Yes/No window.
66. (Engineering, Milestone 9; the owner can overrule) Dialog buttons are short (`Change anyway`; `Yes, go back`, `No, just exit` and `Don't exit` under the question "Go back to automatic DNS before exiting?") so that they are not cut off with large text. Exit is also offered under `Settings`.
67. (Owner decision, 2026-12-06) `Forget confirmed providers`: the user can make the elevated helper forget which user-added providers were confirmed, so each is asked about again.
68. (Owner decision, 2026-12-06) `Use Quad9 without malware blocking` asks for confirmation in the app first. This guards against choosing it by accident. It is not a security boundary: the helper applies this built-in profile after the Windows prompt alone, as it does automatic DNS.
69. (Owner decision, 2026-12-06) The finding that the helper's confirmation window can be covered by another program's window is not fixed now. It is taken up again once the milestones are done (`docs/releasing.md`, "Before a public release"). Until then the documents say plainly that the window guards against mistakes, not against a program that is deceiving the user.
70. (Owner decision, 2026-12-06) "If I can add a DNS provider, I should be able to remove it later." Removing a provider removes it completely: from the app's list and from the elevated helper's list of confirmed providers. The second part needs a Windows prompt, shown only when the provider was confirmed. If the prompt is declined, the provider is still removed from the list and the app says that its confirmation remains. `Forget confirmed providers` stays, for confirmations left from earlier builds.
71. (Owner decision, 2026-12-06) When the data folder under ProgramData was created by someone else or is not protected, the helper keeps refusing every change, and does not repair or delete the folder itself. The app says so and how an administrator recovers. It says this only when the folder is the cause, because the recovery deletes the saved previous settings.
72. (Owner decision, 2026-12-06; issue 12) After a provider is set, DNS Guardian has Windows make one test lookup of the provider's own name and puts the previous settings back when nothing answers. This changes the earlier statement that the app causes no network contact at all; `docs/privacy.md` now describes the one lookup. Reason: Windows went on reporting Internet access for two minutes with servers that did not answer, and the app showed `DNS Secured`.
73. (Owner decision, 2026-12-06; issue 14) The DNS-over-HTTPS entries Windows keeps per server address after going back to automatic DNS are left in place. They are unused and not shown in Windows Settings. Removing them would need either writing the registry directly, which the helper never does, or setting the servers without encryption for a moment. Documented in `docs/troubleshooting.md`.
