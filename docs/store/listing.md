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

Since the Store pipeline (`docs/releasing.md`, "Microsoft Store update"), the description,
features, release notes, notes for certification and screenshot captions below are sent by
`.github/workflows/store.yml` from `docs/store/submission.json`, with the ten screenshot
files it names. Change both together: `build/Test-StoreSubmission.ps1` fails when the
description, features, captions or notes for certification differ. The other fields of this
document are kept by the Store from the last published submission.

## Product name

DNS Guardian

## Short description

> Set up Quad9's encrypted DNS on Windows 11 with one button, see in plain words whether your DNS lookups are encrypted and who answers them, and undo it at any time. Your DNS settings change only with your approval. Not affiliated with Quad9.

## Description

> DNS Guardian sets up and checks Quad9, a separate non-profit DNS service, for you: it shows,
> in plain words, whether Windows is set up to encrypt your DNS lookups and which provider
> answers them, and with one button it sets Quad9. DNS Guardian is an independent app; it is
> not affiliated with Quad9.
>
> You stay in control of your DNS settings. DNS Guardian changes them only when you press a
> button such as Secure my DNS, and Windows then asks for your administrator approval for that
> one change. If you decline, nothing changes. At all other times it only reads your DNS
> settings and shows them.
>
> Every website you visit starts with a DNS lookup of its name. When those lookups are not
> encrypted, whoever runs the network you are on, and possibly your Internet provider, can
> see which websites you look up. Windows 11 can encrypt them (DNS over HTTPS), but the
> setting is several pages deep. DNS Guardian shows the path a lookup takes, from this PC
> through your router to the DNS service, and marks where it can be read.
>
> It shows one of six states: DNS Secured, DNS Partly Secured, DNS Not Secured, No Internet,
> DNS via VPN, or DNS via Rule.
>
> If your DNS is not secured, one button sets Quad9 with encryption required. Your previous
> settings are saved first. If Windows loses Internet access right after the change, DNS
> Guardian puts them back as part of that same change. You can put them back yourself, or go
> back to automatic DNS. DNS Guardian sets Quad9 only; if you set another provider in
> Windows Settings, it still tells you whether your DNS is secured.
>
> DNS Guardian uses the encrypted DNS built into Windows 11. It is not a VPN, a proxy or a
> filter, and your lookups never pass through it. It has no account, no ads and no
> telemetry. It makes no network connection of its own. Windows makes a test lookup for it
> right after you set Quad9, when it starts, after a network change, and when you choose
> Check again.
>
> It tells you when your DNS settings change, and it never applies a setting again by
> itself. On guest Wi-Fi that needs sign-in, required encryption can stop the sign-in page
> from opening; Use Windows Defaults is there for that. On a PC that shows signs of a VPN or an organization it asks before setting Quad9.
>
> Settings you apply stay in place after the app is closed or uninstalled. A small file with
> your earlier settings also stays in C:\ProgramData\AppThrive DNS Guardian after
> uninstalling; an administrator can delete that folder.
>
> DNS Guardian starts with Windows, from its first start, and waits in the notification
> area. It only observes there; it changes nothing and asks for nothing. You can turn that
> off under Preferences, or in Windows Settings > Apps > Startup.
>
> Free and open source.

## Product features

1. Shows in plain words whether your DNS lookups are encrypted, and which service answers them.
2. Draws the path a lookup takes, from this PC through your router to the DNS service, and marks where it can be read.
3. Sets Quad9 with encryption required (DNS over HTTPS) with one button. Nothing changes until you press it, and Windows asks for your approval for that one change.
4. Saves your earlier settings first. Put them back, or go back to Windows' own DNS, at any time.
5. Puts your earlier settings back, as part of the same change, if Windows loses Internet access right after it.
6. Tells you when your DNS settings change, and never changes them back by itself.
7. No account, no ads, no telemetry and no network connection of its own.
8. Free and open source under the GNU General Public License, version 3.

## Screenshots and captions

Taken from a local build that shows states the PC is not in (`docs/architecture.md`,
"Screenshots of states the PC is not in"). Its title bar reads "Simulated", so the pictures
show the window below the title bar. Window at 125% display scale on a 1366 × 768 picture.

| Picture | Caption |
|---|---|
| DNS Secured, with the introduction | Lookups go to Quad9, encrypted, all the way from this PC. |
| DNS Not Secured | Unencrypted lookups can be read by whoever runs the network. One button sets Quad9. |
| DNS Partly Secured | Encrypted, but Windows may fall back to unencrypted DNS. |
| After Secure my DNS | Quad9 is set. Your earlier settings are saved and one button puts them back. |
| DNS options | Every change is yours to make, and Windows asks for approval first. |
| Details | The settings Windows holds for each connection, in plain words. |
| DNS via VPN | When a VPN answers first, DNS Guardian says so. |
| DNS via Rule | When a rule sends lookups elsewhere first, DNS Guardian says so. |
| No Internet | Without Internet access, DNS Guardian waits and checks again by itself. |
| DNS Secured, dark theme | Light and dark, as Windows is set. |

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
  own; its links open fixed pages (its own documents and Quad9's test page) in the
  person's browser.
- Collects or shares personal information: no. It has no account, no telemetry and no
  server of its own (`docs/privacy-policy.md`).

## Notes for certification

The text is in `docs/store/certification-notes.md`.
