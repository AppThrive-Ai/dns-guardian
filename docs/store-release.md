# Microsoft Store Release Requirements

Microsoft Store distribution is a first-class goal.

Milestone 0 must validate:

- WinUI 3 + .NET 11 build;
- MSIX packaging;
- tray-oriented lifecycle;
- startup behavior;
- read-only native connectivity/DNS access;
- elevated helper architecture;
- install/update/uninstall behavior;
- capability declarations;
- restoration behavior;
- Store policy compatibility.

Declare only capabilities that are actually required by the implemented architecture.

## Milestone 0 findings

Validated: WinUI 3 + .NET 11 build, MSIX packaging, tray-oriented lifecycle, opt-in startup
task, unelevated connectivity and DNS reads, install and uninstall.

Capabilities declared: `runFullTrust` only. `allowElevation` is not declared because nothing
auto-elevates; the helper is started on demand with the `runas` verb. Every declaration and
every privileged operation is listed with its reason in `docs/store/permissions.md`, and a
test fails the build when the manifest and that list disagree (added 2026-12-11).

Open items for Store submission:

1. **Elevation.** Microsoft guidance says Store apps that require elevation for any part of
   their functionality are not accepted, while Windows Terminal uses the same on-demand
   pattern from the Store. This must be clarified with Microsoft before submission. Options
   and a recommendation are in `docs/feasibility-report.md`. The question for Microsoft is
   drafted in `docs/store/partner-center-question.md`, and what a tester needs is in
   `docs/store/certification-notes.md`.
2. **Uninstall.** MSIX cannot run code at uninstall, so applied DNS settings persist. The app
   must say so when a profile is applied and keep restoration prominent (Store policy 10.2.7).
3. **Supported methods.** Store policy 10.2.8 requires documented APIs and user consent for
   changing Windows settings. The design uses `SetInterfaceDnsSettings` after an explicit
   user action.
4. **Signing.** Sign our own executables before packing, not only the package.

## Milestone 9 preparation

Nothing here has been submitted. This section is what the owner needs in order to submit.

### What the package declares

Read from `src/DnsGuardian.App/Package.appxmanifest`.

| Declaration | Why it is needed |
|---|---|
| Capability `runFullTrust` | DNS Guardian is a desktop app: it reads network adapter and DNS settings through Windows functions, shows a notification-area icon, and starts its helper. This is the only capability declared. |
| Extension `windows.startupTask`, declared disabled | `Start with Windows` lets the app start at sign-in, in the notification area, where it only observes. The manifest declares it disabled; the app turns it on once at its first start, asking Windows as the switch in Preferences does (owner decision 169). Packaged desktop apps get no consent dialog from Windows for this (Microsoft's StartupTask page), so the listing and the notes for certification say it (policy 10.2.8). The user turns it off in Preferences or in Windows Settings > Apps > Startup, and the app never turns it back on. |
| Extension `windows.toastNotificationActivation` | Lets Windows hand a notification the user selected to the app, also one selected later in the notification center when the app is not running. Windows then starts the app, unelevated like any other start, and the app only opens its window. |
| Extension `windows.comServer`, one class, served by `DnsGuardian.App.exe` | The registration Windows needs for the line above: the class is the notification activator, its identifier is the app's own, and nothing else is served. |
| `uap10:PackageIntegrity` with content enforcement on | Windows checks that the package's files have not been changed. The elevated helper relies on being in a folder nobody but administrators can change. |
| Target `Windows.Desktop`, minimum version 10.0.22000.0 | Windows 11. |

Deliberately not declared:

- `allowElevation`. Nothing in the package elevates by itself. The helper's own manifest
  says `asInvoker`; the app starts it with the `runas` verb only for an action the user
  asked for, and Windows shows its approval prompt each time.
- Any network capability. A full-trust app does not need one. DNS Guardian opens no
  network connection of its own; its network contacts are lookups that Windows makes for
  it: one of Quad9's own name right after the user sets Quad9; one of Quad9's test name
  then, at the start of the app, on `Check again`, after a network or DNS change (only
  while the window is open, at most once in ten seconds, never on a timer); and with it, only
  when Quad9 did not answer and the router is asked first, one that asks the DNS service
  in use to name itself (RFC 9462). No third party is contacted (`docs/privacy.md`,
  "Every network contact DNS Guardian makes"; revised 2026-12-10).
- Any background task, service, driver, or protocol or file association.

The identity in the manifest (`Name="AppThrive.DnsGuardian"`,
`Publisher="CN=DNS Guardian Test Signing"`) is a test identity. A Store submission replaces
both with the values Partner Center assigns.

### The open question for Microsoft

Microsoft's guidance says apps that require elevation are not accepted in the Store, while
apps in the Store do start an elevated process on demand. DNS Guardian works without
elevation for everything except changing DNS. This needs an answer from Microsoft before
submission. The owner sends it; a draft follows.

> **Subject: Pre-submission question: packaged desktop app that starts an elevated helper only on user request**
>
> We are preparing a free, open-source Windows 11 desktop app for the Microsoft Store and
> would like to confirm that its design is acceptable before we submit.
>
> **What the app does.** It shows whether the PC's DNS is set up for encrypted lookups and
> by which provider. It reads this through documented Windows functions, unelevated. It has
> no account, no telemetry, no driver, no service and no background task. Its only network
> contacts are DNS lookups made by Windows: of Quad9's own name right after the user sets
> Quad9; of Quad9's documented test name then, when the app starts, when the user chooses
> Check again, and after a network or DNS change, only while its window is open, at most once
> in ten seconds and never on a timer; and with it, only if Quad9 did not answer and the router is asked
> first, one lookup that asks the DNS service already in use to name itself (RFC 9462).
> No third party is contacted.
>
> **Where elevation comes in.** When the user presses a button to change DNS settings (set
> a DNS-over-HTTPS provider with `Use Quad9`, change its malware blocking with `Turn off
> malware blocking`, go back to Windows' own DNS with `Use Windows Defaults`, or put the
> earlier settings back with `Restore previous settings`),
> the app starts a small helper executable from its own package with the `runas` verb.
> Windows shows the usual approval prompt. The helper performs that one operation through
> the documented `SetInterfaceDnsSettings` function and exits. If the user declines the
> prompt, nothing happens and the app keeps working.
>
> **What the package declares.** MSIX, `runFullTrust` only. `allowElevation` is not
> declared. The helper's manifest requests `asInvoker`, and the app's requests no
> elevation. Nothing elevates at
> install, at startup, or without a user action. A startup task is declared disabled in the
> manifest; the app turns it on once at its first start and says so. It only observes.
>
> **Our questions.**
>
> 1. Is a packaged app that is fully usable without elevation, and that starts an elevated
>    helper from its own package only on an explicit user action, acceptable under the
>    current Store policies?
> 2. If so, is there a declaration or a certification note you would like us to include?
> 3. Policy 10.2.8 asks for documented methods and user consent when changing Windows
>    settings. The change is made through `SetInterfaceDnsSettings` after the user presses
>    a button and approves the Windows prompt; the previous settings are saved and can be
>    restored from the app. Is that sufficient?
> 4. An MSIX package cannot run code at uninstall, so DNS settings the user applied stay in
>    place after uninstalling. The app says so when a setting is applied and on its Preferences page, and offers
>    `Restore previous settings` and `Use Windows Defaults`. Is that sufficient under policy
>    10.2.7, or do you expect something further?
>
> The source code is public and we can provide a test package.

If the answer to the first question is no, the options are in `docs/feasibility-report.md`.
That would change how the product is distributed and is a decision for the owner.

### Submission checklist

Owner actions unless marked otherwise.

- [ ] Send the question above and record the answer in this file.
- [ ] Reserve the app name in Partner Center. Copy the assigned identity name, publisher
      and publisher display name into the manifest for Store builds. Engineering: make this
      a build parameter, so the test identity stays the default. The same script passes
      `-p:DnsGuardianPublicPackage=true` (off by default; `-Release` of `build/New-TestPackage.ps1` already sets it), which removes the "Preview" subtitle
      from the title bar (policy 10.1.2); test builds keep it.
- [ ] Signing. The Store signs the submitted package. Releases outside the Store are signed
      through Azure Artifact Signing as APPTHRIVE.AI LLC (`docs/releasing.md`, "Release
      signing"). **A signing certificate or private key is never committed to the
      repository.** Not decided: whether the Store build is submitted as that signed package.
- [ ] Sign the executables inside the package, not only the package. Done for release
      packages (`build/New-TestPackage.ps1 -Release`). The Store signs only the package, so a
      Store build must have its programs signed the same way; how that build is made is not
      decided.
- [x] Choose the license. GNU General Public License, version 3 only (`GPL-3.0-only`), chosen by the owner on 2026-12-08. `LICENSE` is in the repository.
- [ ] Privacy policy at a public address. The text is `docs/privacy-policy.md` (drafted from `docs/privacy.md`, contact privacy@appthrive.ai). Its address is https://github.com/AppThrive-Ai/dns-guardian/blob/main/docs/privacy-policy.md, set in `PublishedAddresses.cs`; the page is on main and the repository is public, so it opens. Enter the same address in Partner Center. Keep it in step with `docs/privacy.md` whenever the app reads or sends something new.
- [ ] The sentence "DNS Guardian is not connected with Quad9" is still true. If any relationship has begun, change it in the app, the privacy page and the listing before this release.
- [ ] Publisher: legal name confirmed; identical in the package, the code signature, the Store listing and the About block. The publisher display name is `AppThrive.AI LLC` in every build, Store included (owner's choice), so Partner Center's publisher display name must read the same; the manifest's `PublisherDisplayName` is set to it.
- [ ] Partner Center account type: a **company account** for the publisher APPTHRIVE.AI LLC, the legal name Microsoft validated for the Azure Artifact Signing account `appthrive-cs`. The copyright line in `README.md` and the notices stays "AppThrive.Ai LLC" (decision 93). Store policy 10.14 requires one when a reasonable consumer would read the app's or publisher's name as a business, and "AppThrive" does. Opening it needs business verification, and some regions show a support contact on the Store page, so choose one the owner is willing to publish. Owner action; it comes with reserving the name above.
- [ ] Privacy policy written and published; address set in the app and in the listing. (The Store requires one for desktop apps: Store Policies 7.20, 10.5.1.)
- [x] Terms of use written (`docs/terms-of-use.md`); address set in `PublishedAddresses.cs` to the file's page in the repository. The repository is public; the page opens once the implementation branch reaches main.
- [ ] License agreement (EULA) written and published; address set in the app and in the listing. The app's address is set to the repository's `LICENSE` (GPL-3.0-only); the listing's is not yet.
- [x] Source code: licence chosen, licence file in the repository, repository public; address set (the repository page, in `PublishedAddresses.cs`).
- [x] The repository is public before the listing, the letter to Microsoft or the app says "open source". Private vulnerability reporting is on.
- [x] The package carries the notices and licence texts of the components in it that others wrote, and the app shows the notices, with links to where each component is published (the page Third-party licenses, reached from About; decisions 147, 153 and 155, 2026-12-14). When a component's version changes, `THIRD-PARTY-NOTICES.md` and the copies in `third-party-licenses` are read again.
- [ ] A lawyer has confirmed whether the licence notice needs an additional permission (GPL section 7) for the Windows App SDK and the .NET runtime, which Microsoft distributes under its own terms.
- [ ] The Microsoft Store's developer agreement allows the owner to list an app under GPL 3.0; the licence terms field of the listing points to the GPL.
- [ ] A contributor agreement exists before any outside contribution is merged.
- [ ] The README names an address for asking about other licence terms.
- [ ] `build/Assert-PublishedAddresses.ps1` passes. It fails while any of the four addresses of the About block (`src/DnsGuardian.Core/About/PublishedAddresses.cs`) is empty, and names the missing ones. No script builds the Store package yet; when one is written, this is its first step. Test packages do not run it.
- [ ] Age rating questionnaire. The app has no user-generated content, no purchases, no
      communication between users and no advertising.
- [ ] Screenshots: the main window in each of the six states (DNS Secured, DNS Partly Secured, DNS
      Not Secured, No Internet, DNS via VPN, DNS via Rule) where practical, `Details`,
      `DNS options`, and the notification-area menu, in light and dark themes.
- [ ] Store logos and tiles. Review the logos in `src/DnsGuardian.App/Assets` and replace
      them with final artwork where needed; only the 200% scale exists for most of them.
- [ ] Quad9 has been asked whether an app may rely on proto.on.quad9.net. Its FAQ documents the test for people and does not say it is meant for programs or that it will stay.
- [ ] Listing text (draft below) and support contact: the repository's issues page. The
      listing names Quad9 in its first sentence (policy 10.2.4) and says the app starts
      with Windows (policy 10.2.8).
- [ ] Notes for certification: explain the elevation prompt and how to reach it, that the
      app never changes DNS by itself, and how to restore settings.
- [ ] Run the Windows App Certification Kit on the Store package. Not yet done.
- [ ] Test install, upgrade over an older version, and uninstall of the Store-signed
      package on a clean PC.
- [ ] Test with Windows Administrator Protection turned on, and as a standard user. On test
      PCs `Use Quad9` was seen to work once in each case (acceptance run on build 0.1.1150.0,
      2026-12-12); nothing else was looked at (`docs/threat-model.md`).

### Draft listing text

Short description:

> See who answers your PC's DNS lookups and whether they are encrypted. Set Quad9 with one button, and undo it.

Description:

> DNS Guardian sets up and checks Quad9, a separate non-profit DNS service, for you: it shows,
> in plain words, whether Windows is set up to encrypt your DNS lookups and which provider
> answers them, and with one button it sets Quad9. It shows one of six states: DNS Secured, DNS
> Partly Secured, DNS Not Secured, No Internet, DNS via VPN, or DNS via Rule.
>
> If your DNS is not secured, one button sets Quad9 with encryption
> required. DNS Guardian is not connected with Quad9. Your previous settings are saved first. If Windows loses Internet access right
> after the change, DNS Guardian puts them back by itself. You can put them back yourself,
> or go back to automatic DNS. DNS Guardian sets Quad9 only; if you set another provider in Windows Settings, it
> still tells you whether your DNS is secured.
>
> DNS Guardian uses the encrypted DNS (DNS over HTTPS) built into Windows 11. It is not a VPN, a proxy or a
> filter, and your lookups never pass through it. It has no account, no ads and no
> telemetry. It makes no network connection of its own. Windows makes a test lookup for it
> right after you set Quad9, when it starts, after a network change, and when you choose
> Check again.
>
> It never changes your settings without being asked. It tells you when they change, and
> it never applies a setting again by itself. On guest Wi-Fi that needs sign-in, required
> encryption can stop the sign-in page from opening; `Use Windows Defaults` is there for
> that. On a PC that shows signs of a VPN or an organization it asks before setting Quad9.
>
> Changing DNS settings needs administrator approval; Windows asks you each time.
> Settings you apply stay in place after the app is closed or uninstalled. A small file with
> your earlier settings also stays in `C:\ProgramData\AppThrive DNS Guardian` after uninstalling;
> an administrator can delete that folder.
>
> DNS Guardian starts with Windows, from its first start, and waits in the notification
> area. It only observes there; it changes nothing and asks for nothing. You can turn that
> off under Preferences, or in Windows Settings > Apps > Startup.
>
> Free and open source.

### Still unknown

- Microsoft's answer on on-demand elevation.
- Whether certification accepts DNS settings that remain after uninstall, as explained.
- Behaviour with Windows Administrator Protection and for standard users.
- Whether the Store package needs changes for ARM64. Only x64 is built and tested.
- The license, the publisher identity, and the final name in the Store.

## Windows App Certification Kit, run of 2026-12-11

Kit 10.0.26100.9457, from the command line, against the installed, test-signed package
0.1.1150.0 on Windows 11
build 26320. Overall result: **WARNING**. 24 tests: 22 passed, 1 optional test failed, 1 warned.

That build still had an opt-in feature, notifications when Quad9 blocks a name, which was
taken out of the release on 2026-12-12 (`docs/product-decisions.md`, decision 122). The
findings below do not come from it: it started no other program than the same helper.

Passed, among others: App manifest, Special use capabilities, User account control run
level, Banned file analyzer, Private code signing, Branding, Registry checks, Debug
configuration, Windows Runtime metadata.

| Test | Result | What it says | Assessment |
|---|---|---|---|
| Blocked executables (optional; the check for Windows in S mode) | FAIL | `DnsGuardian.App.exe` refers to `ShellExecuteW`; `DnsGuardian.Windows.dll` to `Process.Start`; the .NET runtime and Windows App SDK files to `CreateProcessW` and `ShellExecuteExW`. It also lists letter sequences such as "cmd", "reg", "cdb" and "powershell" found inside .NET, WinUI, DirectML and ONNX Runtime files and inside one icon file. | The first part is true and by design: the app starts its own helper from the package with the `runas` verb and opens three fixed addresses through the Windows launcher. It starts no command interpreter and no script. The letter sequences are matches in files of Microsoft's runtimes and in image data, not references of ours.  It is the technical side of open item 1 and of S mode; a self-contained .NET app carries these runtime files whatever it does. |
| DPIAwarenessValidation | WARNING | "Failed to process the binary … DnsGuardian.App.exe." and "The app … is not DPI Aware." | The app's manifest declares `PerMonitorV2` (`src/DnsGuardian.App/app.manifest`), and the app was accepted at display scales of 100% to 150%. The kit could not read the program file, and its second sentence follows from that. Why it could not read it is not known. |

Not done by this run: a Store-signed package; Windows in S mode itself; the kit's tests on a
clean install of Windows, which it recommends. The report file was not kept in the
repository.

**The kit does not test S mode.** It ran on Windows 11 Pro. Two of its tests are file
scans that Microsoft describes as helping an app "run on Windows 10 S machines": "Archive
files usage", which passed, and "Blocked executables", which failed. Neither starts the app
under S mode. Microsoft's page on these tests says that optional tests "are informational
only and will not be used to evaluate your app during Microsoft Store onboarding", and
for this one: "If the flagged file(s) is part of your application, you may ignore the
warning." The helper is part of the application. Whether the app works on a PC in S mode
has not been tried.

**The kit's UAC test passed, and that does not settle open item 1.** The same page says
of it: "Ensures that the app is not requesting user account control at runtime" and "An
app cannot request admin elevation or UIAccess per Microsoft Store policy. Elevated
security permissions are not supported." The test reads the run level in the programs'
manifests, which ask for none. It does not see that the app starts its helper with the
`runas` verb when the person chooses an action. The sentence is the policy the question in
`docs/store/partner-center-question.md` is about.
