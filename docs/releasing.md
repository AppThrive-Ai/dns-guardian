# Releasing

How a build of DNS Guardian reaches a user, what a user gets when upgrading, and what is
left after uninstalling. Steps that do not exist yet are marked **not done**. The first public
release is 0.9.5003.0, tag `v0.9.0`.

## What exists today

`.github/workflows/build.yml` runs on every pull request, on every push to `main`, and on
request. It restores, builds with warnings as errors, runs all tests, and runs
`build/New-TestPackage.ps1`. The result is uploaded as a workflow artifact named
`DnsGuardian-test-package-0.9.<build number>.0-x64`. The workflow only reads the
repository. It holds no secrets and publishes nothing.

A pull request from a fork is built and tested but gets no installable package, so
unreviewed code never produces something that could be mistaken for a trusted build.

## Version numbers

`0.9.<build number>.0`, set in `Directory.Build.props` and stamped into the package
manifest for the build.

- In CI the build number is 1000 plus the workflow's run number.
- On a developer PC it is the `-BuildNumber` given to the packaging script, 0 by default.

CI numbers start at 1000 so that a CI package always installs over one built on a developer
PC. Windows refuses to install a lower version over a higher one. The same number is used
for the assemblies and for the package, and the app shows it on the Technical details page.

The first two parts are `0.9`, the first public version the owner chose, and are changed by hand
in the files named above. A release build's number starts at 5000 (see "A tagged GitHub
release"). **Not done:** the rule for when the first two parts change next; the owner's to decide.

## The test package

The test package is for testing, not for the public.

It contains the signed `.msix`, the public test
certificate (`.cer`), `Install-DnsGuardianTestPackage.ps1`,
`Uninstall-DnsGuardianTestPackage.ps1`, `README.txt`, and `BUILD-INFO.txt`.

About its signature:

- The packaging script creates a self-signed certificate, signs the package, and deletes
  the certificate and its private key again. The key cannot be exported, is never written
  to the output folder or the repository, and the script fails if it cannot confirm the
  deletion. CI does this inside the job; no signing secret exists.
- Only the public certificate is shipped. The install script adds it to this computer's
  `Trusted People` store so that Windows accepts the package; the uninstall script removes
  it.
- **This is public test signing. It proves nothing about who built the package and must
  never be used for a public release.** Every build has a different certificate.
- The executables inside the package are not signed individually. Only a release package
  (below) is.

The package carries the Windows App SDK runtime inside it (`WindowsAppSDKSelfContained`), so it
declares no `Microsoft.WindowsAppRuntime` dependency, ships no runtime `.msix`, and installs
without administrator approval and without a prerequisite. winget cannot install that framework
package during its validation (winget-pkgs issue 432656) and its own package for it requires
elevation, so the dependency would have blocked a winget release. `build/New-TestPackage.ps1`
reads the built manifest and fails if the dependency comes back. Measured on x64 with the managed
helper (build 0.1.1, same source, only this setting differing): the `.msix` grew from 82,043 KB
to 112,915 KB (+30,872 KB, +38%), and the `.msix` plus the separate runtime `.msix` it replaces
went from 131,349 KB to 112,915 KB (-18,434 KB, -14%). The app now updates the runtime only
with its own releases, not through Windows.

Only a package built in CI, or on a PC with the Visual Studio C++ build tools, contains the
natively compiled helper that can change DNS. `BUILD-INFO.txt` says which helper a package
contains (`docs/building.md`).

## Release signing

A release package is signed through AppThrive's Azure Artifact Signing account, so Windows
and winget accept it as published by `APPTHRIVE.AI LLC` with no certificate to install.

- `./build/New-TestPackage.ps1 -Release` signs the five programs
  (`DnsGuardian.App.exe`, `DnsGuardian.App.dll`, `DnsGuardian.Core.dll`,
  `DnsGuardian.Windows.dll`, `DnsGuardian.ElevatedHelper.exe`) before packing, packs the
  package again, and signs the `.msix`. It uses endpoint `https://eus.codesigning.azure.net`,
  account `appthrive-cs`, certificate profile `livetech-public`, SHA-256 and the timestamp
  server `http://timestamp.acs.microsoft.com`. It fails unless all six signatures read Valid,
  carry a timestamp and have the subject
  `CN=APPTHRIVE.AI LLC, O=APPTHRIVE.AI LLC, L=Austin, S=Texas, C=US`. The package's Publisher
  is set to that subject for the build. The signtool plug-in is fetched at a pinned version
  and SHA-256 (`build/ReleaseSigning.ps1`).
- The package's PublisherDisplayName is `AppThrive.AI LLC` for every build; About shows it.
- Developer and CI builds (`build.yml`) do not use `-Release`: they stay test-signed and hold
  no secret.
- `-Release` alone (`-Stage All`) builds and signs in one run, for a PC that holds an Azure
  login. The workflow uses the two stages so that no build code runs where signing access
  exists.
- Signing (`-Release` with `-Stage All` or `Sign`) works only where the PC holds an Azure
  login that has the signer role (for example `az login`); it never opens a browser sign-in
  and fails instead. `-Stage Build` signs nothing and needs no login. `-Stage Sign` refuses a
  folder that holds anything beyond the package and `BUILD-INFO.txt`,
  and unpacks its tools in a new folder outside it.
- **Set-up in Azure and GitHub (done once).** One user-assigned managed identity with a
  federated credential for subject `repo:AppThrive-Ai@181668500/dns-guardian@1485165199:environment:release` (this repository's tokens use GitHub's immutable owner and repository ids, not names), and the
  role `Artifact Signing Certificate Profile Signer` assigned to it at the scope of the
  profile `livetech-public` only. In GitHub: the environment `release`, with deployment
  limited to the tag pattern `v*`, and the repository variables `AZURE_CLIENT_ID`
  and `AZURE_TENANT_ID` (identifiers, not secrets). No subscription id is used: the identity
  sees no subscription and the login does not need one.
- Who can sign and how to revoke: `docs/threat-model.md`, "Who can sign, and how to revoke".

## A tagged GitHub release

The workflow `.github/workflows/release.yml` does steps 6 to 8 when a tag is pushed. The
process:

1. All milestone pull requests are merged to `main` and CI on `main` passes.
2. The license is in the repository. It is not yet chosen; that is the owner's decision,
   and nothing is released publicly before it.
3. The release's pull request moves the entries under `CHANGELOG.md`'s `Unreleased` heading
   under a new heading with the version and date, and sets the version in
   `Directory.Build.props`, `build/New-TestPackage.ps1`, `build.yml` and `release.yml`.
   It is merged to `main` by the owner.
4. A tag `v<version>` is made on that commit of `main`.
5. The release workflow's job `test` builds and tests from the tag, and its job `package` builds
   the unsigned package (`-Release -Stage Build`) at the same time, with no access to Azure, and
   hands it over as an artifact. The job `sign` starts only when both have succeeded. It runs in
   the GitHub environment `release` and builds nothing: it logs
   in to Azure by OIDC, signs that package (`-Release -Stage Sign`, with signtool from a
   pinned package) and attaches the signed `.msix` itself and a `.sha256` file with its SHA-256 (no archive)
   to a **draft** release on GitHub. Release build numbers start at
   5000, so a later release installs over an earlier one. A release has another Publisher
   than a test or CI package, so it installs **beside** one, never over it: uninstall a test
   package (with its uninstall script) before installing a release. The draft's notes say so.
6. The draft's notes say that the package is signed by APPTHRIVE.AI LLC and point to
   `CHANGELOG.md`.
7. The owner's acceptance checks (`docs/owner-acceptance-testing.md`) run on the signed
   package from the draft, before anything is published. Check the six signatures, install
   the package on a clean PC or in Windows Sandbox, and start it. Record in the draft's notes
   the known limitations and the items in `docs/threat-model.md` that are not yet tested.
8. The owner publishes the draft only when step 7 has passed. Nothing becomes public before
   that.
9. Publishing a release that is not a pre-release starts `.github/workflows/store.yml`, which
   prepares the Store update kit (see "Microsoft Store update" below). It sends nothing to
   Microsoft; the update is made in Partner Center from the kit, and nothing reaches a PC until
   the owner presses Publish now there after certification.

What that workflow does not do, and must not: hold a private key or a signing secret in the
repository, or publish a package signed with the throwaway test certificate as if it were a
release. It does not mark a release as a pre-release or call it a preview: a published
release is a public release, the same package winget offers (decision 175). The
Microsoft Store signs its own copy of the package (`docs/store-release.md`); winget uses the
package signed here.

**Reproducible builds.** The .NET SDK is pinned in `global.json` and package versions in
`Directory.Packages.props`, and there is one packaging script for developers and CI.
Byte-for-byte reproducibility has not been attempted or checked. **Not done.**

## Microsoft Store update

`.github/workflows/store.yml` prepares the Microsoft Store update of DNS Guardian (Store ID
`9PCCX9SJX4HS`, identity `AppThrive.Ai.DNSGuardian`) for each published release. It runs when a
GitHub release of a `v*` tag is published and is not a pre-release, and on request for a `v*`
tag named in the run (Actions, "Prepare the Microsoft Store update", Run workflow from `main`).
A run started from `main` uses the workflow as `main` has it and builds the package from the tag,
so a fix to the workflow made after a release still serves that release. It sends nothing to Microsoft: the update is made in Partner Center, by hand or in a
person's own browser session, from the kit the workflow produces. (Microsoft's submission API
needs a Microsoft Entra credential; this project does not use it.) The Store package is a
different package from the GitHub and winget one (another identity, `1.0.<n>.0` for GitHub's
`0.9.<n>.0`, the same `<n>`); the Store signs it, so it is built unsigned.

- **What the workflow does.** One job, with no environment, no token and no Microsoft access,
  builds the package from the tag with `build/New-StorePackage.ps1 -SkipCertificationKit`,
  using the build number that `release.yml` gave the same tag, and runs
  `build/New-StoreUpdateKit.ps1`. That script checks `docs/store/submission.json`, the ten
  screenshots (limits Partner Center documents; PNG, 1366 x 768 to 3840 x 2160; paths inside
  the repository) and the package identity, then writes the artifact `store-update-kit` (kept
  30 days): the package, `listing/` with one text file per field, `screenshots/` with a
  `captions.txt`, and `CHECKLIST.md`. The run summary gives the version and the package's
  SHA-256. The repository is public, so anyone signed in to GitHub can download the artifact for its
  30 days; it is kept off the release because its package is unsigned and not for installing. The Windows App Certification Kit needs an elevated desktop session, so the
  pipeline does not run it; run it by hand where its result is wanted
  (`docs/store-release.md`).
- **Each release.** The release's pull request (step 3 above) also rewrites `releaseNotes` in
  `docs/store/submission.json` (at most 1,500 characters) and retakes the ten screenshots in
  `docs/store/screenshots/` when a window they show changed. The run fails before it makes the
  kit if a file is missing or the wrong size.
- **Making the update.** Download `store-update-kit` from the run and follow its
  `CHECKLIST.md`, which names each Partner Center field. In short: Apps and games, DNS Guardian,
  Update (stop if a draft already exists); Packages: remove the old package and upload the
  kit's package, then confirm one package at the kit's version; Store listings (`en-us`): the
  description, release notes ("What's new in this version"), one product feature per line and the
  ten screenshots with the captions in `captions.txt`; Additional Testing Information (linked
  from Submission options): the notes for certification. The publishing hold option "Don't publish this submission until I select Publish now"
  is chosen, and the full-trust answer is checked still to be there; every other field stays as
  it is. Nothing makes an update wait for Publish now except that option. Pressing Submit to the Store is the owner's click. After
  certification (up to three business days) the owner presses Publish now; only then does the
  Store install the update on PCs. Labels are Partner Center's own and can change; the
  checklist says to pick the field with the same meaning.
- **Text lives in one place.** Change the listing text only in `docs/store/submission.json`;
  `listing.md` and `certification-notes.md` point to it rather than repeat it.
- Who can reach the Store and how to revoke: `docs/threat-model.md`, "How the Store update is
  made, and how to revoke".

## Winget

The repository is `AppThrive-Ai/dns-guardian`. The winget manifest for 0.9.5003.0 is
microsoft/winget-pkgs pull request #507907; it stays as it is, and its addresses keep working
through GitHub's redirect from the repository's previous owner. The next manifest version's
`InstallerUrl`, `PackageUrl`, `LicenseUrl` and `PrivacyUrl` use the organization's addresses
under `https://github.com/AppThrive-Ai/dns-guardian`. GitHub Pages is off for this repository,
so no Pages site needs moving.

The README's winget command installs the version winget serves. To send an update, for the
version of the release's package (for example `0.9.5005.0`, in release `v0.9.2`):

1. Take the release's signed `.msix` and its `.sha256` file from GitHub. The release tag and
   the package version can differ.
2. Download the `.msix` again into an empty folder and compare `Get-FileHash -Algorithm SHA256`
   on it with the `.sha256` file and with `InstallerSha256` below. They must match.
3. In a copy of the fork of `microsoft/winget-pkgs`, make the folder
   `manifests/a/AppThrive/DnsGuardian/<version>/` with three files, copied from the previous
   version's and changed where they differ:
   - `AppThrive.DnsGuardian.yaml`: `PackageIdentifier`, `PackageVersion`, `DefaultLocale`
     (`en-US`), `ManifestType: version`.
   - `AppThrive.DnsGuardian.installer.yaml`: `InstallerType: msix`, the x64 `InstallerUrl` (the
     `.msix` on the release), `InstallerSha256`, `SignatureSha256` (the SHA-256 of the package's
     `AppxSignature.p7x`), `PackageFamilyName` (the same for every update) and
     `MinimumOSVersion`.
   - `AppThrive.DnsGuardian.locale.en-US.yaml`: `Publisher`, `PublisherUrl`, `PackageName`,
     `PackageUrl`, `License`, `LicenseUrl`, `PrivacyUrl`, `ShortDescription`, `Description`
     and `Tags`.
   `InstallerUrl`, `PackageUrl`, `LicenseUrl` and `PrivacyUrl` use
   `https://github.com/AppThrive-Ai/dns-guardian`. The `Description` keeps the sentence that
   DNS Guardian has no affiliation with Quad9.
4. Check the folder locally: `winget validate --manifest <path to the version folder>`. It must
   report that the manifests are valid.
5. Commit only those three files on a branch `AppThrive.DnsGuardian-<version>`, made from the
   fork's `master`, with the title `New version: AppThrive.DnsGuardian version <version>`, and
   push the branch with git to the fork.
6. Open one pull request from that branch to `microsoft/winget-pkgs` `master`, with the same
   title. Winget's own checks run on it and a moderator approves it. Winget offers the version
   only after the label `Publish-Pipeline-Succeeded` is on the pull request, which can take
   hours after the merge; check with `winget source update` and then
   `winget show --id AppThrive.DnsGuardian --exact`.

Get one approval for each version before step 5. It covers the push and the pull request.

## Upgrading

Installing a newer package over an older one keeps the app's data: `preferences.json`
and `dns-change-history.json` in the app's own data folder. The administrator-only file
under the computer-wide program data folder is not part of the package and is not touched
by an upgrade.

Preview builds before owner decision 80 (2026-12-07) let a user add providers. An upgrade
from one of them leaves `user-dns-providers.json` in the app's data folder and may leave
`confirmed-dns-providers.json` in the administrator-only folder. Neither is read again.

- DNS settings are not changed by installing, upgrading, or starting the app.
- A setting added in a later version is read from an older file with its default. For
  example `ShowNotifications` defaults to on when an older `preferences.json` lacks it.
- The files are read strictly. A history file a newer version cannot read is discarded
  and monitoring starts afresh; DNS settings are not affected.
- Stop the running app before installing; the test install script expects that.
- Windows refuses a downgrade. To go back to an older build, uninstall first. The app's
  data is then removed.
- A test package can be installed over another test package only because the package
  identity is the same. A release package and a Store build have a different identity and
  will not upgrade a test package: uninstall the test package first.

**Not done:** an upgrade test of the release package on a clean PC, from
the previous released version.

## Uninstalling and recovery

A packaged app cannot run code while it is being uninstalled. So:

- **DNS settings stay exactly as they are at the moment of uninstalling.** If you set a
  provider through DNS Guardian, Windows keeps using it. Networking keeps working; nothing
  is broken by the uninstall.
- If you want the network's own DNS back, choose `Use automatic DNS` or `Restore previous
  settings` in the app **before** uninstalling.

If DNS Guardian is already uninstalled, go back to automatic DNS by hand:

1. Open Windows Settings > Network & internet.
2. Choose your connection: Wi-Fi > the network's properties, or Ethernet.
3. Beside `DNS server assignment` choose `Edit`.
4. Choose `Automatic (DHCP)` and save.
5. Repeat for each connection you use, both Wi-Fi and Ethernet.

What is removed on uninstall:

- the app, its helper, and the `Start with Windows` entry;
- the app's own data folder with `preferences.json` and `dns-change-history.json` (and
  `user-dns-providers.json`, if an earlier preview build left one).

What remains:

- the DNS settings, as described above;
- the folder `AppThrive DNS Guardian` under the computer-wide program data folder (usually
  `C:\ProgramData`), with `previous-dns-settings.json` (and `confirmed-dns-providers.json`,
  if an earlier preview build left one; it is no longer used).
  Only administrators can change it. It holds settings only (`docs/privacy.md`). An
  administrator can delete it. If DNS Guardian is installed again, `Restore previous
  settings` can still use the saved settings;
- for each DNS server address a provider had, an unused DNS over HTTPS entry that Windows
  keeps for the adapter (`docs/troubleshooting.md`);
- for a test package, the test certificate in `Trusted People` until the uninstall script,
  run as administrator, removes it.

## Before a public release

From PRD section 39 (Milestone 9) and `START-HERE.md`.

Done as far as it can be without a person at the PC:

- Threat model (`docs/threat-model.md`) and an independent security review. Its one
  deferred finding, that another program could cover the helper's confirmation window
  (decision 69), was closed by removing that window (decision 80).
- Privacy review (`docs/privacy.md`, "Privacy review").
- The repository `AppThrive-Ai/dns-guardian` is public (the license was chosen on 2026-12-08), and private vulnerability reporting is on
  (repository Settings, Security), as `SECURITY.md` tells people. The history was read first for
  secrets, keys, tokens and personal details, across every branch and pull request ref, and none
  was found. GitHub releases of this repository are the public, version-specific HTTPS download
  address that winget needs. The About block's source code and license addresses are the
  repository page and its `LICENSE` (GPL-3.0-only).

Not complete:

- Accessibility: built, and not yet checked by a person with the keyboard, a screen reader,
  a contrast theme, large text, and the light and dark themes
  (`docs/owner-acceptance-testing.md`, the steps marked `Narrator` and `Display`).
- Release signing is built (above); its first real tag is the real exercise.
- Windows Administrator Protection and standard-user testing.
- Upgrade and uninstall testing of the release package.
- Microsoft's answer on on-demand elevation, for the Store (`docs/store-release.md`).
