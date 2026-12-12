# Notes for certification (draft)

For the "Notes for certification" field of the Store submission. A draft: the owner sends
it. Written 2026-12-11 for the build that adds notifications when Quad9 blocks a name.

---

DNS Guardian shows who answers this PC's DNS lookups and whether Windows is set to encrypt
them, and changes that Windows setting when the person asks.

**The package declares one capability, `runFullTrust`.** It has no service, no driver and
no `allowElevation`. Neither of its two programs has a manifest that asks for elevation.

**Two features show a Windows elevation prompt, each only at the moment the person asks
for it.** Both start the same small program from the package,
`DnsGuardian.ElevatedHelper.exe`, with the `runas` verb. Nothing elevates when the app
starts, at sign-in, on a timer or after an update. Without the prompt the app still shows
everything it shows; only the two features below do not run.

1. **Changing the DNS setting** (`Use Quad9`, `Quad9 without malware blocking`,
   `Use automatic DNS`, `Restore previous settings`). Windows lets only administrators
   change a connection's DNS servers. The helper uses the documented function
   `SetInterfaceDnsSettings`, on the active Wi-Fi and Ethernet connections, with values
   compiled into it. It saves the earlier settings first and puts them back if Windows
   stops reporting Internet access.
2. **"Get protection notifications when Quad9 blocks a malware site"**, a switch on
   Settings that is **off by default**. Switching it on lets the signed-in person read one
   kind of event of the Windows DNS client, through the documented function
   `EventAccessControl`, for one tracing session of the app's own and the provider
   `Microsoft-Windows-DNS-Client`. Switching it off removes that again
   (`EventAccessRemove`) and shows a prompt too; the text beside the switch says so. The
   app then shows a notification when Quad9 blocks a name. No DNS traffic is captured and
   nothing leaves the PC, except one follow-up DNS question per blocked-looking name to
   the DNS service already in use.

**To test the first feature**

1. Start DNS Guardian from the Start menu. Home shows the state, for example
   `DNS Not Secured`.
2. Choose `Use Quad9`. Approve the Windows prompt.
3. Home shows `DNS Secured`. Windows Settings > Network & internet > your connection shows
   Quad9's servers with DNS over HTTPS.
4. Choose `DNS setting`, then `Your previous settings` or `Use automatic DNS`, and approve
   the prompt, to put things back.

**To test the second feature**

1. With `Use Quad9` in use (step 2 above), choose `Settings`.
2. Turn on "Get protection notifications when Quad9 blocks a malware site". Approve the
   Windows prompt. The line under the switch reads "On. You get a notification when Quad9
   blocks a name looked up on this PC."
3. Open Windows PowerShell and run `Resolve-DnsName isitblocked.org`. This is Quad9's own
   test name, which its malware-blocking service blocks; it is harmless. (A browser works
   too if its own "secure DNS" setting is off.)
4. Within a few seconds a notification appears: "Quad9 blocked a name" / "isitblocked.org
   was looked up on this PC. Quad9 blocked it as harmful." `History` in the app lists the
   name under "Blocked by Quad9".
5. Turn the switch off and approve the prompt. Nothing of the feature remains in Windows.

Declining any prompt changes nothing; the app says in one line that it was declined.

**What stays after uninstalling.** DNS settings applied through the app are Windows
settings and stay; the app says so and offers to put the earlier ones back. A small file
with the earlier settings stays in `C:\ProgramData\AppThrive DNS Guardian`. If the app is
uninstalled while the second feature is switched on, the permission it added stays until
an administrator removes it; the privacy statement says how.

**Privacy.** The app has no account, no telemetry, no advertising and no server of its
own. The privacy statement lists every file it writes and every lookup it causes.

---

## What a reviewer needs explained (for the owner, not for the field)

- **Elevation at all.** Microsoft's packaging guidance says an app that needs elevation
  for any part of its functionality is not accepted. Both features are optional parts of
  an app that is useful without them, each prompt follows a click, and nothing auto-elevates.
  Whether that is acceptable is the question in `partner-center-question.md`.
- **Why the second feature needs a prompt.** Reading the DNS client's events is reserved by
  Windows for administrators, services and Performance Log Users. The app asks for the
  narrowest grant that works instead of a service or group membership.
- **Why switching off prompts too.** Removing the grant needs the same rights as giving it.
- **Who else can use the grant.** It is for the account, so other desktop programs running
  as the same person can read the same events while the feature is on. The privacy
  statement and the Settings text say so. A reviewer who asks "does the app weaken the
  system" should be pointed to this openly.
- **Not tested yet:** a Store-signed package (all tests used a sideloaded, test-signed
  one); a standard user with another administrator's credentials; Administrator
  Protection; Windows in S mode.
