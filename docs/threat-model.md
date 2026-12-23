# Threat Model

Written in Milestone 9. It gathers what `docs/security-model.md` decides into one list of
what could go wrong, what the code does about it, and what risk is left. Where the two
disagree, `docs/security-model.md` and the code are right and this file is out of date.

Revised on 2026-12-07 for owner decision 80: DNS Guardian sets Quad9 only, and a user can
no longer add a provider. Entries that existed only because of that feature are marked
"Removed with decision 80" and keep their numbers.

## What DNS Guardian protects

| Asset | Why it matters |
|---|---|
| The DNS settings of the PC's Wi-Fi and Ethernet connections | Whoever sets them decides which servers see and answer every lookup. |
| The user's Internet connectivity | A wrong DNS change can cut a PC off, most easily on hotel or guest Wi-Fi. |
| The truth of the state shown | `DNS Secured` must never be shown when lookups are not set up to be encrypted. |
| The saved previous settings | They are what `Restore previous settings` and automatic rollback write back with administrator rights. |
| The meaning of the Windows approval prompt | Approving it must never be able to cause more than one of a few fixed outcomes. |
| The user's privacy | The app must not collect lookups, browsing history, or names of organizations and accounts. |

## Parts and trust boundaries

| Part | Runs as | Trusted with |
|---|---|---|
| The app (`DnsGuardian.App`) | The user, without administrator rights | Reading settings, deciding what to show, asking for a change. Not trusted by the helper. |
| The elevated helper (`DnsGuardian.ElevatedHelper`) | An administrator, after a Windows approval prompt, for one operation, then it exits | Writing DNS settings on adapters it chooses itself, from a small fixed set of sources. |
| The pipe between them | Created by the app for one launch | Carrying one request, one response, and for a change one decision. |
| Per-user files (`preferences.json`, `dns-change-history.json`) | The app's data folder in the user's profile | Display and offers only. Nothing privileged reads them. |
| Administrator-only file (`previous-dns-settings.json`) | `AppThrive DNS Guardian` under the computer-wide program data folder | Written and read by the helper only, after the folder passes its checks. The folder is created with access for Windows itself and Administrators only; the app does not read it. |
| Windows | The system | Connectivity state, the DNS settings API, the approval prompt, package integrity. Trusted. |

The boundary that matters is between the app and the helper. The rule from
`docs/security-model.md`: **the helper treats every request as if a hostile program sent
it. The only authorization is the user approving the Windows prompt.**

## Attackers considered

| Attacker | Starts with | Considered |
|---|---|---|
| A. A program running as the same user | Everything the user can do without administrator rights: start programs, edit the user's files, inject into the app | Yes. This is the main case. |
| B. Another user of the same PC | Their own account, no administrator rights | Yes. |
| C. A hostile or broken network | Control of DHCP, the router's DNS, a captive portal, or the path to the Internet | Yes. |
| D. A hostile provider entry | Text the user was persuaded to type or paste into `Add a provider` | Removed with decision 80: there is nowhere to enter a provider. |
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
- No request can carry a DNS server address, an adapter, a path, a command, a script, an
  executable, or the contents of a snapshot.
- The helper picks the adapters itself (active hardware Wi-Fi and Ethernet only) and takes
  settings from three places only: the two Quad9 profiles compiled into it, "automatic",
  or the snapshot it saved itself.
- Every change is saved first, read back, and rolled back unless a valid "keep" arrives in
  time. Silence, a closed pipe, or a malformed message means rollback.

Residual risk:

- If the user approves the prompt, the attacker can cause one of the fixed outcomes. The
  worst is Quad9, Quad9 without malware blocking, the network's own DNS, or the settings
  the helper saved before its most recent change.
- Removed with decision 80: the attacker can no longer supply servers of its own. The risk
  the owner had accepted on 2026-12-06, an administrator pressing OK in the helper's
  confirmation window without reading it, went with that window.
- **Added in Milestone 8, noted here:** `quad9-unfiltered` (Quad9 without malware blocking)
  is a built-in profile. Like `quad9-secure` it needs the Windows prompt and nothing more.
  So a hostile program whose prompt the user approves can now also switch the PC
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
- Release packages (`build/New-TestPackage.ps1 -Release`, built only by the release
  workflow) have the five programs and the package signed through Azure Artifact Signing
  as `APPTHRIVE.AI LLC` (`docs/releasing.md`, "Release signing"). Developer and CI test
  packages are signed only with a throwaway test certificate and prove nothing about who
  built them. **The release signing path has had one test run only; the first public release
  is its real exercise.**

### 4. Another user or the network reaches the pipe (attackers B and C)

Mitigations: the pipe grants access to the local Administrators group only, denies access
from the network, is created as the first instance of its name, and lives for one launch.

Residual risk: a real elevated helper connecting through the Administrators entry is
covered by the owner's acceptance round, not by an automated test.

### 5. The administrator-only file is replaced or prepared in advance (attackers A and B)

Mitigations:

- The folder is created so that only administrators and Windows can change it, and is
  checked on every use: a real folder, owned by administrators or Windows, with change
  rights for nobody else. A folder that fails is never repaired; the helper refuses to go
  on and changes nothing.
- A restore request carries nothing. The helper restores the one snapshot it made.
- Removed with decision 80: the list of confirmed providers no longer exists, so it cannot
  be tampered with or reused.

Residual risk: the file stays behind after uninstall. It holds settings only
(`docs/privacy.md`). A `confirmed-dns-providers.json` left by an earlier preview build
also stays, and is never read.

### 6. The per-user files are tampered with (attacker A)

Mitigations:

- Nothing privileged reads them. They decide what the app shows and offers, never what is
  written.
- They are read strictly. A history file with anything unexpected is discarded whole.
- A `user-dns-providers.json` left by an earlier preview build is never read.
- The state in the window and the tray is worked out from what Windows reports now, not
  from a file.

Residual risk: a wrong history entry, a missing or wrong notification, or a wrong offer.
An offer can only be for one of the two Quad9 profiles, and accepting it still needs the
Windows prompt.

### 7. A provider entry that lies about who it is (attackers A and D)

Removed with decision 80. A user can no longer enter a provider, so there is no entry to
check and `DnsProfileValidator` is gone. What remains of this subject is naming: DNS
Guardian names a provider Windows is set to from a fixed list in the code (Quad9,
Cloudflare, Google Public DNS, AdGuard). The list of DNS-over-HTTPS servers that Windows
holds on the PC is not read for this, because a program with administrator rights can add
to it. A provider's server reached through some other DNS-over-HTTPS address is not
credited to that provider. DNS Guardian cannot vouch for any provider and says so.

### 8. A hostile network makes the app change DNS or lock the user out (attacker C)

Mitigations:

- A network change triggers observation only. Nothing in monitoring can change DNS, and
  drift is reported, never repaired.
- A provider is never applied unless Windows reports normal Internet access,
  so not on a network that still needs sign-in.
- After a change the app watches the connectivity Windows reports and has the helper put
  the previous settings back if Internet access does not return.
- `Use automatic DNS` and `Restore previous settings` do not need Internet access. `Use
  automatic DNS` is offered whenever the connections are not already on automatic DNS.
  `Restore previous settings` is offered exactly while the app's own note says that DNS
  Guardian made a change that was kept, has not put those settings back since, and nothing
  else has changed the DNS settings of the same connections since (`KeptDnsChange`,
  `DnsChangeOffers`). The note is a hint for what is shown; the helper decides what can
  be restored.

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
file as administrator, apply servers with no confirmation at all (as the product then
worked), or drop encryption
silently. It found the following. The third is accepted; the others concerned providers a
user added and went with that feature. No finding is open.

1. **The confirmation window can be covered (medium). Closed by removal (decision 80):**
   the window no longer exists.
2. **Confirmed providers are never forgotten (low). Removed with decision 80:** nothing is
   confirmed any more, and the two operations added to fix this
   (`ForgetConfirmedDnsProvider`, `ForgetConfirmedDnsProviders`) are gone.
3. **Any user can block DNS changes by creating the data folder first (low, accepted; owner
   decision 71).** The refusal stays, and the app now names the folder and says how to
   recover when that is the cause. On a
   PC where the helper has never run, a standard user can create
   `C:\ProgramData\AppThrive DNS Guardian`. The helper then refuses every change, because
   the folder is not owned by administrators. Nothing can be gained from it; an
   administrator deletes the folder to recover (`docs/troubleshooting.md`).
4. **Names could pass for a known provider (medium-low). Removed with decision 80:** no
   name is entered any more.
5. **The Y key answered the confirmation window (low). Removed with decision 80.**

## Not yet tested

These must be closed, or accepted by the owner, before a public release.

| Item | State |
|---|---|
| Windows Administrator Protection turned on | Designed for (caller check through `QueryFullProcessImageName`, nothing kept in the user's profile, pipe access through the Administrators group). **Not tested on any machine.** |
| A standard user elevating with another administrator's credentials | Same design. **Not tested on any machine.** |
| Executables inside the package signed individually | Done for release packages: five programs and the package, by `APPTHRIVE.AI LLC` through Artifact Signing. Test packages use a throwaway test certificate and are not signed this way. |
| Someone other than the owner signs as `APPTHRIVE.AI LLC` | See "Who can sign, and how to revoke" below. |
| Environment-variable injection against the installed native helper | Prevented by design (native code). Not observed by hand. |
| The helper's real 60-second decision timeout | Rules tested against a simulated system; the timeout itself is not waited for in tests. |
| A real domain-joined, Entra-joined or device-managed PC | Not tested. |
| The DNS write path on real Wi-Fi hardware | Exercised on the CI virtual machine and in the owner's acceptance rounds only. |
| An independent security review of Milestones 6 to 8 | Done in Milestone 9; findings above. The changes made after it (the test lookup, and the removal of user-added providers under decision 80) were not reviewed independently. |
| The test lookup with servers that do not answer, on a real PC | Rules tested against a simulated system. The lookup itself was run once by hand; the rollback it causes was not. |

## Who can sign, and how to revoke

Release signing (`docs/releasing.md`, "Release signing") is the one place where a stolen
credential would let someone publish a package that Windows and winget accept as made by
AppThrive.AI LLC.

- **Who can sign.** Only a run of `.github/workflows/release.yml`, job `sign`, in the GitHub
  environment `release`, started by a `v*` tag. Azure issues that job a short-lived token
  because of one federated credential whose subject is
  `repo:AppThrive-Ai@181668500/dns-guardian@1485165199:environment:release` (GitHub's immutable owner and repository ids, so a later owner of the account or repository name gets no token); a run from any other branch, tag,
  environment or repository gets no token. The token belongs to one user-assigned managed
  identity that holds `Artifact Signing Certificate Profile Signer` on the certificate profile
  `livetech-public` only. No key or secret exists in the repository or on a developer PC; the
  certificate's private key never leaves Azure.
- **What an attacker needs.** Push access to the repository that lets them create a `v*` tag
  and approve or bypass the `release` environment's rules, or control of the Azure identity.
  The workflow file in the tagged commit decides what the job runs, so anyone who can push a
  `v*` tag can run code in the signing job. Keep tag creation limited to the owner.
- **Build code never runs where signing access exists.** The signing job builds nothing; the
  SDK, package build targets and the project's own code run in the `package` job, which has
  no Azure access. The signing job runs the repository's scripts at the tag, and signtool and
  the signing plug-in from packages pinned by SHA-256. What the build job produces is what
  gets signed, so a compromised build could still ship a harmful program that is then signed
  by the real publisher; the separation protects the ability to sign anything else.
- **How to revoke, fastest first.**
  1. In Azure, delete the federated credential on the managed identity (or remove the role
     assignment on the profile): signing stops at once and every other credential keeps working.
  2. In GitHub, disable the `release` environment's deployment tags or delete the
     environment, and disable the workflow.
  3. A package that was already signed stays valid until its certificate is revoked. In Azure
     Artifact Signing, revoke the certificate that signed it (the certificate profile's
     certificates list). A revoked certificate makes Windows refuse that package from then on.
  4. Withdraw the release and the winget manifest that pointed to the package.
- **Not tested.** Revocation has not been practised, and nothing checks that a package's
  signing certificate was not revoked later.

## Who can submit to the Store, and how to revoke

`.github/workflows/store.yml` (`docs/releasing.md`, "Microsoft Store update") can send an
update of the Store listing. It cannot publish it: the submission's publish mode is Manual, so
the update reaches PCs only after a person presses Publish now in Partner Center. The Store
signs its own copy of the package; no signing key is involved.

- **Who can submit.** Only a run of that workflow, job `submit`, in the GitHub environment
  `store`, started by a `v*` tag (a published release, or a dry run by hand). Microsoft Entra
  issues that job a short-lived token because of one federated credential on the app
  registration `DNS Guardian Store submission`, whose subject is
  `repo:AppThrive-Ai@181668500/dns-guardian@1485165199:environment:store`; a run from another
  branch, tag, environment or repository gets none. The registration is a Manager in Partner
  Center. No key or secret exists in the repository. If the API ever has to use a client
  secret, it is the environment secret `STORE_CLIENT_SECRET`, readable only by that
  environment's job and never printed.
- **What an attacker needs.** The same as for signing: push access that lets them create a
  `v*` tag and approve or bypass the `store` environment's rules, or control of the Entra
  registration. The workflow file in the tagged commit decides what the job runs.
- **What a Manager can do.** The token reaches the Store submission API for every app of the
  account, not only this update: it could create and commit a submission with another package,
  other text or Immediate publishing. The scripts the job runs are the only limit, so keep tag
  creation limited to the owner. A package would still go through Microsoft's certification.
- **Build code never runs where Store access exists.** The `package` job has no environment and
  no Microsoft access; `submit` builds nothing and runs this repository's scripts at the tag.
  What `package` produces is what is submitted, so a compromised build could still ship a
  harmful program; the separation protects the ability to submit anything else.
- **Publishing is a separate click.** A submission the workflow made stays unpublished until a
  person presses Publish now. That click is a second, human look after certification. The API
  has no call for it, so a stolen token cannot press it; it can still create a submission with
  Immediate publishing.
- **How to revoke, fastest first.**
  1. In Entra, delete the federated credential on the registration (or delete the registration):
     the workflow gets no token at once and every other credential keeps working.
  2. In Partner Center (Account settings > User management), remove the registration's user or
     change its role: the token then reaches nothing.
  3. In GitHub, disable the `store` environment's deployment tags or delete the environment,
     and disable the workflow.
  4. A submission already created: delete a draft, or cancel one in certification (Certification
     status in Partner Center) before publishing starts. A published update cannot be taken back:
     the next submission must carry a higher version, and a PC keeps the update it has.
  5. If a client secret was ever set, delete it in Entra and remove `STORE_CLIENT_SECRET`.
- **Not tested.** Revocation has not been practised. Nothing alerts anyone that the workflow
  created a submission other than the run's summary and Partner Center's own email.

