# DNS Guardian privacy policy

Publisher: APPTHRIVE.AI LLC (AppThrive.AI), the publisher of DNS Guardian for Windows.
Contact: privacy@appthrive.ai

This policy says what DNS Guardian reads on your PC, what it keeps, who receives anything,
and what you can control. In short: DNS Guardian has no account, no advertising, no
analytics and no telemetry. It does not collect your DNS lookups, websites or browsing
history, and it sends nothing to AppThrive.

## What DNS Guardian is

DNS Guardian shows how your Windows PC resolves website names (DNS) and, when you choose,
sets your connections to use Quad9, a free public DNS service. DNS Guardian is not
connected with Quad9.

## What it reads

DNS Guardian reads settings of your PC. It never reads your traffic, and it has no proxy,
filter driver or packet capture.

- **Network settings:** for each network adapter, its name, its hardware description, its
  identifier in Windows, its DNS server addresses, the encryption setting of each, whether
  they were set by hand or supplied by the network, whether Windows reports it as a VPN or
  virtual network, and its default gateway address. The name of the Wi-Fi network you are
  connected to is read only to turn it into a one-way digest (SHA-256), so the app can tell you
  once that a network is new and can restore a Wi-Fi setting only on its own network. The name
  itself is not stored.
- **Connectivity:** whether Windows reports Internet access, as Windows reports it. DNS
  Guardian runs no connectivity test of its own.
- **Signs of an organization or VPN:** yes or no answers to whether the PC is joined to a
  domain or to Microsoft Entra ID, has a work or school account, is enrolled in device
  management, or has DNS policy or name-resolution rules. The names of the domain,
  organization and account are not read. Name-resolution rules are read with the names they
  cover and the DNS servers they use, because a VPN often sets them.
- **Windows settings:** whether the taskbar is light or dark (to draw its icon), and DNS
  policy values in the registry. DNS Guardian writes nothing to the registry.
- **Default browser:** the name of the app that opens web addresses, only to say where a
  link will open.
- **The hosts file, only while the page "How a lookup travels" is open:** the names it lists,
  to count them and to say whether it lists the example name. They stay in memory and are not
  stored, logged or sent anywhere.

## How it is used

These readings are shown in the window, used to tell you whether your DNS is secured, and
used to notice when DNS settings change. Windows shows notifications about changes on your
PC; nothing is sent anywhere to produce them. DNS settings are changed only when you choose
a button such as `Secure my DNS`; a reading or a network change never changes them. Windows asks
for administrator approval each time, and DNS Guardian saves your previous settings first
so they can be restored.

## What is stored, and how it is secured

DNS Guardian writes three files and nothing else. There is no log file and no crash report.

| File | Where | What it holds |
|---|---|---|
| `preferences.json` | The app's own data folder in your user profile | Your preferences (for example whether to show notifications) and short notes about what the app has already told you or changed. |
| `dns-change-history.json` | The same folder | The DNS settings last seen, and up to the 100 most recent changes noticed: time, the adapter's settings before and after, why the app looked, and who made the change if known. It also holds the names a name-resolution rule is for when the rule leads to no VPN. It holds no DNS lookups and no websites. For Wi-Fi networks it holds up to 200 one-way digests (SHA-256) of the saved names of the networks seen with Internet access, and each Wi-Fi connection's last digest; the names themselves are not stored. |
| `previous-dns-settings.json` | The `AppThrive DNS Guardian` folder under the computer-wide program data folder (usually `C:\ProgramData`) | The settings your connections had before the most recent change, so they can be put back. Only administrators can read or change this folder. For a Wi-Fi setting it also holds a one-way digest (SHA-256) of the network's name, not the name. |

DNS server addresses are settings and are stored. On a home network that is usually your
router; at work it can be an internal address, and a rule's names can name an internal
network. A digest is not a secret, though: Wi-Fi names are easy to guess, so someone who can
read these files and guesses a name can check whether that network is on the list. When
`Restore previous settings` waits for another Wi-Fi network, the app looks that network's name
up among the networks Windows saves and shows the name once in that result; it is not written
to any file. These files stay on your PC and are never uploaded. Each is written to a temporary
file first and then moved into place. The part of the app that changes DNS runs as a
separate helper, approved by Windows each time. It accepts only a fixed set of requests
from the app on the same PC and sets only values built into it, "automatic", or what it
saved itself.

## Who receives anything

DNS Guardian opens no network connection of its own and sends nothing to AppThrive. It
does not check for updates. Windows makes a few DNS lookups for it; each is an ordinary
lookup, made through whichever DNS servers your PC uses at the time:

- **Quad9** receives them when Quad9 is your DNS service: a lookup of Quad9's own server
  name after you choose `Secure my DNS` or `Use Quad9` on the DNS options page (to check the new
  servers answer), and a lookup of Quad9's test name, `proto.on.quad9.net`, which says how the lookup reached Quad9. The
  names are fixed in the program. The test lookup is made after you set Quad9, when you
  choose `Check again`, at the first reading after the app starts and after a network or
  DNS change, only while Windows reports normal Internet access and the app's window is
  open, at most once in ten seconds and never on a timer. Quad9 sees them as it sees any
  lookup, including your IP address. Quad9's own privacy policy applies to what it does
  with them.
- **Your current DNS service** (your router, Internet provider or VPN), if it is not Quad9,
  sees the lookup of Quad9's test name, and possibly one lookup of `_dns.resolver.arpa`,
  by which DNS Guardian asks it to name its own encrypted service.
- **Your web browser** contacts a website only if you select a link, such as Quad9's own
  check page, a DNS provider's policy page or a document link. That website then sees your visit
  as any website does.
  DNS Guardian does not make that request.

No lookup contains anything you typed or anything read from your PC. After you set a DNS
provider, Windows sends your lookups to it; that is the purpose of the setting.

## Your controls

- Turn notifications about DNS off in Preferences, and turn Start with Windows on or off
  in Preferences or Windows Settings.
- Use `Clear this list` on the History page to remove the list of changes.
- Use `Restore previous settings` or `Use Windows Defaults` to put your DNS settings back.
  They are Windows settings and stay as they are until you change them.
- Close the window and exit the app from the notification area at any time.
- Uninstall DNS Guardian to remove its preferences and history files. The file
  `previous-dns-settings.json` stays in the program data folder, because a packaged app
  cannot run code when it is uninstalled; an administrator can delete the
  `AppThrive DNS Guardian` folder.
- DNS Guardian holds no account and no identifier of you, so AppThrive holds no data about
  you to access or delete. Write to the contact below with any question.

## Children

DNS Guardian collects no personal information and has no accounts, so it does not knowingly
collect anything about children.

## Changes to this policy

When DNS Guardian reads or sends something new, this policy changes first, and the date
below changes with it.

Last updated: 2026-12-23

## Contact

Questions about privacy: privacy@appthrive.ai
