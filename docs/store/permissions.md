# Permissions and privileged operations

Everything DNS Guardian declares in its package or does with administrator rights, one row
each. The rule (owner, 2026-12-11): every privileged need is met with the narrowest
permission that works, each is asked for by a Windows prompt at the moment the person
asks for the feature, and nothing is added without the owner's sign-off.

A test (`PackageManifestPermissionsTests`) fails the build when the package manifest
declares a capability, an extension or a service account that is not in the first table,
or when the table lists one the manifest does not declare. Change this file in the same
change as the manifest.

## What the package manifest declares

| Declaration | Kind | Which feature | Why it is needed | Why nothing narrower works | When the person is prompted | How it is withdrawn |
|---|---|---|---|---|---|---|
| `runFullTrust` | restricted capability | the whole app | The app is a desktop program: it reads adapter and DNS settings through Win32 functions, shows an icon in the notification area and starts its helper. | A packaged desktop app cannot run without it; Microsoft's documentation says a medium-integrity app must declare it. | never; it grants no administrator rights | uninstalling the app |
| `windows.startupTask` | extension | Start with Windows | Lets the person have the app start at sign-in. Declared disabled in the manifest; the app turns it on once at its first start (owner decision 169), asking Windows as the switch `Start with Windows` in Preferences does, and the introduction on Home says so. Windows has the final say, and the app never turns it on again after the person turned it off. | It is the packaged way to start at sign-in; the alternatives (a Run key, a scheduled task) need writes the package does not make. | never by Windows; the person switches it on in Settings | the switch in Settings, Windows Settings > Apps > Startup, or uninstalling |
| `windows.toastNotificationActivation` | extension | notifications | Lets a selected notification open the app. | Required by Windows for a notification that does something when selected. | never | uninstalling |
| `windows.comServer` | extension | notifications | The activation above reaches the app through this class registration, which is private to the package. | It is the one registration `windows.toastNotificationActivation` needs. | never | uninstalling |

Not declared: `allowElevation` (nothing in the package elevates by itself), `packagedServices`
and `localSystemServices` (there is no service), any device capability, any service account.
Neither application manifest asks for elevation: the app's has no `requestedExecutionLevel`,
the helper's says `asInvoker`.

## What is done with administrator rights

All of it is done by one program, `DnsGuardian.ElevatedHelper.exe`, which is part of the
package. The unelevated app starts it with the `runas` verb, so Windows shows its prompt
each time; the helper's only argument is the name of a one-time pipe. A request names one
operation from a closed list and, for one operation, a profile compiled into the product.
It cannot carry an address, a path, an account, a command or a right. The helper acts only
when it runs elevated, is compiled ahead of time, and runs from a folder that only
administrators can change. It cannot tell who started it; the Windows prompt is the
boundary.

| Operation | The one permission it uses | Which feature | Why it is needed | Why nothing narrower works | When the person is prompted | How it is withdrawn |
|---|---|---|---|---|---|---|
| `ReportHelperStatus` | administrator rights, used for nothing | none: the button `Check administrator helper` was removed (decision 149) and nothing in the app asks for it now; the helper still answers it | Tells whether this build of the helper would be able to act. | The only way to learn it is to run the helper elevated. | never by the app | nothing is granted |
| `ApplyApprovedDnsProfile`, `UseAutomaticDns`, `RestorePreviousDnsSettings`, with `KeepAppliedChange` and `RollBackAppliedChange` | the right to change the DNS settings of a network connection (`SetInterfaceDnsSettings`) | `Secure my DNS` on Home and `Use Quad9` on the DNS options page, `Turn off malware blocking`, `Turn on malware blocking`, `Use Windows Defaults`, `Restore previous settings` (labelled `Restore` on the DNS options page) | Windows lets only administrators change a connection's DNS servers and encryption settings. | Windows offers no narrower right for it. The helper chooses the connections itself (active Wi-Fi and Ethernet) and sets only values compiled into it, "automatic", or what it saved itself. | each time one of the five is chosen | nothing stays granted; the settings are Windows settings and stay until changed |
| the same operations | writing one file in `C:\ProgramData\AppThrive DNS Guardian`, a folder only administrators can change | `Restore previous settings` | The settings before a change are saved so that they can be put back, where an ordinary program cannot alter them. | A place the user can write would let any program decide what "restore" sets. | with the change | the file stays, also after uninstalling (see below) |

## What stays after uninstalling

MSIX runs no code of the app at uninstall.

| What | When it stays | What it means | How to remove it |
|---|---|---|---|
| DNS settings applied through the app | always | They are Windows settings. | `Restore previous settings` or `Use Windows Defaults` before uninstalling, or Windows Settings afterwards. |
| `C:\ProgramData\AppThrive DNS Guardian\previous-dns-settings.json` | after any DNS change made through the app | Holds DNS server addresses and encryption settings of this PC's connections; readable by administrators. | An administrator deletes the folder. |
