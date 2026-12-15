# Contributing

Thank you for looking at DNS Guardian.

## Before you start: contributions from outside are not merged yet

DNS Guardian is licensed under the GNU General Public License, version 3 only (`LICENSE`;
owner's decision of 2026-12-08). Contributions from outside are still not merged, for a
different reason than before: the owner must be able to offer the code under other terms as
well, to someone who cannot accept the GPL. That needs a contributor agreement first, and
it does not exist yet. Issues, bug reports and discussion are welcome now. Security problems go through `SECURITY.md`, not public issues.

## Read first

- `PRD.md`: what the product must do. It is authoritative.
- `AGENTS.md`: the engineering rules. They apply to people as well as coding agents.
- `docs/architecture.md` and `docs/security-model.md`.

## Build and test

You need Windows 11 x64, the .NET SDK version pinned in `global.json`, and PowerShell 7 for
the packaging script. Details are in `docs/building.md`.

    dotnet build DnsGuardian.slnx -p:Platform=x64
    dotnet test --solution DnsGuardian.slnx -p:Platform=x64

Warnings are errors. A change is not ready while the complete solution does not build or a
test fails.

### Tests that change DNS

The Windows tests read the real network configuration of the PC they run on. They do not
change it, with one exception: a few tests write real DNS settings to a network adapter and
put them back. They run only in CI, on a throwaway virtual machine, and only when the
environment variable `DNSGUARDIAN_RUN_DNS_CHANGE_TESTS` is set to `1`.

Do not set that variable on your own PC unless you have read those tests and accept that
they change the DNS settings of a real adapter. Never set it in an elevated terminal out of
habit. `docs/testing.md` describes them.

### Test packages

`build/New-TestPackage.ps1` builds an installable, test-signed package. Only a package whose
helper was compiled to native code can change DNS; that needs the Visual Studio C++ build
tools, and CI always builds it. See `docs/building.md` and `docs/releasing.md`.

## Rules a change must follow

These come from `AGENTS.md`. The short version:

- **Use what Windows provides.** Windows decides whether there is Internet access. Do not
  build a connectivity detector and do not add pings to public endpoints.
- **Never change DNS automatically.** A network change, a noticed change of settings, a
  notification, the app starting or exiting: none of these authorizes a DNS change. Only
  the user's explicit action does, through the transactional change path with its saved
  previous settings and rollback.
- **Captive and guest Wi-Fi are a safety case.** Never apply secure DNS while Windows
  reports anything other than normal Internet access.
- **Privileged code is boring and narrow.** Never add arbitrary shell or PowerShell
  execution, a generic privileged command, a user-controlled executable path, a silent
  fallback to unencrypted DNS, or a DNS change without saved rollback state.
- **Attribution is evidence-based.** Never say a program changed DNS because it was running
  at the time. Use `Unknown` when the evidence is not there.
- **Readable code.** Descriptive names (`previousDnsConfiguration`, not `oldDns`), no
  single-letter variables except trivial loop indexes, explicit code over clever
  abstractions. Add an abstraction only for a real operating-system or security boundary,
  for testability, or when there are several realistic implementations.
- **Comments explain why**: Windows behaviour that is not obvious, security boundaries,
  privilege requirements, risk decisions. They do not narrate syntax.
- **XML documentation** on public APIs and on security-sensitive internal interfaces,
  including side effects and privilege requirements.
- **No telemetry, no accounts, nothing sent to AppThrive.** The app's only network contact is
  one test lookup after the user sets a provider. Adding any other needs the owner's
  decision. See `docs/privacy.md`.
- Do not reformat or rewrite unrelated code.

## For every change

1. State the intended behaviour.
2. Make the smallest clear change.
3. Keep the privilege boundaries.
4. Add or update readable tests.
5. Build the complete solution and run the tests.
6. Resolve warnings the change introduces.
7. Update the documentation when behaviour changes, including `CHANGELOG.md`.
8. Summarize what changed, the tests, the limitations, and the security implications.

## Commits and pull requests

Small, meaningful commits, with a prefix: `feat:`, `fix:`, `test:`, `docs:`, `build:`,
`ci:`, or `refactor:`.

A pull request says what requirement it implements, the design decisions, the security and
privacy implications, the tests and their results, the documentation changed, and the known
limitations. CI must pass.

Never commit signing keys, certificates with private keys, `.pfx` files, tokens, or other
secrets.

## Conduct

See `CODE_OF_CONDUCT.md`.
