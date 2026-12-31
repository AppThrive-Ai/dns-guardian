# DNS Guardian for Windows

Published by [AppThrive.AI LLC](https://appthrive.ai).

DNS Guardian is an independent, open-source Windows utility that tells users who answers their DNS lookups and whether Windows is set to encrypt them, and changes that setting on request, without inserting itself into their network traffic.

## Install

Download the signed package, `DnsGuardian_<version>_x64.msix`, from the [Releases page](https://github.com/AppThrive-Ai/dns-guardian/releases) and open it. DNS Guardian runs on Windows 11 only (Windows version 10.0.22000.0 or later). The installer says the app "uses all system resources". That is Windows' wording for any desktop app. DNS Guardian runs without administrator rights and asks for approval before changing a DNS setting.

The package is signed by APPTHRIVE.AI LLC through Azure Artifact Signing. To check the file you downloaded, run this in PowerShell in the folder that holds it:

```powershell
Get-AuthenticodeSignature .\DnsGuardian_*_x64.msix |
    Format-List Path, Status, @{ Label = 'Signer'; Expression = { $_.SignerCertificate.Subject } }
```

`Status` must be `Valid`, and `Signer` must be `CN=APPTHRIVE.AI LLC, O=APPTHRIVE.AI LLC, L=Austin, S=Texas, C=US`. Each release also lists the package's SHA-256, in its notes and in a `.sha256` file beside the package; `(Get-FileHash .\DnsGuardian_*_x64.msix).Hash` shows the SHA-256 of the file you downloaded.

If you installed an earlier test package of DNS Guardian, uninstall it first. It has a different publisher, so Windows would keep it installed beside the release instead of replacing it.

To install with winget, run `winget install --id AppThrive.DnsGuardian --exact` in a terminal. DNS Guardian is an independent app with no affiliation with Quad9, the DNS provider it can set for you.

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

DNS Guardian shows one of six top-level states, each named in the window's title. Four say how Windows is set up:

1. **DNS Secured** - Windows reports Internet access and every DNS server in use is set up for encrypted lookups with no unencrypted fallback. The provider is named when recognized.
2. **DNS Partly Secured** - lookups are set up to be encrypted, but Windows may fall back to unencrypted DNS, which is not private.
3. **DNS Not Secured** - Windows reports Internet access, but some DNS lookups are not set up to be encrypted, or that could not be confirmed.
4. **No Internet** - Windows does not report normal Internet access.

Two more say what DNS Guardian cannot judge, and are not verdicts:

5. **DNS via VPN** - Windows prefers a VPN or virtual network's DNS servers for lookups. DNS Guardian cannot see inside it, so it says what Windows holds and nothing more.
6. **DNS via Rule** - a Windows rule sends every lookup to the DNS servers it names, before any connection's own settings. DNS Guardian says what Windows holds and does not say who made the rule.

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

Quad9 on Wi-Fi, set with `Secure my DNS` on Home or `Use Quad9` in `DNS options`, applies to the Wi-Fi network you are connected to, not to every Wi-Fi network on the PC: other networks keep using their own DNS servers, so a hotel or airport network you join later can still show its sign-in page. A Wi-Fi network DNS Guardian has not seen before reads `DNS Not Secured` and you get one notification for it, once per network; the networks are remembered as one-way digests of their saved names, never as names. Wired connections are set as before. A PC that already has Quad9 for every Wi-Fi network keeps it until you change it; `DNS options` says so and offers the move to the connected network as one approved change.

## Reactive protection monitoring

DNS Guardian uses Windows network-change notifications to reevaluate protection after a network transition, and checks again when the PC wakes from sleep. If DNS remains secure, it stays quiet. If effective DNS protection changes, it updates the tray state and shows one notification; selecting it opens DNS Guardian. Losing the Internet connection is not announced. Notifications can be turned off under `Settings`. A network-change event never causes DNS to be rewritten automatically.

## DNS change awareness

DNS Guardian notices when the Windows DNS configuration changes, including changes made while it was not running, reevaluates protection, and notifies when DNS is no longer secured. `History` lists the last changes it saw, on this PC only: settings, never DNS queries or browsing domains. A name-resolution rule for particular names that appears or goes is listed with the names it is for and its DNS servers. It reports a change and never undoes one by itself. Windows does not tell apps which program changes DNS settings, so DNS Guardian says a change was its own, came from the network, or is of unknown origin, and never names a program.

## Organization and VPN awareness

Before it sets a DNS provider, DNS Guardian looks for signs that an organization or a VPN may need this PC's DNS left as it is: a domain or Microsoft Entra ID join, device management, DNS settings made by policy, a work account, name-resolution rules, or an active VPN with its own DNS. When it finds any, it explains the risk and asks you to confirm, with `Cancel` as the default. It never changes DNS by itself and never calls a VPN or its DNS servers unsafe. Going back to previous or automatic settings is never questioned.

## Changing DNS safely

When you choose `Secure my DNS` on Home, or `Use Quad9` in `DNS options`, DNS Guardian asks for administrator approval, saves your current settings, sets Quad9 with encryption required on the Wi-Fi network you are connected to and on your active Ethernet connections, and watches what Windows reports. If Windows stops reporting Internet access right after the change, it puts your previous settings back by itself. Quad9 is set for the Wi-Fi network you are connected to, so `Restore previous settings` and `Use Windows Defaults` act on that network: to undo Quad9 on another Wi-Fi network, connect to it first. Afterwards you can undo it yourself: `Restore previous settings` is offered after a change DNS Guardian made and kept, until you restore or something else changes the DNS settings of the same connections, and `Use Windows Defaults` whenever your connections are not already on automatic DNS. DNS Guardian sets Quad9 and no other provider. If you prefer another, set it in Windows Settings; DNS Guardian still tells you whether your DNS is secured. DNS Guardian never changes DNS unless you choose one of these actions.

Settings you apply are Windows settings. They stay when DNS Guardian is closed or uninstalled.

## License

DNS Guardian is open source under the GNU General Public License, version 3 only. See `LICENSE`.

Copyright (C) 2026 AppThrive.Ai LLC.

The licence covers the code. It gives no rights in the name "DNS Guardian" or in its logo; a changed version that is distributed must use another name and logo.

Components from others that ship with the app are listed, each with its own licence, in `THIRD-PARTY-NOTICES.md`. That file ships in the package with the licence texts in `third-party-licenses`, and the app shows it on the page Third-party licenses, reached from About, with links to where each component is published.
