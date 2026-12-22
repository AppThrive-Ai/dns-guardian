DNS Guardian - test package
===========================

This is an engineering test build, not a public release. Install it on a
non-critical Windows 11 PC. See BUILD-INFO.txt for the exact version.

What this build does
--------------------
It shows whether your DNS is secured and by whom, explains why, and from
this build on it can change DNS settings, but only when you ask it to:
  - "Secure my DNS" on Home, or "Use Quad9" in DNS options, sets Quad9
    with encryption on your Wi-Fi and Ethernet connections. Windows asks
    for administrator approval first.
  - Your current settings are saved before a change and put back
    automatically if Windows stops reporting Internet access right
    after the change.
  - "Restore previous settings" and "Use Windows Defaults" undo a change.
  - DNS Guardian sets Quad9 and no other provider. If you prefer another,
    set it in Windows Settings; DNS Guardian still reports on it.
  - The settings you apply are Windows settings. They stay when the app
    is closed or uninstalled.
It also watches for changes while it runs:
  - A notification is shown when DNS stops being secured, when it is
    secured again, or when something else changes your secured DNS
    provider. Selecting it opens DNS Guardian. Turn notifications off
    under "Settings" if you prefer.
  - "History" lists the changes of DNS settings it has seen,
    on this PC only. It holds settings, never your lookups or websites.
  - It reports a change. It never puts a setting back by itself.
It is careful on work PCs and with VPNs:
  - If the PC appears to be run by an organization, or a VPN with its own
    DNS is active, "Secure my DNS" explains the risk and asks you to confirm
    first. Cancel is the default. Going back is never questioned.
It never changes DNS by itself. See BUILD-INFO.txt: only a package whose
"Helper" line says "native" is able to change DNS settings.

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
This removes the app and the test certificate. DNS settings you applied with
the app are Windows settings and stay in place, as does the folder
C:\ProgramData\AppThrive DNS Guardian (saved previous settings), which an administrator can delete. To return to automatic DNS,
choose "Use Windows Defaults" in the app before uninstalling, or afterwards go to
Windows Settings > Network & internet > your connection > DNS server
assignment > Edit > Automatic.

What to check
-------------
See docs/owner-acceptance-testing.md: one list per page of the app, and the lists
for the notification area, notifications, changing DNS and ending the app.
