# Microsoft Store listing

The text and answers for each Partner Center field of the DNS Guardian listing, in the order
Partner Center asks for them. Every sentence describes what the app does in the release it
is submitted with; check it again whenever the app's behaviour or wording changes. The
listing names Quad9 in its first sentence (policy 10.2.4) and says that the app starts with
Windows (policy 10.2.8). By the owner's direction of 2026-12-21, the short description and
the first paragraph say that DNS Guardian is not affiliated with Quad9, and the description
says near its top that DNS settings change only when the person presses a button and
approves that one change.

## What is submitted from this repository

The description, product features, release notes, notes for certification and the ten
screenshots with their captions are in `docs/store/submission.json`, which
`.github/workflows/store.yml` collects into the update kit for each release
(`docs/releasing.md`, "Microsoft Store update"); they are not repeated here. Change them there. The other fields below are kept by
the Store from the last published submission.

## Product name

DNS Guardian

## Short description

> Set up Quad9's encrypted DNS on Windows 11 with one button, see in plain words whether your DNS lookups are encrypted and who answers them, and undo it at any time. Your DNS settings change only with your approval. Not affiliated with Quad9.

## Description

In `docs/store/submission.json`, field `description`.

## Product features

In `docs/store/submission.json`, field `features`.

## Screenshots and captions

Taken from a local build that shows states the PC is not in (`docs/architecture.md`,
"Screenshots of states the PC is not in"). The network names and addresses in them are the
build's simulated values (Wi-Fi, router 192.168.1.1), not this PC's. Its title bar is cropped out, so
each picture shows the window alone, with a margin on every side. Window at 125% display scale on a
1920 × 1080 picture.

| Picture | File in `docs/store/screenshots/` |
|---|---|
| DNS Secured, with the introduction | `01-dns-secured.png` |
| DNS Not Secured | `02-dns-not-secured.png` |
| DNS Partly Secured | `03-dns-partly-secured.png` |
| After Secure my DNS | `04-after-secure-my-dns.png` |
| DNS options | `05-dns-options.png` |
| Details | `06-details.png` |
| DNS via VPN | `07-dns-via-vpn.png` |
| DNS via Rule | `08-dns-via-rule.png` |
| No Internet | `09-no-internet.png` |
| DNS Secured, dark theme | `10-dns-secured-dark.png` |

The captions are the `caption` of each screenshot in `docs/store/submission.json`.

## Search terms

DNS, encrypted DNS, DNS over HTTPS, Quad9, DNS privacy, DoH, network privacy

## Category

Security, subcategory Personal security.

## Addresses and contacts

| Field | Value |
|---|---|
| Privacy policy (Properties) | https://github.com/AppThrive-Ai/dns-guardian/blob/main/docs/privacy-policy.md |
| Additional license terms | GNU General Public License, version 3 only (GPL-3.0-only): https://github.com/AppThrive-Ai/dns-guardian/blob/main/LICENSE |
| Copyright and trademark info | Copyright (C) 2026 AppThrive.Ai LLC. Licensed under GPL-3.0-only. |

Properties asks whether the product accesses, collects or transmits personal information;
the answer is yes, because the app reads details of the PC's network adapters
(`docs/privacy-policy.md`), and that answer is the one that takes the privacy policy
address. Partner Center's listing page has no website or support address field. The
support details on the Store page (address, support email, website and phone, as the EU
Digital Services Act requires) come from the company account. The app's About page links
the repository (https://github.com/AppThrive-Ai/dns-guardian), whose issues page is open for
questions.

## Pricing and availability

Free. All markets. No in-app purchases.

## Age rating questionnaire (IARC)

App category: utility. The answers, all no:

- Violence, fear, sexual content, nudity, crude humour, bad language: no.
- Drugs, alcohol, tobacco, gambling or simulated gambling: no.
- Users can interact or communicate with each other: no.
- Shares the user's location with other users: no.
- Digital purchases: no.
- Unrestricted Internet access, such as a web browser: no. The app has no browser of its
  own; its links open fixed pages (its own documents, Quad9's test page and a DNS provider's policy page) in the
  person's browser.
- Collects or shares personal information: no. It has no account, no telemetry and no
  server of its own (`docs/privacy-policy.md`).

## Notes for certification

The text is in `docs/store/certification-notes.md`.
