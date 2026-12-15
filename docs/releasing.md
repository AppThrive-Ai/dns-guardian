# Releasing

How a build of DNS Guardian reaches a user, what a user gets when upgrading, and what is
left after uninstalling. Steps that do not exist yet are marked **not done**. Nothing has been released publicly
so far.

## What exists today

`.github/workflows/build.yml` runs on every pull request, on every push to `main`, and on
request. It restores, builds with warnings as errors, runs all tests, and runs
`build/New-TestPackage.ps1`. The result is uploaded as a workflow artifact named
`DnsGuardian-test-package-0.1.<build number>.0-x64`. The workflow only reads the
repository. It holds no secrets and publishes nothing.

A pull request from a fork is built and tested but gets no installable package, so
unreviewed code never produces something that could be mistaken for a trusted build.

## Version numbers

`0.1.<build number>.0`, set in `Directory.Build.props` and stamped into the package
manifest for the build.

- In CI the build number is 1000 plus the workflow's run number.
- On a developer PC it is the `-BuildNumber` given to the packaging script, 0 by default.

CI numbers start at 1000 so that a CI package always installs over one built on a developer
PC. Windows refuses to install a lower version over a higher one. The same number is used
for the assemblies and for the package, and the app shows it on the Technical details page.

The first two parts (`0.1`) are changed by hand. **Not done:** the rule for when they change, and
the version of the first public release. Both are the owner's to decide.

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
- The executables inside the package are not signed individually. **Not done:** it needs
  the owner's release certificate.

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

## A tagged GitHub release

The workflow `.github/workflows/release.yml` does steps 6 to 8 when a tag is pushed. It has
not run yet: no tag has been made. The process:

1. All milestone pull requests are merged to `main` and CI on `main` passes.
2. The owner's acceptance checks for the release are done
   (`docs/owner-acceptance-testing.md`).
3. The license is in the repository. It is not yet chosen; that is the owner's decision,
   and nothing is released publicly before it.
4. `CHANGELOG.md`: the entries under `Unreleased` move under a heading with the version and
   date.
5. A tag `v<version>` is made on that commit of `main`.
6. The release workflow builds, tests and packages from the tag exactly as the build
   workflow does, and attaches the package as one archive, with its SHA-256, to a **draft**
   pre-release on GitHub. Release build numbers start at 5000, so a release installs over
   any CI or developer build.
7. The draft's notes say that the package is test-signed and point to `CHANGELOG.md`. The
   owner adds the `CHANGELOG.md` section for that version, the known limitations, and the
   items in `docs/threat-model.md` that are not yet tested.
8. The owner reviews the draft and publishes it. Nothing becomes public before that.

What that job does not do, and must not: hold a private key in the repository, or publish a
package signed with the throwaway test certificate as if it were a production build. It
marks every release as a pre-release for that reason. A public
release needs a real code-signing certificate, kept in a repository secret or a signing
service, or distribution through the Microsoft Store, which signs the package itself
(`docs/store-release.md`). Which of these is used is not decided.

**Reproducible builds.** The .NET SDK is pinned in `global.json` and package versions in
`Directory.Packages.props`, and there is one packaging script for developers and CI.
Byte-for-byte reproducibility has not been attempted or checked. **Not done.**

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
  identity is the same. A Store build will have a different identity and will not upgrade a
  test package: uninstall the test package first.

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

Not complete:

- Accessibility: built, and not yet checked by a person with the keyboard, a screen reader,
  a contrast theme, large text, and the light and dark themes
  (`docs/owner-acceptance-testing.md`, the steps marked `Narrator` and `Display`).
- The license, chosen by the owner.
- Done: the repository `bogdano2/dns-guardian` is public, and private vulnerability reporting is on
  (repository Settings, Security), as `SECURITY.md` tells people. The history was read first for
  secrets, keys, tokens and personal details, across every branch and pull request ref, and none
  was found. GitHub releases of this repository are the public, version-specific HTTPS download
  address that winget needs. The About block's source code and license addresses are the
  repository page and its `LICENSE` (GPL-3.0-only).
- Signing for release, and the executables inside the package signed.
- Windows Administrator Protection and standard-user testing.
- Upgrade and uninstall testing of the release package.
- Microsoft's answer on on-demand elevation, for the Store (`docs/store-release.md`).
