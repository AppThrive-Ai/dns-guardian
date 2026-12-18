# Building

Validated in Milestone 0. See `docs/feasibility-report.md` for what was and was not tested.

## Prerequisites

- Windows 11, x64.
- .NET SDK 11.0.100 or a later 11.0 feature band (`global.json` pins it).
- PowerShell 7 (`pwsh`) for the packaging script.

For building and testing, nothing else. Building a test package that can change DNS also
needs the Visual Studio C++ build tools (the "Desktop development with C++" workload), see
below. The Windows App SDK (2.7.0), `makeappx`, and
`signtool` are restored from NuGet. Package versions are pinned in `Directory.Packages.props`.

## Build and test

    dotnet build DnsGuardian.slnx -p:Platform=x64
    dotnet test --solution DnsGuardian.slnx -p:Platform=x64

Warnings are errors. The Windows tests read the real network configuration of the machine
they run on. They never change DNS or any other setting, with one exception that does not
run on a developer's PC: two tests that write real DNS settings run only in CI
(`docs/testing.md`, "Milestone 5 tests").

## Run the app while developing

Developer Mode must be on (Windows Settings > System > For developers).

    dotnet build src/DnsGuardian.App -p:Platform=x64
    Add-AppxPackage -Register src\DnsGuardian.App\bin\x64\Debug\net11.0-windows10.0.26100.0\win-x64\AppxManifest.xml

Then start DNS Guardian from the Start menu. Start it from the Start menu rather than from
an elevated terminal, so that it runs without administrator rights as designed.

## Build the Microsoft Store upload package

    pwsh ./build/New-StorePackage.ps1 -IdentityName <reserved name> -Publisher <reserved publisher> -BuildNumber <n>

Run it from an elevated PowerShell. It checks the published addresses, builds the unsigned x64
package (version `1.0.<n>.0`, no "Preview" in the title bar), runs the Windows App
Certification Kit on it and records the result in `docs/store-release.md`. The identity
values come from the Partner Center reservation; without them the package keeps the test
identity, which Partner Center refuses. `docs/store-release.md` has the details.

## Build an installable test package

    pwsh ./build/New-TestPackage.ps1 -BuildNumber 1

The result is in `artifacts/test-package`: the signed `.msix` (it carries the Windows App
SDK runtime itself), the public test certificate, install and uninstall scripts, and `BUILD-INFO.txt`.

The script first publishes the elevated helper as native code (ahead-of-time compiled) and
checks that it runs on its own. Only that helper is able to change DNS
(`docs/security-model.md`). Native compilation needs the Visual Studio C++ build tools. On
a PC without them:

    pwsh ./build/New-TestPackage.ps1 -BuildNumber 1 -AllowManagedHelper

builds a package with the ordinary helper. Such a package shows DNS status and everything
else, but its helper refuses every DNS change. `BUILD-INFO.txt` says which helper a package
contains. An ordinary `dotnet build` also produces the helper that refuses.

The package is signed with a certificate the script creates and destroys. The private key is
never exported, never placed in the output folder, and deleted before the script ends. Never commit signing material; `.gitignore` blocks the usual file
types.

On a machine without the Visual Studio C++ tools the build prints a warning that
`mspdbcmf.exe` was not found and no symbols package is produced. That is expected and
harmless for test packages.

## Continuous integration

Documents-only changes need no run: the Markdown files at the root of the repository,
everything under `docs`, and `LICENSE`. Two things keep them from starting one.

- The workflow's path filter. It skips a push to `main` that changes only such files, and
  a pull request whose whole difference from its base is only such files. It does not skip
  a documents-only commit pushed to a pull request that also holds code: GitHub applies
  the filter to everything the pull request changes, not to the newest commit (seen on
  pull request 20, 2026-12-09).
- `[skip ci]` in the commit message, for a documents-only commit on such a pull request.
  Use it only when every file of the commit is in the list above.

Both jobs restore the NuGet package cache on every run, but only a run on `main` saves it, and
only when the restore was not an exact hit. A pull request therefore never adds a cache entry,
which keeps the repository under GitHub's 10 GB limit for caches.

A commit that starts no run has no package of its own; the package to use is the one from
the newest run before it. A run can always be started by hand from the Actions page.
`build/test-package/README.txt` is not counted as a document, because it ships inside the
package.

`.github/workflows/build.yml` otherwise runs on every push to `main` and to a pull request, as two
jobs at the same time: `build` restores, builds and tests; `package` runs the same
packaging script. The installable package is uploaded as a workflow artifact named with
its version, also when a test fails, so use a package only from a run in which both jobs
succeeded. Packages and test results are kept for three days; an older package is made
again by re-running its run, with the same version. The workflow has no secrets. CI always builds
the native helper, so the CI package is the one to install for testing DNS changes.

## Versioning

`0.9.<build number>.0`. The build number is the CI run number, or the `-BuildNumber` given
to the packaging script. The same number is used for assemblies and for the package.
