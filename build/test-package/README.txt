DNS Guardian - test package
===========================

This is an engineering test build, not a public release. Install it on a
non-critical Windows 11 PC. See BUILD-INFO.txt for the exact version.

What this build does
--------------------
A read-only build. It only observes and shows:
  - the connectivity state Windows reports,
  - your active connections, their DNS servers and DNS-over-HTTPS settings,
  - every network adapter, with the reason it is or is not treated as one of
    your connections.
It does NOT judge whether DNS is secured and it NEVER changes DNS settings.

Install
-------
Do NOT double-click the .msix file. Windows shows its installer with the
Install button disabled, because this test build is signed with a temporary
certificate Windows does not trust yet. Use the script instead:

1. Extract this folder.
2. Open PowerShell in this folder (an ordinary window, not "Run as
   administrator").
3. Run:
     powershell -ExecutionPolicy Bypass -File .\Install-DnsGuardianTestPackage.ps1
4. Approve the one Windows administrator prompt. It is only for trusting the
   test certificate.
5. Start "DNS Guardian" from the Start menu.

A Microsoft Store install needs neither the script nor administrator rights.

Uninstall / recovery
--------------------
Run from an elevated PowerShell in this folder:
     powershell -ExecutionPolicy Bypass -File .\Uninstall-DnsGuardianTestPackage.ps1
This removes the app and the test certificate. This build never changes DNS,
so there is nothing to restore.

What to check
-------------
See docs/owner-acceptance-testing.md, the section for the newest milestone.
