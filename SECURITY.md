# Security Policy

DNS Guardian changes Windows DNS settings with administrator rights, through a small
elevated helper. Problems in that area are taken seriously.

## Supported versions

DNS Guardian is pre-release. Only the latest build is supported: the newest test package
from the `main` branch, or the newest tagged release once releases exist. Fixes are not
back-ported to older builds.

## Reporting a vulnerability

Report privately. Do not open a public issue for a security problem.

1. Go to the repository `bogdano2/dns-guardian` on GitHub.
2. Open the `Security` tab.
3. Choose `Report a vulnerability`.

This uses GitHub's private vulnerability reporting. Only the maintainers see the report.

Please include:

- the build you tested (in the app: `Details`, `Technical details`, `Build`; or `BUILD-INFO.txt` in the
  test package);
- the Windows version, and whether you are an administrator, a standard user, or have
  Windows Administrator Protection turned on;
- what you did, what happened, and what you expected;
- what an attacker gains, and what they need to start with (for example "a program running
  as the same user without administrator rights");
- a minimal way to reproduce it. A description of the class of problem is enough; a
  finished exploit is not needed.

Do not include DNS lookups, browsing history, or other personal data. DNS Guardian does
not collect them and a report does not need them.

There is no bug bounty.

## In scope

- **The elevated helper** (`src/DnsGuardian.ElevatedHelper`): anything that makes it do more
  than its fixed operations, write settings it should not, act for a caller without the
  Windows approval prompt, or skip the saved previous settings and rollback.
- **The pipe between the app and the helper**: access by another user or from the network,
  taking over either end, or a message that is accepted when it should be rejected.
- **Which servers can be set**: any way to make DNS Guardian set a DNS server other than
  those of Quad9, the network's own, or the settings it saved itself before a change; or to
  set Quad9 without encryption.
- **Stored files**: the administrator-only file under the computer-wide program data folder
  (`previous-dns-settings.json`), and anything a tampered per-user file (`preferences.json`,
  `dns-change-history.json`) can cause beyond a wrong display.
- **Packaging and the build**: anything that lets a package or helper other than the one
  built from this source be mistaken for it.
- Anything that makes the app report `DNS Secured` when lookups are not set up to be
  encrypted.

## Out of scope

- A local administrator attacking their own PC. An administrator can already change DNS and
  every file DNS Guardian keeps.
- Software that already runs with administrator rights.
- The behaviour of DNS providers themselves, of Windows, or of the network.
- The test certificate in a test package. It is public test signing and proves nothing
  about who built the package (`docs/releasing.md`).

A program running as the same user, without administrator rights, is in scope. What it can
and cannot do is set out in `docs/threat-model.md`, including the residual risks the project
has accepted.

## More

- `docs/security-model.md`: how a DNS change works and what the helper may trust.
- `docs/threat-model.md`: assets, attackers, mitigations, and what is not yet tested.
- `docs/privacy.md`: what is stored and what never leaves the PC.
