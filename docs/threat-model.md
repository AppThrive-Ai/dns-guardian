# Threat Model

Written in Milestone 9. It gathers what `docs/security-model.md` decides into one list of
what could go wrong, what the code does about it, and what risk is left. Where the two
disagree, `docs/security-model.md` and the code are right and this file is out of date.

## What DNS Guardian protects

| Asset | Why it matters |
|---|---|
| The DNS settings of the PC's Wi-Fi and Ethernet connections | Whoever sets them decides which servers see and answer every lookup. |
| The user's Internet connectivity | A wrong DNS change can cut a PC off, most easily on hotel or guest Wi-Fi. |
| The truth of the state shown | `DNS Secured` must never be shown when lookups are not set up to be encrypted. |
| The saved previous settings | They are what `Restore previous settings` and automatic rollback write back with administrator rights. |
| The list of confirmed providers | An entry means "an administrator agreed to these servers"; it lets a provider be applied without asking again. |
| The meaning of the Windows approval prompt | Approving it must never be able to cause more than one of a few fixed outcomes. |
| The user's privacy | The app must not collect lookups, browsing history, or names of organizations and accounts. |

## Parts and trust boundaries

| Part | Runs as | Trusted with |
|---|---|---|
| The app (`DnsGuardian.App`) | The user, without administrator rights | Reading settings, deciding what to show, asking for a change. Not trusted by the helper. |
| The elevated helper (`DnsGuardian.ElevatedHelper`) | An administrator, after a Windows approval prompt, for one operation, then it exits | Writing DNS settings on adapters it chooses itself, from a small fixed set of sources. |
| The pipe between them | Created by the app for one launch | Carrying one request, one response, and for a change one decision. |
| Per-user files (`preferences.json`, `user-dns-providers.json`, `dns-change-history.json`) | The app's data folder in the user's profile | Display and offers only. Nothing privileged reads them. |
| Administrator-only files (`previous-dns-settings.json`, `confirmed-dns-providers.json`) | `AppThrive DNS Guardian` under the computer-wide program data folder | Written by the helper only, after the folder passes its checks. Readable by users of the PC; the app reads the confirmed list to decide whether a removal needs the helper. A wrong answer there only costs or saves a Windows prompt: the helper decides from its own read. |
| Windows | The system | Connectivity state, the DNS settings API, the approval prompt, package integrity, the isolation of elevated windows. Trusted. |

The boundary that matters is between the app and the helper. The rule from
`docs/security-model.md`: **the helper treats every request as if a hostile program sent
it. The only authorization is the user approving the Windows prompt.**

## Attackers considered

| Attacker | Starts with | Considered |
|---|---|---|
| A. A program running as the same user | Everything the user can do without administrator rights: start programs, edit the user's files, inject into the app | Yes. This is the main case. |
| B. Another user of the same PC | Their own account, no administrator rights | Yes. |
| C. A hostile or broken network | Control of DHCP, the router's DNS, a captive portal, or the path to the Internet | Yes. |
| D. A hostile provider entry | Text the user was persuaded to type or paste into `Add a provider` | Yes. |
| E. A hostile local administrator, or software already running with administrator rights | Full control of the PC | **Out of scope.** They can already change DNS and every file. |
| F. A hostile DNS provider | Being the provider the user chose | Out of scope for the code. The app says what it can and cannot verify about a provider. |

## Threats

### 1. A program running as the user asks the helper for a change (attacker A)

It can start the helper itself, or drive the genuine app.

Mitigations in the code:

- Windows shows its approval prompt for every launch. Nothing elevates at install, at
  startup, or in the background, and there is no service.
- A request names one operation from a closed list (`ElevatedHelperOperation`). Unknown
  operations and unknown fields are rejected. A message is at most 64 KiB.
- No request can carry an adapter, a path, a command, a script, an executable, or the
  contents of a snapshot.
- The helper picks the adapters itself (active hardware Wi-Fi and Ethernet only) and takes
  settings from four places only: the built-in profiles compiled into it, "automatic", the
  snapshot it saved itself, or a provider whose servers an administrator confirmed in the
  helper's own window.
- Every change is saved first, read back, and rolled back unless a valid "keep" arrives in
  time. Silence, a closed pipe, or a malformed message means rollback.

Residual risk:

- If the user approves the prompt, the attacker can cause one of the fixed outcomes. For
  the built-in profiles and "automatic" the worst is Quad9, Quad9 without malware blocking,
  or the network's own DNS.
- For a provider the attacker supplies, the user also sees the helper's confirmation window
  with those servers, with Cancel as the default. An administrator who chooses OK without
  reading sends the PC's lookups to those servers, encrypted, until the setting is changed
  again. The owner accepted this on 2026-12-06 (`docs/security-model.md`, "Residual risk").
- **Added in Milestone 8, noted here:** `quad9-unfiltered` (Quad9 without malware blocking)
  is a built-in profile. Like `quad9-secure` it needs the Windows prompt but no confirmation
  window. So a hostile program whose prompt the user approves can now also switch the PC
  from Quad9 to Quad9 without malware blocking. Lookups stay encrypted and stay with Quad9;
  what is lost is the blocking of malicious sites. The app shows the provider as
  `Quad9 (no malware blocking)`.

### 2. A program running as the user impersonates the app or the helper (attacker A)

Mitigations:

- The helper checks that its caller is the DNS Guardian app executable installed beside it,
  using `QueryFullProcessImageName`. The app accepts a connection only from the helper
  process it started.
- The helper connects with anonymous impersonation, so the app can never act with the
  helper's identity.

Residual risk: the caller check is defence in depth, not a boundary. A program running as
the same user can inject code into the genuine app or falsify what the helper reads. That
is why threat 1 assumes a hostile caller.

### 3. Code is loaded into the helper (attackers A and B)

Mitigations:

- The helper that ships is compiled to native code. There is no .NET runtime for
  startup-hook or profiler environment variables to act on. A helper running on the .NET
  runtime detects that and refuses every DNS-changing operation.
- The helper refuses to change DNS unless its own folder is a real folder, owned by
  administrators or Windows, that nobody else can change.
- The package declares content integrity enforcement (`uap10:PackageIntegrity`).

Residual risk and not yet tested:

- Setting the environment variables against the installed native helper and observing that
  nothing loads has not been done by hand.
- **The executables inside the package are not individually signed.** Only the package is.
  It needs the owner's release certificate (`docs/releasing.md`, "Before a public release").

### 4. Another user or the network reaches the pipe (attackers B and C)

Mitigations: the pipe grants access to the local Administrators group only, denies access
from the network, is created as the first instance of its name, and lives for one launch.

Residual risk: a real elevated helper connecting through the Administrators entry is
covered by the owner's acceptance round, not by an automated test.

### 5. The administrator-only files are replaced or prepared in advance (attackers A and B)

Mitigations:

- The folder is created so that only administrators and Windows can change it, and is
  checked on every use: a real folder, owned by administrators or Windows, with change
  rights for nobody else. A folder that fails is never repaired; the helper refuses to go
  on and changes nothing.
- A restore request carries nothing. The helper restores the one snapshot it made.
- A confirmed provider is matched on its servers and DNS-over-HTTPS address, not its name,
  so an earlier confirmation cannot be reused for other servers.

Residual risk: both files stay behind after uninstall. They hold settings only
(`docs/privacy.md`).

### 6. The per-user files are tampered with (attacker A)

Mitigations:

- Nothing privileged reads them. They decide what the app shows and offers, never what is
  written.
- They are read strictly. A history file with anything unexpected is discarded whole. A
  provider entry is validated again on load with the same rules as when it was typed, and
  again by the helper when it is applied.
- The state in the window and the tray is worked out from what Windows reports now, not
  from a file.

Residual risk: a wrong history entry, a missing or wrong notification, a wrong offer, or a
`Use <name>` button for servers the user did not add. Applying that provider still needs
the Windows prompt and, for servers not confirmed before, the helper's confirmation window.

### 7. A provider entry that lies about who it is (attackers A and D)

Mitigations in `DnsProfileValidator`, which the helper runs again before its window:

- Real server addresses only; an `https://` DNS-over-HTTPS address with no user name,
  password, fragment, spaces or lookalike characters; encryption always required.
- A provider cannot take the name, a server, or the DNS-over-HTTPS address of a provider
  DNS Guardian already knows. Names are compared without spaces, punctuation, case or
  full-width forms.
- **Milestone 8:** a well-known provider that DNS Guardian names but does not offer
  (Cloudflare, Google Public DNS, AdGuard) can be added, but only as itself: every server
  must be that provider's, the name must be its name, and the DNS-over-HTTPS address must
  be its address. The Quad9 services, which are offered with their own buttons, cannot be
  added by hand at all.
- The details used to fill in the form come from a fixed list in the code. The list of
  DNS-over-HTTPS servers that Windows holds on the PC is not read for this, because a
  program with administrator rights can add to it.

Residual risk:

- Letters from another alphabet that merely look the same as a known name are not caught
  (a documented limitation). The addresses in the confirmation window are still the real
  ones.
- DNS Guardian cannot vouch for a provider the user adds, and says so.

### 8. A hostile network makes the app change DNS or lock the user out (attacker C)

Mitigations:

- A network change triggers observation only. Nothing in monitoring can change DNS, and
  drift is reported, never repaired.
- A provider is never applied, or offered, unless Windows reports normal Internet access,
  so not on a network that still needs sign-in.
- After a change the app watches the connectivity Windows reports and has the helper put
  the previous settings back if Internet access does not return.
- `Use automatic DNS` and `Restore previous settings` are always available, including
  without Internet access.

Residual risk: a network that blocks outside DNS after the watch period ends leaves the
user with a provider that does not answer there, until they choose `Use automatic DNS` or
`Restore previous settings`. Connectivity is whatever Windows reports; the app does not
test it separately, by design.

### 9. The app shows a better state than is true (any attacker)

Mitigations:

- The app never reports success because the helper said so. It reads the configuration
  from Windows again.
- Every DNS server in use must be set up for encrypted lookups with no unencrypted
  fallback for `DNS Secured`. Fallback allowed gives `DNS Partly Secured`. Anything that
  cannot be confirmed gives `DNS Not Secured`.
- A server is treated as covered by Windows' own DNS-over-HTTPS list only for the providers
  Windows really ships in it. Quad9 without malware blocking and AdGuard are not in that
  list and are not treated as if they were.

Residual risk: `Configured` is not `Verified`. The app verifies what Windows is set to do.
It does not test what a provider blocks, or that a given lookup was in fact encrypted.

### 10. Changing DNS on a PC an organization runs (Milestone 7)

This is a safety case more than an attack.

Mitigations: the app reads, without administrator rights and without contacting the
network, signs that an organization or a VPN may need DNS left as it is, and asks the user
to confirm before setting a provider, with `Cancel` as the default. A sign that personal
PCs also show is never more than "possible". A signal Windows could not report counts for
nothing. VPN and virtual adapters are never written.

Residual risk: the warning is advice, shown by the unelevated app. A program running as the
user could skip it, exactly as it could ask for the change itself; it still meets the
Windows prompt. An organization that must prevent DNS changes does so by not giving users
administrator rights. Not tested on a real domain-joined, Entra-joined or Intune-enrolled
PC.

### 11. Privacy

Mitigations: the app has no account, telemetry or analytics, contacts nothing of
AppThrive's, and stores settings only. Its one network contact is a single lookup of the
provider's own name, made by Windows directly after the user sets a provider. The organization signals keep yes, no, a count or
unknown, in memory only; no domain, tenant or account name is kept. See the privacy review
in `docs/privacy.md`.

Residual risk: the history and the saved previous settings hold DNS server addresses,
which can include a router's or an organization's internal addresses. They stay on the PC.

## Open findings of the Milestone 9 security review

An independent review of the privilege boundary found no way to run code elevated, write a
file as administrator, apply servers with no confirmation at all, or drop encryption
silently. It found the following. The first is open and deferred; the third is accepted.

1. **The confirmation window can be covered (medium, open).** A program running as the user
   can place its own always-on-top window over the text of the helper's confirmation
   window and show other servers, leaving OK and Cancel uncovered. It needs the user to
   approve a Windows prompt first. The complete fix is to show the confirmation on a
   separate desktop the helper creates; that is not built. Until it is, the confirmation
   window protects against a wrong or careless entry, not against a program that is
   actively deceiving the user. Owner decision (2026-12-06): this waits until the milestones are done, and is then taken up again. It is on the list in `docs/releasing.md`, "Before a public release".
2. **Confirmed providers are never forgotten (low, fixed).** Removing a provider in the app
   now also removes its confirmation (operation `ForgetConfirmedDnsProvider`, after a
   Windows prompt; if the prompt is declined the app says the confirmation remains). `Forget confirmed providers`
   under `DNS providers` now asks the helper to empty the list (new operation
   `ForgetConfirmedDnsProviders`, which takes nothing and changes no DNS setting). What it
   was: Servers confirmed once stay in
   `confirmed-dns-providers.json` after the provider is removed in the app and after
   uninstalling. A program running as the user can ask for them again and needs only the
   Windows prompt. A helper operation that empties the list, offered in the app, would
   close this.
3. **Any user can block DNS changes by creating the data folder first (low, accepted; owner
   decision 71).** The refusal stays, and the app now names the folder and says how to
   recover when that is the cause. On a
   PC where the helper has never run, a standard user can create
   `C:\ProgramData\AppThrive DNS Guardian`. The helper then refuses every change, because
   the folder is not owned by administrators. Nothing can be gained from it; an
   administrator deletes the folder to recover (`docs/troubleshooting.md`).
4. **Names could pass for a known provider (medium-low, fixed).** The helper is built
   without Unicode normalization, so full-width digits, invisible filler characters and
   names such as "Quad9 Secure" got through. Names are now limited to plain English
   letters, digits and a few marks; a name containing a known provider's name needs that
   provider's own DNS-over-HTTPS domain; lookalike addresses are refused.
5. **The Y key answered the confirmation window (low, fixed).** It now has OK and Cancel,
   which no letter key answers.

## Not yet tested

These must be closed, or accepted by the owner, before a public release.

| Item | State |
|---|---|
| Windows Administrator Protection turned on | Designed for (caller check through `QueryFullProcessImageName`, nothing kept in the user's profile, pipe access through the Administrators group). **Not tested on any machine.** |
| A standard user elevating with another administrator's credentials | Same design. **Not tested on any machine.** |
| Executables inside the package signed individually | **Not done.** Only the package is signed, and test packages use a throwaway test certificate. |
| Environment-variable injection against the installed native helper | Prevented by design (native code). Not observed by hand. |
| The helper's real 60-second decision timeout | Rules tested against a simulated system; the timeout itself is not waited for in tests. |
| The helper's confirmation window, and that an unelevated program cannot press its buttons | The second relies on Windows and is not tested by this project. |
| A real domain-joined, Entra-joined or device-managed PC | Not tested. |
| The DNS write path on real Wi-Fi hardware | Exercised on the CI virtual machine and in the owner's acceptance rounds only. |
| An independent security review of Milestones 6 to 8 | Done in Milestone 9; findings above. The changes made after it (forgetting confirmations, the test lookup) were not reviewed independently. |
| The test lookup with servers that do not answer, on a real PC | Rules tested against a simulated system. The lookup itself was run once by hand; the rollback it causes was not. |
