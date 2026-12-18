# Notes for certification (draft)

For the "Notes for certification" field of the Store submission. A draft: the owner sends
it. Written 2026-12-11; revised 2026-12-12, when notifications when Quad9 blocks a name were
taken out of the release (`docs/product-decisions.md`, decision 122).

---

DNS Guardian shows who answers this PC's DNS lookups and whether Windows is set to encrypt
them, and changes that Windows setting when the person asks.

**The package declares one capability, `runFullTrust`.** It has no service, no driver and
no `allowElevation`. Neither of its two programs has a manifest that asks for elevation.

**One feature shows a Windows elevation prompt, only at the moment the person asks for
it.** It starts a small program from the package, `DnsGuardian.ElevatedHelper.exe`, with
the `runas` verb. Nothing elevates when the app starts, at sign-in, on a timer or after an
update. Without the prompt the app still shows everything it shows; only that feature does
not run.

**Changing the DNS setting** (the buttons `Use Quad9`, `Turn off malware blocking`,
`Turn on malware blocking`, `Use Windows Defaults` and `Restore previous settings`; the
last one is labelled `Restore` on the DNS options page). Windows lets only administrators
change a connection's DNS servers. The helper uses the documented function
`SetInterfaceDnsSettings`, on the active Wi-Fi and Ethernet connections, with values
compiled into it. It saves the earlier settings first and puts them back if Windows
stops reporting Internet access.

**To test it**

1. Start DNS Guardian from the Start menu. Home shows the state, for example
   `DNS Not Secured`.
2. Choose `Use Quad9`. Approve the Windows prompt.
3. Home shows `DNS Secured`. Windows Settings > Network & internet > your connection shows
   Quad9's servers with DNS over HTTPS.
4. To put things back, choose the link `DNS options` on Home. On that page choose `Restore`
   in the row `Your previous settings` (its name for a screen reader is
   `Restore previous settings`), or `Use Windows Defaults` in the row `Windows default`.
   Approve the prompt. `Turn off malware blocking`, in the row `Malware blocking`, is on the
   same page and shows the same prompt.

Declining the prompt changes nothing; the app says in one line that it was declined.

**Starts with Windows.** DNS Guardian turns `Start with Windows` on once, the first time it
starts, and its introduction on Home says so. It then only observes, in the notification
area; it changes no DNS setting and shows no prompt. The person turns it off with the switch
`Start with Windows` under `Preferences` (the link on Home), or in Windows Settings > Apps >
Startup. The app never turns it back on after the person turned it off.

**What stays after uninstalling.** DNS settings applied through the app are Windows
settings and stay; the app says so and offers to put the earlier ones back. A small file
with the earlier settings stays in `C:\ProgramData\AppThrive DNS Guardian`.

**Privacy.** The app has no account, no telemetry, no advertising and no server of its
own. The privacy statement lists every file it writes and every lookup it causes.

---

## What a reviewer needs explained (for the owner, not for the field)

- **Elevation at all.** Microsoft's packaging guidance says an app that needs elevation
  for any part of its functionality is not accepted. Changing the DNS setting (the five buttons above) is an optional
  part of an app that is useful without it, each prompt follows a click, and nothing
  auto-elevates.
  The question in `partner-center-question.md` was not sent (the owner's choice of
  2026-12-17): the submission itself tests whether this is accepted, so the notes above
  explain the helper plainly.
- **Not tested yet:** a Store-signed package (all tests used a sideloaded, test-signed
  one); Windows in S mode. For a standard user who types an administrator's password, and
  with Administrator Protection on, `Use Quad9` was seen to work once each on test PCs
  (acceptance run on build 0.1.1150.0, 2026-12-12); putting settings back was not looked at
  in those two cases.
