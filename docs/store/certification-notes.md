# Notes for certification

The text for two Partner Center fields of every Store submission:

1. Submission options, "Why do you need the runFullTrust capability, and how will it be
   used in your product?": the section "Why the package needs full trust" below.
2. Additional Testing Information, "Notes for Certification": the section "Notes for
   certification" below.

Written 2026-12-11; revised 2026-12-12, when notifications when Quad9 blocks a name were
taken out of the release (`docs/product-decisions.md`, decision 122); revised 2026-12-21 by
the owner's direction that every submission says why the package declares full trust and
that it elevates only for specific actions, one change at a time. Revised 2026-12-22 for the per-network Wi-Fi wording approved in the owner's plan: the helper sets DNS servers per Wi-Fi network, and test step 3 says where Windows shows it.

The notes for certification are in `docs/store/submission.json`; `.github/workflows/store.yml`
puts them in the update kit as `listing/notes-for-certification.txt`, to be pasted into Partner
Center (`docs/releasing.md`, "Microsoft Store update"). Change them there. The full-trust answer
is a Submission options field that is not part of the kit. Partner Center does not always carry
it into a new update: after a new package was uploaded on 2026-12-23 the field was once empty.
On every update, check it after the package upload and enter the section below when it is
empty or different.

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

The text of this field is in `docs/store/submission.json` (`notesForCertification`) and is
pasted with each update; it is not repeated here. It explains why the package declares
`runFullTrust`, that elevation is only for specific actions one change at a time, how
to reach and test each button, what stays after uninstalling, and privacy.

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
