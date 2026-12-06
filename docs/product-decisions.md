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
