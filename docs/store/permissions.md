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
| `windows.startupTask` | extension | Start with Windows | Lets the person have the app start at sign-in. Declared disabled. | It is the packaged way to start at sign-in; the alternatives (a Run key, a scheduled task) need writes the package does not make. | never by Windows; the person switches it on in Settings | the switch in Settings, Windows Settings > Apps > Startup, or uninstalling |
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
| `ReportHelperStatus` | administrator rights, used for nothing | Technical details, "Check administrator helper" | Shows whether this build of the helper would be able to act. | The only way to learn it is to run the helper elevated. | when the button is chosen | nothing is granted |
| `ApplyApprovedDnsProfile`, `UseAutomaticDns`, `RestorePreviousDnsSettings`, with `KeepAppliedChange` and `RollBackAppliedChange` | the right to change the DNS settings of a network connection (`SetInterfaceDnsSettings`) | `Use Quad9`, `Quad9 without malware blocking`, `Use automatic DNS`, `Restore previous settings` | Windows lets only administrators change a connection's DNS servers and encryption settings. | Windows offers no narrower right for it. The helper chooses the connections itself (active Wi-Fi and Ethernet) and sets only values compiled into it, "automatic", or what it saved itself. | each time one of the four is chosen | nothing stays granted; the settings are Windows settings and stay until changed |
| the same operations | writing one file in `C:\ProgramData\AppThrive DNS Guardian`, a folder only administrators can change | `Restore previous settings` | The settings before a change are saved so that they can be put back, where an ordinary program cannot alter them. | A place the user can write would let any program decide what "restore" sets. | with the change | the file stays, also after uninstalling (see below) |
| `AllowReadingDnsLookupEvents` | two access-control entries for one account in Windows' event tracing permissions (`EventAccessControl`) | "Get protection notifications when Quad9 blocks a malware site" | The app learns that a lookup ended in "no such name" from an event of the Windows DNS client. Windows lets only administrators, services and the group Performance Log Users read such events. | Tried on 2026-12-11: fewer rights do not work. The entries reach one tracing session identifier of DNS Guardian's own and the one provider `Microsoft-Windows-DNS-Client`; another session or provider stays refused. The account is not put into any group. | when the switch is turned on | `StopAllowingReadingDnsLookupEvents` |
| `StopAllowingReadingDnsLookupEvents` | removing those two entries (`EventAccessRemove`) | the same | Takes the permission away when the feature is switched off. | Removing the entries is refused to an unelevated program (tried the same day), so switching off shows a Windows prompt too. | when the switch is turned off | — |

### The permission to read DNS lookup events, exactly

- **Entry 1**, on the session identifier `285d2b29-2e00-4c51-a2c0-2a9c8d8d6704`: query the
  session, start it for reading as events arrive, switch providers on in it, read from it
  (`WMIGUID_QUERY`, `TRACELOG_CREATE_REALTIME`, `TRACELOG_GUID_ENABLE`,
  `TRACELOG_ACCESS_REALTIME`; together 0x4A1).
- **Entry 2**, on the provider `Microsoft-Windows-DNS-Client`
  (`1c95126e-7eea-49a9-a3fe-a378b03ddb4d`): switch this provider on
  (`TRACELOG_GUID_ENABLE`, 0x80).
- **For whom:** the person signed in to the session in which the Windows prompt was shown.
  The helper asks Windows for that account (`WTSQuerySessionInformation` for its own
  session); the request names none, and the helper does not use its own identity, which is
  another account when a different administrator's credentials are typed at the prompt or
  when Administrator Protection is on. Only a person's account is accepted, never a group.
  Seen: the right account when the same account approves the prompt. Not yet seen: the two
  other cases; they are steps of the acceptance checklist.
- **Where Windows keeps it:** `HKLM\SYSTEM\CurrentControlSet\Control\WMI\Security`, one value
  per identifier, changeable by administrators only. The helper also keeps the account
  identifiers in `dns-lookup-event-permission.json` in its administrator-only folder, so
  that one person's entries can be removed while another person of the same PC keeps theirs.
- **No sign-out is needed:** the entries work at once.
- **Other software's permissions:** if something else has already set permissions of its own
  on the provider, the helper changes nothing and says so.

### Who else can read the events while the feature is on

The entries are for an account, not for a program. While they exist, **every ordinary
desktop program running as that person** can start a session under DNS Guardian's
identifier, switch the DNS client provider on in it, and read which names are looked up on
the PC, by which process, with what result. That includes lookups of other people signed in
to the same PC and of Windows' own services. Documented Windows functions offer no way to
give the right to one program only.

Not tested: programs in an app container (Store apps that are not desktop programs) and
programs at low integrity. By how Windows checks access for an app container, the entries
should not reach them, because they are for the account and not for the container.

For comparison: without the feature, any program can already list the names in Windows' DNS
cache (`ipconfig /displaydns`). The events add the moment, the asking process, and names
that are not cached.

On a PC where the person is already an administrator who elevates programs, or a member of
Performance Log Users, their programs can read these events without the feature.

### Switching off

Switching off shows a Windows prompt, because removing the entries needs administrator
rights. The Settings page says so before the switch is touched. After approval both
registry values and the helper's note are gone, the tracing session is stopped, and Windows
holds nothing of the feature. If the prompt is declined, the feature stays on and says so.

## What stays after uninstalling

MSIX runs no code of the app at uninstall.

| What | When it stays | What it means | How to remove it |
|---|---|---|---|
| DNS settings applied through the app | always | They are Windows settings. | `Restore previous settings` or `Use automatic DNS` before uninstalling, or Windows Settings afterwards. |
| `C:\ProgramData\AppThrive DNS Guardian\previous-dns-settings.json` | after any DNS change made through the app | Holds DNS server addresses and encryption settings of this PC's connections; readable by administrators. | An administrator deletes the folder. |
| The two event-tracing entries and `dns-lookup-event-permission.json` | only when the app is uninstalled **while the feature is switched on** | The person's programs keep the right described above. | Switch the feature off before uninstalling. Afterwards: install the app again and switch the feature off, or an administrator deletes the two values named above from the registry key and the file. |

The Settings text names the approval at switch-off; `docs/privacy.md` names what stays.
