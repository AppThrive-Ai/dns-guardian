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
The draft is `docs/store/partner-center-question.md`, the only copy. It was not sent: the
owner chose not to ask Microsoft on 2026-12-17, and the Store submission is the test of the
administrator helper instead. No answer exists.

- A Microsoft staff member on Microsoft Q&A (July 2026) suggested asking
  reportapp@microsoft.com for pre-approval of `allowElevation`. This is forum advice, not
  policy, and it was not acted on.

If the answer to the first question is no, the options are in `docs/feasibility-report.md`.
That would change how the product is distributed and is a decision for the owner.

### Submission checklist

Owner actions unless marked otherwise.

- [ ] Not sent by the owner's choice on 2026-12-17; the Store submission tests the helper.
- [x] Reserve the app name in Partner Center (owner action; it needs the account below).
      Reserved on 2026-12-21: DNS Guardian, Store ID `9PCCX9SJX4HS`, Package/Identity/Name
      `AppThrive.Ai.DNSGuardian`, Package/Identity/Publisher
      `CN=13D6FD45-0426-4749-BDEC-CA414C1F7BA9`, publisher display name `AppThrive.Ai`.
      Then build the upload package with `build/New-StorePackage.ps1 -IdentityName <Package/Identity/Name>
      -Publisher <Package/Identity/Publisher> -BuildNumber <n>` (from an elevated PowerShell,
      which the kit needs). The identity parameters default to the test identity, which
      Partner Center refuses, so the script warns while they are not given. The script
      stamps the values into the manifest for that build only, sets the version to
      `1.0.<n>.0` (first part 1 or more, fourth part 0; `-MajorVersion` and `-MinorVersion`
      change the first two), and passes `-p:DnsGuardianPublicPackage=true`, which removes the
      "Preview" subtitle from the title bar (policy 10.1.2). Test builds keep it.
- [ ] Signing. The Store signs the submitted package. Releases outside the Store are signed
      through Azure Artifact Signing as APPTHRIVE.AI LLC (`docs/releasing.md`, "Release
      signing"). **A signing certificate or private key is never committed to the
      repository.** Not decided: whether the Store build is submitted as that signed package.
- [ ] Sign the executables inside the package, not only the package. Done for release
      packages (`build/New-TestPackage.ps1 -Release`). The Store signs only the package, so a
      Store build must have its programs signed the same way; how that build is made is not
      decided.
- [x] Choose the license. GNU General Public License, version 3 only (`GPL-3.0-only`), chosen by the owner on 2026-12-08. `LICENSE` is in the repository.
- [x] Privacy policy at a public address. The text is `docs/privacy-policy.md` (drafted from `docs/privacy.md`, contact privacy@appthrive.ai). Its address is https://github.com/AppThrive-Ai/dns-guardian/blob/main/docs/privacy-policy.md, set in `PublishedAddresses.cs`; the page is on main and the repository is public, so it opens. The same address is entered in Partner Center (Properties, 2026-12-21). Keep it in step with `docs/privacy.md` whenever the app reads or sends something new.
- [ ] The sentences "DNS Guardian is not connected with Quad9" (the app and the privacy page) and "not affiliated with Quad9" (the line of the listing's description that names Quad9, by the owner's directions of 2026-12-21 and 2026-12-22) are still true. If any relationship has begun, change them in the app, the privacy page and the listing before this release.
- [ ] Publisher: legal name confirmed; identical in the package, the code signature, the Store listing and the About block. The Store package's publisher display name is `AppThrive.Ai`, the publisher name the Partner Center company account was registered with (owner's choice of 2026-12-17, replacing `AppThrive.AI` of 2026-12-16), and must read the same as that account's publisher name, letter for letter; `build/New-StorePackage.ps1` stamps it (`-PublisherDisplayName`). Other builds keep `AppThrive.AI LLC` from the manifest, so About shows the shorter name only in the Store build.
- [x] Partner Center account type: a **company account** for the publisher APPTHRIVE.AI LLC, the legal name Microsoft validated for the Azure Artifact Signing account `appthrive-cs`. The copyright line in `README.md` and the notices stays "AppThrive.Ai LLC" (decision 93). Store policy 10.14 requires one when a reasonable consumer would read the app's or publisher's name as a business, and "AppThrive" does. Opening it needs business verification, and some regions show a support contact on the Store page, so choose one the owner is willing to publish. Owner action; it comes with reserving the name above. Done: Microsoft verified the company account (email, business and employment) by 2026-12-21; company name AppThrive.Ai LLC, publisher name AppThrive.Ai. The Store page's support details (address, support email, website and phone, as the EU Digital Services Act requires) come from this account.
- [x] Privacy policy written and published; address set in the app and in the listing. (The Store requires one for desktop apps: Store Policies 7.20, 10.5.1.)
- [x] Terms of use written (`docs/terms-of-use.md`); address set in `PublishedAddresses.cs` to the file's page in the repository. The repository is public; the page opens once the implementation branch reaches main.
- [x] License agreement (EULA) written and published; address set in the app and in the listing. The app's address is set to the repository's `LICENSE` (GPL-3.0-only); the listing's Additional license terms field names the same address (2026-12-21).
- [x] Source code: licence chosen, licence file in the repository, repository public; address set (the repository page, in `PublishedAddresses.cs`).
- [x] The repository is public before the listing, the letter to Microsoft or the app says "open source". Private vulnerability reporting is on.
- [x] The package carries the notices and licence texts of the components in it that others wrote, and the app shows the notices, with links to where each component is published (the page Third-party licenses, reached from About; decisions 147, 153 and 155, 2026-12-14). When a component's version changes, `THIRD-PARTY-NOTICES.md` and the copies in `third-party-licenses` are read again.
- [ ] A lawyer has confirmed whether the licence notice needs an additional permission (GPL section 7) for the Windows App SDK and the .NET runtime, which Microsoft distributes under its own terms.
- [ ] The Microsoft Store's developer agreement allows the owner to list an app under GPL 3.0; the licence terms field of the listing points to the GPL.
- [ ] A contributor agreement exists before any outside contribution is merged.
- [ ] The README names an address for asking about other licence terms.
- [x] `build/Assert-PublishedAddresses.ps1` passes (2026-12-21, as the first step of the Store package build). It fails while any of the four addresses of the About block (`src/DnsGuardian.Core/About/PublishedAddresses.cs`) is empty, and names the missing ones. It is the first step of `build/New-StorePackage.ps1`. Test packages do not run it.
- [x] Age rating questionnaire. The app has no user-generated content, no purchases, no
      communication between users and no advertising. Answered on 2026-12-21 (all no, as in
      `docs/store/listing.md`): IARC 3+, ESRB Everyone, PEGI 3, USK Everyone.
- [ ] Screenshots: the main window in each of the six states (DNS Secured, DNS Partly Secured, DNS
      Not Secured, No Internet, DNS via VPN, DNS via Rule) where practical, `Details`,
      `DNS options`, and the notification-area menu, in light and dark themes. The ten
      submitted on 2026-12-21 showed `Use Quad9` on Home. Ten retaken ones
      (`docs/store/screenshots/`), which show `Secure my DNS` (decision 180), were entered
      for Submission 2 on 2026-12-23 (Store policy 10.1, decision 171). None shows the
      notification-area menu, and `06-details.png` cuts off the last row of `Details`.
      `07-dns-via-vpn.png` and `08-dns-via-rule.png` were retaken on 2026-12-27 to show
      the wording of decision 182, which no longer says Windows asks a VPN or a rule
      first, and their captions were reworded to match; they go with the next submission.
      Pictures 01 to 04, 09 and 10 were retaken on 2026-12-27 from the screenshot build of
      main, so Home's footer shows `How a lookup travels` beside `DNS options` and
      `Preferences`; they go with the next submission. `06-details.png` has not been checked
      against the Preference row that Details gained (46adda8).
      Take them with `build/New-ScreenshotPictures.ps1` (Windows PowerShell), which takes the
      scenes of `build/store-scenes.json` from a screenshot copy and removes it again. It does
      not picture the notification-area menu.
- [ ] Store logos and tiles. Review the logos in `src/DnsGuardian.App/Assets` and replace
      them with final artwork where needed; only the 200% scale exists for most of them.
- [ ] Quad9 has been asked whether an app may rely on proto.on.quad9.net. Its FAQ documents the test for people and does not say it is meant for programs or that it will stay.
- [x] Listing text (`docs/store/listing.md`). The listing names Quad9 once, near the top of
      the description, as the service the button sets (policy 10.2.4; reworded around the
      three things the app checks by the owner's direction of 2026-12-22), and says the app
      starts with Windows (policy 10.2.8). Entered in Partner Center on 2026-12-21, and the
      reworded text on 2026-12-23 (Submission 2). Partner
      Center's listing page has no support address field; the support details come from the
      company account (above).
- [x] Notes for certification (`docs/store/certification-notes.md`), entered in Partner Center on 2026-12-21: explain the elevation
      prompt and how to reach it, that the app never changes DNS by itself, and how to
      restore settings; and, in the runFullTrust field, why the package declares full trust
      and that it elevates only for specific actions, one change at a time (owner's
      direction of 2026-12-21).
- [ ] Run the Windows App Certification Kit on the Store package. `build/New-StorePackage.ps1` runs it after building and writes the result under "Run on the Store package" below. Not yet run: the kit needs an elevated PowerShell. Microsoft's certification of submission 1 runs its own checks.
- [ ] Test install, upgrade over an older version, and uninstall of the Store-signed
      package on a clean PC.
- [ ] Test with Windows Administrator Protection turned on, and as a standard user. On test
      PCs `Use Quad9` was seen to work once in each case (acceptance run on build 0.1.1150.0,
      2026-12-12); nothing else was looked at (`docs/threat-model.md`).

### Submission 1

Sent for certification on 2026-12-21: `DnsGuardian_1.0.5004.0_x64.msix` (version 1.0.5004.0,
x64, built by `build/New-StorePackage.ps1 -BuildNumber 5004` from the same code as release
v0.9.1, SHA-256 `3F352B02257C1CBF73C2EBD194D37A66006949FF19CBD4CB094E78DBB3BBBD71`). Free in
all markets; category Security, subcategory Personal security. Publishing is held until the
owner selects Publish now in Partner Center after certification passes. It was certified and
published on 2026-12-22 (from 19:14 UTC), and was live in the Store until Submission 2
replaced it.

### Submission 2

First sent for certification by hand on 2026-12-23 (UTC), before release v0.9.2 existed. It
carried the same package as Submission 1 (1.0.5004.0), Submission 1's description, features
and ten screenshots, and no release notes, with publishing held for Publish now. It passed
certification and was cancelled the same day, before publishing, so that it returned to a
draft. That draft was updated from the v0.9.2 store-update-kit and then deleted by mistake
before it was sent; Submission 1 stayed live and unchanged.

A new draft, again numbered Submission 2, was started from the live submission the same day
and filled from the same kit: `DnsGuardian_1.0.5005.0_x64.msix` (version 1.0.5005.0, x64,
built by the workflow "Prepare the Microsoft Store update" from tag v0.9.2, SHA-256
`7B1327137542DA9AE368C100B643A20FE20EA6ABAD14637965078F4687655E5A`), the reworded
description, features and release notes, the short description of `docs/store/listing.md`,
and the ten retaken screenshots with their captions. After the package upload, the
full-trust answer was entered again from `docs/store/certification-notes.md`. Publishing was
held for Publish now. Sent for certification and certified on 2026-12-23 (UTC); published,
and live in the Store as 1.0.5005.0, on 2026-12-24 (from 02:50 UTC).

### Listing text

The text for the fields of the listing and the age rating answers are in
`docs/store/listing.md`. The description, features, release notes, notes for certification and
screenshot captions are in `docs/store/submission.json`, which the Store update kit is made from.

### Still unknown

- Microsoft's answer on on-demand elevation: Submission 1 (2026-12-21) passed certification and is
  live (2026-12-22).
- Whether certification accepts DNS settings that remain after uninstall, as explained.
- Behaviour with Windows Administrator Protection and for standard users.
- Whether the Store package needs changes for ARM64. Only x64 is built and tested.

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

<!-- store-package-kit-run:begin -->
### Run on the Store package

Not run yet. `build/New-StorePackage.ps1` replaces this section with the kit's result.
<!-- store-package-kit-run:end -->
