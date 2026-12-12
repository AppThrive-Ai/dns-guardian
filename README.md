# DNS Guardian for Windows

DNS Guardian is an independent, open-source Windows utility that tells users who answers their DNS lookups and whether Windows is set to encrypt them, and changes that setting on request, without inserting itself into their network traffic.

## Product promises

- No account.
- No ads.
- No application telemetry by default.
- No DNS query logging.
- No local DNS proxy.
- No VPN or packet interception driver.
- No AppThrive connectivity endpoint.
- Uses native Windows connectivity state and native Windows DNS capabilities.

## Primary user states

DNS Guardian intentionally exposes only four top-level consumer states:

1. **DNS Secured** - Windows reports Internet access and every DNS server in use is set up for encrypted lookups with no unencrypted fallback. The provider is named when recognized.
2. **DNS Partly Secured** - lookups are set up to be encrypted, but Windows may fall back to unencrypted DNS, which is not private.
3. **DNS Not Secured** - Windows reports Internet access, but some DNS lookups are not set up to be encrypted, or that could not be confirmed.
4. **No Internet** - Windows does not report normal Internet access.

Technical causes remain available in diagnostics without expanding the simple top-level model.

## Technology target

- Windows 11
- C#
- .NET 11
- WinUI 3
- Windows App SDK
- MSIX and Microsoft Store as first-class distribution goals
- GitHub source and releases

See `PRD.md` for the authoritative product requirements.

## Project documents

- `SECURITY.md`: how to report a security problem privately.
- `CONTRIBUTING.md`: how to build, test and propose a change. The license is GPL 3.0 only; contributions from outside are not merged yet, and that file says why.
- `CODE_OF_CONDUCT.md`: how people in the project treat each other.
- `docs/threat-model.md`: what could go wrong, what the code does about it, and what is not yet tested.
- `docs/privacy.md`: what is stored and what never leaves the PC, with the Milestone 9 privacy review.
- `docs/releasing.md`: versions, test packages, upgrading, uninstalling and recovery.
- `docs/store-release.md`: Microsoft Store preparation.

## Roaming and captive Wi-Fi

DNS Guardian is designed not to fight hotel, airport, conference, and guest Wi-Fi. It follows Windows connectivity state, allows captive-portal workflows to complete, and reevaluates DNS security after the network becomes usable. Network changes trigger observation, not automatic DNS rewriting.

## Reactive protection monitoring

DNS Guardian uses Windows network-change notifications to reevaluate protection after a network transition, and checks again when the PC wakes from sleep. If DNS remains secure, it stays quiet. If effective DNS protection changes, it updates the tray state and shows one notification; selecting it opens DNS Guardian. Losing the Internet connection is not announced. Notifications can be turned off under `Settings`. A network-change event never causes DNS to be rewritten automatically.

## DNS change awareness

DNS Guardian notices when the Windows DNS configuration changes, including changes made while it was not running, reevaluates protection, and notifies when DNS is no longer secured. `History` lists the last changes it saw, on this PC only: settings, never DNS queries or browsing domains. A name-resolution rule for particular names that appears or goes is listed with the names it is for and its DNS servers. It reports a change and never undoes one by itself. Windows does not tell apps which program changes DNS settings, so DNS Guardian says a change was its own, came from the network, or is of unknown origin, and never names a program.

## Notifications when Quad9 blocks a name

Off unless you switch it on in Settings and approve a Windows prompt: "Get protection notifications when Quad9 blocks a malware site". While it is on and this PC uses Quad9 with malware blocking, DNS Guardian is told by Windows when a lookup ends in "no such name", asks Quad9 once more whether it blocked that name, and shows a notification when it did. The blocked names are kept in `History`, on this PC only; no other lookup is kept. Switching it off asks for approval again and leaves nothing of it in Windows. While it is on, other programs running as you can read the same lookup events: `docs/privacy.md` says exactly what that means, and `docs/store/permissions.md` lists the permission.

## Organization and VPN awareness

Before it sets a DNS provider, DNS Guardian looks for signs that an organization or a VPN may need this PC's DNS left as it is: a domain or Microsoft Entra ID join, device management, DNS settings made by policy, a work account, name-resolution rules, or an active VPN with its own DNS. When it finds any, it explains the risk and asks you to confirm, with `Cancel` as the default. It never changes DNS by itself and never calls a VPN or its DNS servers unsafe. Going back to previous or automatic settings is never questioned.

## Changing DNS safely

When you choose `Use Quad9`, DNS Guardian asks for administrator approval, saves your current settings, sets Quad9 with encryption required on your active Wi-Fi and Ethernet connections, and watches what Windows reports. If Windows stops reporting Internet access right after the change, it puts your previous settings back by itself. Afterwards you can undo it yourself: `Restore previous settings` is offered after a change DNS Guardian made and kept, until you restore or something else changes the DNS settings of the same connections, and `Use automatic DNS` whenever your connections are not already on automatic DNS. DNS Guardian sets Quad9 and no other provider. If you prefer another, set it in Windows Settings; DNS Guardian still tells you whether your DNS is secured. DNS Guardian never changes DNS unless you choose one of these actions.

Settings you apply are Windows settings. They stay when DNS Guardian is closed or uninstalled.

## License

DNS Guardian is open source under the GNU General Public License, version 3 only. See `LICENSE`.

Copyright (C) 2026 AppThrive.Ai LLC.

The licence covers the code. It gives no rights in the name "DNS Guardian" or in its logo; a changed version that is distributed must use another name and logo.

Components from others that ship with the app are listed, each with its own licence, in `THIRD-PARTY-NOTICES.md`.
