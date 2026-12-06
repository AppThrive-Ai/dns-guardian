DNS Guardian - test package
===========================

This is an engineering test build, not a public release. Install it on a
non-critical Windows 11 PC. See BUILD-INFO.txt for the exact version.

What this build does
--------------------
Milestone 0 "platform feasibility" build. It only observes:
  - the connectivity state Windows reports,
  - each network adapter's DNS servers and DNS-over-HTTPS settings,
  - change notifications from Windows.
It does NOT judge whether DNS is secured and it NEVER changes DNS settings.

Install
-------
1. Extract this folder.
2. Open PowerShell with "Run as administrator" in this folder.
3. Run:
     powershell -ExecutionPolicy Bypass -File .\Install-DnsGuardianTestPackage.ps1
4. Start "DNS Guardian" from the Start menu (not from the elevated window).

Administrator rights are needed only because this test build is signed with a
temporary certificate that Windows must be told to trust. A Microsoft Store
install needs no administrator rights.

Uninstall / recovery
--------------------
Run from an elevated PowerShell in this folder:
     powershell -ExecutionPolicy Bypass -File .\Uninstall-DnsGuardianTestPackage.ps1
This removes the app and the test certificate. This build never changes DNS,
so there is nothing to restore.

What to check
-------------
See docs/owner-acceptance-testing.md, section "Milestone 0 feasibility build".
