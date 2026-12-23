# Notes for certification

The text for two Partner Center fields of every Store submission:

1. Submission options, "Why do you need the runFullTrust capability, and how will it be
   used in your product?": the section "Why the package needs full trust" below.
2. Additional Testing Information, "Notes for Certification": the section "Notes for
   certification" below.

Written 2026-12-11; revised 2026-12-12, when notifications when Quad9 blocks a name were
taken out of the release (`docs/product-decisions.md`, decision 122); revised 2026-12-21 by
the owner's direction that every submission says why the package declares full trust and
that it elevates only for specific actions, one change at a time.

The notes for certification below are sent with each update by `.github/workflows/store.yml`
from `docs/store/submission.json`, which carries the same words (`docs/releasing.md`,
"Microsoft Store update"); change both together. The full-trust answer is a Submission options
field the submission API does not carry: it is expected to stay as entered in Partner Center, copied
to each new submission (the first dry run confirms it).

## Why the package needs full trust

The field takes at most 500 characters, so it holds the short form; the notes below give the
detail.

---

DNS Guardian is a WinUI 3 desktop app. Full trust lets it read each adapter's DNS settings,
DNS policy and organization-join status, and start its own helper from the package.
Elevation is only for specific actions, one change at a time: only when the person presses a
DNS button does the app start DnsGuardian.ElevatedHelper.exe with runas. Windows prompts for
that one change; the helper makes it with values compiled in, saves the earlier settings,
and exits. Nothing elevates on its own.

---

## Notes for certification

---

DNS Guardian shows who answers this PC's DNS lookups and whether Windows is set to encrypt
them, and changes that Windows setting only when the person asks, one change at a time. It
is an independent app, not affiliated with Quad9.

**Why the package declares `runFullTrust`.** DNS Guardian is a WinUI 3 desktop app (Windows
App SDK) packaged as MSIX. It runs as a full-trust desktop process because it reads Windows
network configuration for every adapter (GetAdaptersAddresses, GetInterfaceDnsSettings),
the DNS policy values in the registry and whether the PC is joined to an organization
(NetGetAadJoinInformation), and because it starts its own helper program from the package
with the runas verb, which an app container cannot do.

**Elevation is only for specific actions, one change at a time.** The package has no service,
no driver and no allowElevation, and neither of its two programs has a manifest that asks
for elevation. Only when the person presses one of five buttons (Secure my DNS, labelled
Use Quad9 on the DNS options page; Turn off malware blocking; Turn on malware blocking; Use
Windows Defaults; Restore previous settings) does the app start DnsGuardian.ElevatedHelper.exe,
and Windows shows its prompt for that one
change. The helper accepts one request, from a closed list, over a one-time pipe and only
from the app's own program. It sets only DNS values compiled into it, automatic DNS, or the
settings it saved itself; it saves the earlier settings first, keeps or rolls back that one
change within 36 seconds, and exits. The next change needs a new click and a new prompt.
Nothing elevates at start, at sign-in, on a timer, after a network change or after an
update. Declining the prompt changes nothing, and the rest of the app works without
elevation: it still shows everything it shows.

**Changing the DNS setting** (the buttons `Secure my DNS`, `Turn off malware blocking`,
`Turn on malware blocking`, `Use Windows Defaults` and `Restore previous settings`; on the
DNS options page the first is labelled `Use Quad9` and the last `Restore`). Windows lets
only administrators
change a connection's DNS servers. The helper uses the documented function
`SetInterfaceDnsSettings`, on the active Wi-Fi and Ethernet connections, with values
compiled into it. It saves the earlier settings first and, as part of the same change,
puts them back if Windows stops reporting Internet access.

**To test it**

1. Start DNS Guardian from the Start menu. Home shows the state, for example
   `DNS Not Secured`.
2. Choose `Secure my DNS`. Approve the Windows prompt.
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
