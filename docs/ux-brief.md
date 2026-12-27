# UX brief and visual system

Status: approved by the owner on 2026-12-07 for implementation. This brief describes the
app as built on branch `ux/implementation` at build 0.1.1208.0, with the changes of
decision 171 (Home as one card, in plainer words) and decision 172 (the path lit, with tokens, drawn in) on top; where a section below says Home has
a status row, a card for the action, and cards for DNS options and About, decision 171 is the
later word. The sections on pages other than Home are as built.
This work changes presentation and flow only. It adds no feature, no network contact, no
telemetry, and no change to when DNS is modified. (Revised 2026-12-10 by the owner:
requests 9 to 11 added features, and request 11 added network contacts, the lookups of
the test "Ask Quad9"; section 6, decisions 45 to 48. Still no telemetry and no change to
when DNS is modified.)

Mockups: https://claude.ai/artifact/3E29whXiNMUUooFz8Npc1X

## 1. UX brief

### User

One person in three moments. They install the app themselves.

| Moment | How often | Question | Served by |
|---|---|---|---|
| The glance | Daily, two seconds | Am I still private? | Tray icon, tooltip, tray menu, notification |
| The look | Occasional, after a trigger | What changed, and why? | Home |
| The inspection | Rare | Which adapters and servers exactly? | Details |

#### Two people (revised 2026-12-08)

The three moments say where things go. These two people say how it must feel, and what must be true.

**Status of this model.** These are proto-personas: our assumptions, not researched segments. No research-backed persona set exists for this kind of product, and practice accepts assumption-based personas for a very small team as long as they are labelled as such ([Laubheimer, 2020, Nielsen Norman Group](https://www.nngroup.com/articles/persona-types/), *extract*; [GOV.UK Service Manual, 2017](https://www.gov.uk/service-manual/user-research/start-by-learning-user-needs), *extract*).

| | The curious user | The investigator |
|---|---|---|
| Role | **The target.** Decides the form: what is on each screen, in which words, with how many choices. | **The gatekeeper.** Decides the truth: what the app may claim and what it may do. |
| Knows | Not what DNS is. Installed the app because someone recommended it. | What DNS and encrypted DNS are. May run a VPN or their own provider. |
| Asks | "Am I fine? What should I do?" | "What exactly is set, and what will this app change?" |
| Worries about | Breaking the Internet. Approving something they do not understand. | An app changing network settings without their say. Vague or overstated claims. |
| Comfortable when | There is one clear action, it says what they gain, and it can be undone. | Every claim can be checked, nothing happens silently, and nothing is said in two ways. |
| Lives in | The glance and the look: tray and Home. | The look and the inspection: Details, History, Technical details. Also the README, the privacy page, the Store listing and the registry. |

**Why the curious user is the target.**

- Most people are at this end. In the main study of encrypted DNS settings, 73% of 184 US participants had heard of DNS and fewer than 18% could describe what it does ([Nisenoff, Sharma and Feamster, 2023, USENIX Security](https://arxiv.org/pdf/2208.04991); one study, not a population estimate).
- An interface has one primary persona; designing for two produces two interfaces ([Cooper, 1999, *The Inmates Are Running the Asylum*, p. 137](https://andymatuschak.org/tat/refs/Cooper-InmatesAsylum.pdf); the originator's experience, not a measured result).
- Advice people do not understand is "largely ignored because it wasn't understood" ([Wash, 2010, SOUPS; 33 interviews](https://www.rickwash.com/papers/rwash-homesec-soups10-final.pdf)).
- Technical knowledge does not make the other end more accurate. In the same DNS study, "no participant entered a custom DNS resolver that would have resulted in their queries being encrypted" ([Nisenoff, Sharma and Feamster, 2023](https://arxiv.org/pdf/2208.04991)).

**Why the investigator is the gatekeeper, although few users are one.**

- The investigator is a role held by a chain of people: the technically confident user, the helper who recommends the app, the Store reviewer, the antivirus analyst, the security researcher. **Our judgement**, drawn from the sources below.
- Their verdict reaches every user without that user being asked. Microsoft's criteria flag software with "Poor industry reputation: Trusted security providers detect this software" ([Microsoft, "How Microsoft identifies malware and potentially unwanted applications", updated 2026-09-10](https://learn.microsoft.com/en-us/defender-xdr/criteria)). AppEsteem states that an app on its list "can be blocked or removed without the consumer ever being prompted" ([AppEsteem, 2026-08-13](https://appesteem.com/llms-full.txt)).
- Ordinary users cannot check the claims themselves, so they depend on that verdict. Researchers who measured VPN apps found that "only a marginal number of VPN users have publicly raised any security and privacy concerns in their app reviews" ([Ikram et al., 2016, ACM IMC](https://research.csiro.au/isp/wp-content/uploads/sites/106/2016/08/paper-1.pdf)), and that "the vast majority of users have limited means to verify" a provider's claims ([Khan et al., 2018, ACM IMC](https://par.nsf.gov/servlets/purl/10100952)).
- The criteria are pass or fail. Microsoft classifies software that "doesn't fully demonstrate these behaviors" ([Microsoft criteria page, "Unwanted software"](https://learn.microsoft.com/en-us/defender-xdr/criteria)). AppEsteem certifies only apps "compliant with all" its requirements ([AppEsteem](https://appesteem.com/), *extract*).
- The category is one reviewers already distrust. Microsoft lists "DNS manipulation: Tampering with DNS settings to redirect traffic or block security updates" as an example of tampering software ([Microsoft criteria page, "Tampering software"](https://learn.microsoft.com/en-us/defender-xdr/criteria)).
- Products have been penalised for a privacy or security word that the behaviour only partly supported, for example "end-to-end encryption" ([US Federal Trade Commission on Zoom, 9 November 2020](https://www.ftc.gov/news-events/news/press-releases/2020/11/ftc-requires-zoom-enhance-its-security-practices-part-settlement), *extract*) and the sale of browsing data by an antivirus vendor ([US Federal Trade Commission on Avast, 22 February 2024](https://www.ftc.gov/news-events/news/press-releases/2024/02/ftc-order-will-ban-avast-selling-browsing-data-advertising-purposes-require-it-pay-165-million-over), *extract*).

**Our rule: the curious user decides the form, the investigator decides the truth.**

1. **Plain is the default voice.** Tray, notifications, Home and the sentence beside each action use everyday words. The gatekeepers' own rules ask for this: Google requires "clear and straightforward language" that "a typical user will see and understand" ([Google, Unwanted Software Policy](https://www.google.com/about/unwanted-software-policy.html); [Google, Software Principles](https://www.google.com/about/software-principles.html)); the Microsoft Store requires that "The value proposition of your product must be clear during the first run experience" ([Microsoft Store Policies 7.20, 10.1.1](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies)). People shown "secure DNS" recognised the benefit more often than people shown "DNS over HTTPS" ([Nisenoff, Sharma and Feamster, 2023](https://arxiv.org/pdf/2208.04991)).
2. **A sentence is never wrong for being simple.** The gatekeeper checks three things only: is it true of what the app can observe or do; does it promise more than that; is the precise version one step away.
3. **Plain wording may say less than the precise truth, never more.** Leaving out a protocol name or an address is fine. Leading the reader to expect something an expert would deny is not. An unqualified absolute is read as covering everything ([UK Advertising Standards Authority ruling A22-1168156, 11 January 2023](https://www.asa.org.uk/rulings/nordvpn-sa-a22-1168156-nordvpn-sa.html)), and a presentation can deceive "even if the information is factually correct" ([Directive 2005/29/EC, Article 6(1)](https://eur-lex.europa.eu/legal-content/EN/TXT/HTML/?uri=CELEX:02005L0029-20220528)).
4. **Each plain phrase has one precise term behind it, shown one step down, and each fact is said the same way everywhere:** in the app, the README, the privacy page and the Store listing. **Our rule.**
5. **Four limits are always within one step of any claim that DNS is secured:** the provider that answers the lookups still sees them ([RFC 9076, section 6.1.4.1](https://www.rfc-editor.org/rfc/rfc9076.txt)); encryption does not check that answers are genuine ([RFC 8484, section 8.1](https://www.rfc-editor.org/rfc/rfc8484.txt)); with fallback allowed, Windows gives no notice when lookups switch to unencrypted ([Microsoft Learn, "Secure DNS Client over HTTPS (DoH)", updated 2026-10-12](https://learn.microsoft.com/en-us/windows-server/networking/dns/doh-client-support); the page is written for Windows Server); the app reports settings, and says how one test lookup left the PC only where Windows reports it, never as proof about the others.
6. **What a provider does is the provider's statement, not ours.** We write "Quad9 states that…". None of the large public providers claims "no logs" without qualification ([Quad9 policy, 24 June 2026](https://quad9.net/privacy/policy/), *extract*).
7. **Behaviour has no plain version.** Every change to a Windows setting is the stated purpose of the control the user chose, is explained on screen before the Windows prompt, shows its result, and can be undone; what stays after removal is said in the app. Sources: "You are required to use supported methods and must obtain user consent to change any user's Windows settings" ([Microsoft Store Policies 7.20, 10.2.8](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies)); "Programs that modify a system's settings must clearly disclose what has changed and how the user can undo it" ([Google, Unwanted Software Policy](https://www.google.com/about/unwanted-software-policy.html)); AppEsteem ACR-007 and ACR-123 ([AppEsteem requirements, read 2026-12-08](https://customer.appesteem.com/api/hints?req=Certification&minbar=n)).
8. **Nothing is hidden.** Every network contact, stored file and background activity is stated in the app or one step from it, in words a packet capture would confirm. Source: "You must be notified about what is happening on your device, including what software does and whether it's active" ([Microsoft criteria page, "Lack of choice"](https://learn.microsoft.com/en-us/defender-xdr/criteria)).
9. **No alarm.** The state is reported, never dramatised. Source: "Display claims in an alarming manner" is a criterion for unwanted software ([Microsoft criteria page, "Lack of choice"](https://learn.microsoft.com/en-us/defender-xdr/criteria)); AppEsteem's tester note fails status words such as "problems" and "errors" "automatically, regardless of context or tone" ([AppEsteem requirements, ACR-003](https://customer.appesteem.com/api/hints?req=Certification&minbar=n)).

**What this model leaves out, on purpose.**

- **They may be one person.** The same person plausibly moves from the first mode to the second when something looks wrong. **Assumption**, consistent with the brief's "one person in three moments".
- **The middle is large.** 36% of participants in the DNS study believed they understood DNS, and fewer than half of those asked could describe it ([Nisenoff, Sharma and Feamster, 2023](https://arxiv.org/pdf/2208.04991)). The two-level rule serves them without a third persona. **Assumption.**
- **Motivation is a separate question from knowledge.** We assume both people want their DNS secured; that is untested. Knowledge and motivation are treated as separate dimensions in the persona research ([Weber, 2010, University of Waterloo thesis, sections 4.4 and 8.2](https://cs.uwaterloo.ca/~dberry/FTP_SITE/students.theses/janna.weber/thesis.pdf); 32 interviews).
- **The helper.** Home networks often have one person who looks after them for the others ([Poole, Edwards and Jarvis, 2009, *Computer Supported Cooperative Work*](https://faculty.cc.gatech.edu/~keith/pubs/jcscw09-homenet-help.pdf); qualitative work from about 2005). The helper is how the curious user arrives, and reads as an investigator.
- **Not a persona: the administrator of managed PCs.** The app does not serve them. It recognises their PCs and steps back.
- **"It can be undone" as reassurance is an assumption.** The policies require undo; no study we found tests whether it makes people more willing to accept a settings change.
- **The Windows prompt is not where consent happens.** In the one direct study, "all but 2 participants consented to both the fake and real UAC prompts" during an installation ([Motiee, Hawkey and Beznosov, 2010, SOUPS](https://cups.cs.cmu.edu/soups/2010/proceedings/a1_motiee.pdf); 45 users, one study). The explanation has to be on our own screen first.

### Jobs

1. Tell me the state of my DNS at a glance, in words I understand.
2. Tell me who answers my lookups and why the state is what it is.
3. Let me fix it in one step, and show me what happened.
4. Let me go back to what I had.
5. Tell me once when protection changes, and stay quiet otherwise.

### Principles

1. **Same layout in all four states** (six since 2026-12-10: `DNS via VPN` and `DNS via Rule`, section 6, decisions 47 and 49)**.** Only the mark, the words, the evidence and the
   presence of one accent action change.
2. **Evidence on the first screen.** One row per active connection: provider, encryption
   setting, addresses. Quieter than the state, never hidden.
3. **One accent action, and only when the state needs it.** `Use Quad9` for `DNS Not
   Secured` and `DNS Partly Secured`. None for `DNS Secured` and `No Internet`. With signs
   of an organization or VPN the button is not in accent.
4. **State color stays small.** On the state mark only (and the evidence line in direction
   B). Never a filled banner, never on a button, never on text.
5. **Words describe settings, never threats.** No "at risk", "exposed", "threat". The note
   that these are settings, not proof of how each lookup travels, stays on Home.
6. **Changes happen in the window.** The Windows approval prompt and the result are always
   seen with the window open behind them.
7. **Quiet utility with one piece of character:** the state mark, shared by the tray icon,
   Home, the notification and the logo.

### What we will not do

- No flyout, no navigation pane, no dashboard, no scores or counters.
- No welcome wizard. The first run is Home plus one introduction card shown once.
- No `Use Quad9` on Home when DNS is secured by another provider.
- No statement comparing Quad9 with another provider.
- No fix from a notification or from the tray menu.
- No "turn off" wording. The undo is `Restore previous settings`.
- No custom typeface, no AppThrive branding inside the app.
- No animation on the state.

Reference points. Match: Windows 11 Settings, PowerToys, Tailscale's tray client. Avoid:
antivirus suites, consumer VPN apps, Cloudflare WARP's single toggle.

## 2. Information architecture

> **Replaced in part on 2026-12-09** (request 8 of the design session; section 6,
> decisions 39 to 42; this note and the table under it were added at the owner's
> request). Home is no longer a centred column with a line from This PC to the
> provider, and there is no footer and no More menu. What follows in sections 2 to 5
> about that Home, its line, its footer and the page links is kept as the record of
> what was decided then. As built now:
>
> | Screen | Holds | Reached from |
> |---|---|---|
> | Home | The status row (state mark, state, sentence, who answers and when it was checked, `Check again`, the one action); one card from the card slot; one card per connection that is connected and has DNS servers, under the headings `Wi-Fi and Ethernet` and `VPN or virtual network` when a VPN or virtual network is active (decision 45); the cards `Change DNS`, `History`, `Settings` | Opening the window; Back |
> | Details | Why, the connection cards with their facts as labelled rows, under the same two headings (decision 45), three expanders, the cards `History` and `Technical details` | A connection's card on Home |
> | Change DNS | The `Quad9` card, `Other options`, `Why DNS Guardian sets only Quad9` | Its card on Home; the card `Your DNS settings stay in Windows` on Settings |
> | History | One row per change, `Clear this list` | Its card on Home or on Details |
> | Settings | `Notifications`, `Start with Windows`, `Good to know`, `About` | Its card on Home |
> | Technical details | One card per group of what was read; `Copy` for the DNS servers | Its card on Details; "See what was found" on the organization card |
>
> Every page is a large title and a stack of cards. Back is in the title bar.

Home with drill-in pages and a back button. No permanent navigation pane.

| Screen | Holds | Reached from |
|---|---|---|
| Home | State mark, state, provider line, one sentence of why, evidence rows, settings note, accent action when needed, `Check again`, `Restore previous settings` when a snapshot exists, `Explain my DNS`, last check and latest change, links to the four pages. Also: introduction card (first run), result card (after a change), organization or VPN card (only when signs are found), the existing offer to set the provider again. | Tray left click, tray menu first item, notification |
| Explain my DNS | The full explanation, with technical details in an expander. | Link on Home |
| Change DNS | The four actions, each with its sentence. Progress and result. "Why DNS Guardian sets only Quad9" (today's `DNS providers` section). | Home link; `Use Quad9` on Home starts the change directly |
| History | Recent DNS changes, `Clear this list`. | Home link |
| Settings | Notifications, start with Windows, `Keep my DNS settings when DNS Guardian is closed` (moved from Change DNS), exit. | Home link |
| Details | All adapters, signs of an organization, change notifications, build, helper check (today's `Diagnostics`). | Home link, evidence rows, Settings |

Where today's sections went:

| Today | Now |
|---|---|
| Status, Why this status, connection and server sections | Home |
| Explain my DNS | Page behind a link on Home |
| Organization or VPN | Card on Home only when signs exist; raw signals in Details |
| Change DNS | Page |
| DNS providers | Part of Change DNS |
| Recent DNS changes | History page; latest change as one line on Home |
| Settings | Page |
| Diagnostics | Details page |

Outside the window:

- **Tray icon:** the state mark. Tooltip "DNS Guardian: DNS Secured by Quad9".
- **Left click:** opens the window on Home at once, at the corner of the screen where
  the notification area is, just inside the work area. It is an ordinary window there: it
  can be moved and resized and stays open when it loses focus. A window that is already
  open is brought forward where it is. A double-click does the same; its second click only
  brings the window forward. Enter and Space on the focused icon open the window too.
- **Right click** (also the context-menu key and Shift+F10): native menu. First item is
  the state ("DNS Secured by Quad9"), enabled and default, and opens the window. Then at
  most one of `Use Quad9…` and `Use automatic DNS…`, matched to the state and left out
  when neither applies. Then a separator and `Exit`. No DNS change starts from the menu:
  `Use Quad9…` opens Home, `Use automatic DNS…` opens the window with its question.
- **Menu tooltips:** each item shows one short line beside the menu when it is
  highlighted, by pointer or arrow keys, saying what choosing it leads to.
- Opened from the Start menu or a notification, the window opens where it was.
  (This block was changed on 2026-12-09 at the owner's request: request 7 of the design
  session, decision 38 in section 6.)
- **Notification:** title is the state name, body says what changed, one button,
  `Open DNS Guardian`.

## 3. Visual direction

### Chosen by the owner, 2026-12-07

| Element | Choice |
|---|---|
| Layout | B: the state mark above a large state title (`TitleLargeTextBlockStyle`) |
| Evidence | B: a line from "This PC" to the provider; solid, dashed or dotted repeats the encryption setting, with an icon on the line |
| State colors | Aliased as `DnsGuardianState*Brush`. Owner's decisions of 2026-12-07: one color per state. Teal for `DNS Secured`, with any provider; amber for `DNS Partly Secured`; orange, not red, for `DNS Not Secured`; grey for `No Internet`. Red is kept for real errors. The tray icons come in two sets, one for a dark and one for a light taskbar |
| State mark | A padlock with the letters DNS, drawn by us. Letters are left out below 32 px. Each mark fills its square to within one pixel on every side |

| State | State mark | Icon on the line |
|---|---|---|
| DNS Secured | Closed lock, solid body | The same, without letters |
| DNS Partly Secured | Closed lock, solid body, in amber, with a "!" in a round badge | The same, without letters |
| DNS Not Secured | Open lock, empty body, in orange. The shackle is a hook with its free end high above the body | Eye: `View` glyph (U+E890) of Segoe Fluent Icons |
| No Internet | Closed lock, solid body, in grey, with a grey cross in a round badge | The same, without letters |

Approved by the owner on 2026-12-07, after the first drawings. The badges follow Windows
Security: "!" means it works but needs a look, a cross means it does not work. The "!"
badge replaces a half-filled lock, which nothing else uses and which was the hardest
pair to tell from the solid lock at 16 px. The cross replaces a slash, which wiped out
the Wi-Fi arcs at 16 px. The letters DNS with a slash were tried for No Internet and
not used: unreadable at 16 px, and they say "DNS is broken" rather than "not judged".

Changed by the owner on 2026-12-07, after seeing the icons on the taskbar (dark, at
125% scaling):

- **One color per state, and no red.** Teal for `DNS Secured`, amber for `DNS Partly
  Secured`, orange for `DNS Not Secured`, grey for `No Internet`. Red shouted at
  `DNS Not Secured`, the ordinary state of a home network; it is now kept for real
  errors, such as a rollback that could not be confirmed. The owner chose the three
  colors on the taskbar from the status line of a terminal: teal #00CCCC, amber #FFC107,
  orange #D77757, on a dark ground. On a light ground they are darkened: #0B7880, the
  Windows caution color #9D5D00, and #A8452F.
- **Teal is for `DNS Secured` only,** with any provider whose settings are fully
  secured, not for Quad9 alone: a second color for other providers would rank them, and
  the app compares no providers. `DNS Partly Secured` was for a while a teal lock with
  an amber badge; the owner preferred a solid amber lock, so that teal means one thing.
  It keeps its "!" badge: without it, it would differ from `DNS Secured` by color alone.
- **`No Internet` is a lock, not Wi-Fi arcs.** A Wi-Fi symbol beside Windows' own network
  icon would confuse. It is a closed, solid grey lock with a grey cross badge. Closed, so
  that losing the connection does not look like losing protection: the state means "not
  judged". It has the same shape as the `DNS Secured` lock, so its cross badge tells it
  apart. A yellow badge or a "!" was considered for it and not used: it would then match
  `DNS Partly Secured`.
- **The open lock looks open.** Its shackle is a hook: no right leg, and an arc that
  stops well before coming level. A half circle that stopped just short of the body left
  too small a gap at 16 and 20 px.
- **The marks fill the square.** The lock had two to four pixels free on each side and
  looked small beside other notification-area icons. It now leaves one pixel free on the
  left, on the right and below, and none or one above. The lock became wider, not only
  larger, and the logo with it.
- **Two sets of tray icons.** One set of mid tones for both taskbars looked muted on a
  dark taskbar. There is now a bright set for a dark taskbar (`State<Name>.ico`) and a
  darker set for a light one (`State<Name>OnLightTaskbar.ico`). The app has to choose by
  the taskbar's theme and switch when it changes; until that is built it shows the
  dark-taskbar set everywhere.

The drawings are made by `build/New-StateIcons.ps1`, which writes the eight `State*.ico`
files (four states, two sets) at 16, 20, 24, 32, 48, 64 and 256 px (256 is the largest an
`.ico` can hold), a 512 px PNG of each in `artwork/`, and, with `-PreviewPath`, a sheet
of the small sizes, each set on its own taskbar color. The `artwork` folder is not part of the app package. Below 32 px the "!" badge sits lower right, keeping the
shackle whole; from 32 px up it sits on the shackle's shoulder, keeping the letters
whole.

Known risks: all four marks are locks, and three are closed solid locks, so
`DNS Secured`, `DNS Partly Secured` and `No Internet` rest on their badges as well as
their colors. The eye means "can be seen", and
in password fields it means "show", so the words beside it stay "not encrypted". The
icons were checked by the owner on a real taskbar, which led to the changes above; the
light-taskbar set has not been seen on a real light taskbar. A five-second test with three to five people, naming what each 16 px icon means, would show which one
still needs work.

### Logo

The logo is the state mark's closed lock with the letters DNS, in a brand teal rather
than a state color, so the app icon belongs to the same family as the tray icons without
claiming a state. `build/New-AppLogo.ps1` draws it and writes `AppIcon.ico` (16 to
256 px), every package logo under its existing file name and size, and
`artwork/Logo-512.png`.

| Part | Color |
|---|---|
| Body | Teal, #0F9194 at the top to #0B7880 at the bottom (3.4:1 on a light taskbar, 3.1:1 on a dark one) |
| Letters | White |
| Shackle | Light teal #5FD3CF, which holds on a dark taskbar; #0B7880 in the light-taskbar image |

Chosen by the owner on 2026-12-07, from five options drawn after a first draft in indigo
was rejected: royal blue, sky with navy letters, royal with a steel shackle, a navy tile
with a sky lock, and teal. Green, amber, red and grey were not available, because they
are the state colors.

The brand color is used only in the logo and Store artwork, never in the app's UI, where
the system accent and the state colors stay. `DNS Secured` uses the same teal (see
State colors), so the app icon looks like the Secured mark at all times, also when DNS is
not secured: a cost the owner accepted. The logo keeps its lighter shackle and its
gradient; the Secured mark is one flat color. Only the
24 px (dark taskbar) and 48 px (light taskbar) taskbar images exist, as in the template;
Windows scales them for other sizes.

### Brand palette (approved by the owner, 2026-12-07)

A small palette built on the logo's teal, for everything outside the app's own UI: the
logo, Store listing artwork and screenshot frames, the README and any web page. The
logo's three colors are steps 300, 500 and 600 of the scale.

| Step | Hex | Use | Contrast |
|---|---|---|---|
| Teal 50 | #E8F7F6 | Tinted background | |
| Teal 100 | #C5ECEA | Tinted background, borders on dark | |
| Teal 200 | #95DFDB | Text and lines on Ink | 11.4 on Ink |
| Teal 300 | #5FD3CF | Logo shackle; text and highlights on Ink | 9.7 on Ink |
| Teal 400 | #2BB1B1 | Lines and large shapes on Ink | 6.6 on Ink |
| Teal 500 | #0F9194 | Logo body, top; large shapes on either ground | 3.8 on white, 4.5 on Ink |
| Teal 600 | #0B7880 | Logo body, bottom; text on light; fill under white text | 5.2 on white, 4.8 on Mist |
| Teal 700 | #0A626B | Small text and links on light | 7.1 on white |
| Teal 800 | #0B4C54 | Dark surface | |
| Teal 900 | #0B363C | Dark surface | |

| Neutral | Hex | Use | Contrast |
|---|---|---|---|
| Ink | #0B1D21 | Dark ground; text on light | 17.3 on white |
| Deep | #10333A | Raised surface on Ink | |
| Slate | #4A5D61 | Secondary text on light | 6.9 on white |
| Mist | #EEF6F6 | Light ground; text on Ink | 15.8 on Ink |
| White | #FFFFFF | Text on teal 600 and darker | 5.2 on teal 600 |

Rules:

- Teal text on a light ground is 600 or darker; on Ink it is 300 or lighter. White text
  sits on 600 or darker. Teal 500 carries no small text on any ground.
- Teal means `DNS Secured` and the action that leads to it, and nothing else. Amber, orange and grey keep their meaning
  wherever a state is shown. All pass on both grounds: the light-theme set is at least 4.7:1 on Mist, the
  dark-theme set at least 6.6:1 on Ink.
- Inside the app, teal is the color of `DNS Secured`, of the one recommended action, and
  of links: secured, and the way to it (owner, 2026-12-08). The Windows accent color is
  not used inside the window, because it can be grey or can collide with a state color.
  Contrast themes use Windows' colors. The recommended action is never shown in teal
  where it would lower protection.
- Type for brand surfaces is Segoe UI Variable, as in the app.

Ratios are computed from the hex values.

Teal replaces green for `DNS Secured`: decided by the owner on 2026-12-07. Teal now has
one meaning, "protected", and the near-clash between a teal logo and a green mark is
gone. The costs, known when it was decided: the app icon looks like the Secured mark at
all times; Secured is no longer a Windows system color; green is the more common signal
for "fine".

### `DNS Not Secured` has more than one cause

Approved by the owner on 2026-12-07. The mockups show the router case; the canvas board
"DNS Not Secured, four causes" shows all four. The provider line, the sentence of why, and the
sentence under `Use Quad9` change with the cause; the layout, the open lock and the eye
do not. "This is how most home networks are set up" is said only in the router case.
The texts come from the existing explanation; nothing new is detected.

| Cause | Provider line | Why | Under `Use Quad9` |
|---|---|---|---|
| DNS from the network, at a private address | Lookups go to your router | Your router usually passes lookups to your internet provider without encryption. This is how most home networks are set up. | Sets Quad9 with encryption required. |
| A recognized provider set on this PC without encryption, or with encryption turned off in Windows Settings | Lookups go to Google Public DNS | Google Public DNS is set on this PC without encryption. | Replaces Google Public DNS with Quad9, with encryption required. To keep Google Public DNS, turn on encryption in Windows Settings. |
| A server DNS Guardian does not recognize, without encryption | Lookups go to a server DNS Guardian does not recognize | The DNS server 203.0.113.5 is set without encryption. That does not mean it is unsafe: DNS Guardian only knows a few providers by name. | Replaces it with Quad9, with encryption required. |
| A setting that could not be read or confirmed | DNS Guardian could not confirm how lookups are set up | What could not be read, in one sentence, for example: Windows did not report the DNS settings of Wi-Fi, so they could not be checked. | Sets Quad9 with encryption required. |

### The two directions first proposed

Both keep Fluent controls, Mica, the system accent, light, dark and contrast themes, and
Segoe UI Variable. See the mockups for the drawings.

| | A. Level | B. Link |
|---|---|---|
| State mark | One circle, four fills: full with check, half, empty, bar | Two ends and what joins them: solid link, dashed link, no link, single end |
| State colors | Windows system status colors | A palette of our own, in theme dictionaries |
| State title | `TitleTextBlockStyle`, 28/36, beside the mark | `TitleLargeTextBlockStyle`, 40/52, under the mark |
| Evidence row | Fluent card per connection | A line from "This PC" to the provider; solid, dashed or dotted repeats the encryption setting |
| For | Calmest; nothing to maintain | More character; state is carried a second time by line style |
| Against | Three marks share one outline; least distinctive | Thin strokes at 16 px need careful drawing; the line must not read as proof of how lookups travel; our palette to keep passing contrast |

### State colors

| Token | A light | A dark | B light | B dark | Contrast themes (both) |
|---|---|---|---|---|---|
| `DnsGuardianStateSecuredBrush` | Brand teal 600 #0B7880 (first proposed: `SystemFillColorSuccessBrush` #0F7B0F) | Teal #00CCCC, the owner's pick on a dark taskbar; brighter and more cyan than the palette's teal 400 (first proposed: #6CCB5F) | #0E6B5C | #5FD4B8 | `SystemColorWindowTextColorBrush` |
| `DnsGuardianStatePartlySecuredBrush` | `SystemFillColorCautionBrush` #9D5D00 | Amber #FFC107, the owner's pick on a dark taskbar (the system brush would be #FCE100) | #8A5300 | #F2C14E | `SystemColorWindowTextColorBrush` |
| `DnsGuardianStateNotSecuredBrush` | Orange #A8452F (first proposed: `SystemFillColorCriticalBrush` #C42B1C) | Orange #D77757, the owner's pick on a dark taskbar (first proposed: #FF99A4) | #B4261A | #FF9E8F | `SystemColorWindowTextColorBrush` |
| `DnsGuardianStateNoInternetBrush` | `TextFillColorSecondaryBrush` | same | #566070 | #A9B1BD | `SystemColorWindowTextColorBrush` |

In direction A the tokens are aliases of the system brushes, except
`DnsGuardianStateSecuredBrush`, which holds the brand teal in the Light and Dark theme
dictionaries. In a contrast theme the state is carried by the mark's shape and by the
words. The B values are proposals and have
not been measured in the running app.

#### Contrast, WCAG 2.2 AA

State words need 4.5:1 against what is behind them; marks and tray icons are graphics
and need 3:1. Every chosen color passes. Ratios are computed from the hex values, not
measured in the running app.

| State | Light: window and light-taskbar icon (on #F3F3F3 and card #FBFBFB) | Dark: window and dark-taskbar icon (on #202020 and card #2B2B2B) |
|---|---|---|
| DNS Secured | #0B7880: 4.72, 5.06 | #00CCCC: 8.15, 7.09 |
| DNS Partly Secured | #9D5D00: 4.73, 5.07 | #FFC107: 10.00, 8.69 |
| DNS Not Secured | #A8452F: 5.32, 5.70 | #D77757: 5.17, 4.49 |
| No Internet | #5C5C5C: 6.03, 6.46 | Window #CFCFCF: 10.46, 9.09. Tray #C8C8C8: 9.74, 8.46 |

The window and the tray use the same colors in each theme, except the grey, where the
window keeps a Windows system brush that differs slightly from the fixed tray color. A tray icon is a fixed image and cannot follow the theme, so there
are two sets and the app chooses by the taskbar's theme (see the state mark, above).
Every color is at least 4.5:1 on its own window and taskbar. The orange is 4.49:1 on a
dark card: enough for a mark, which needs 3:1, and not to be used for small text there.

#### Color blindness

From a simulation of red-green color blindness (deuteranopia and protanopia), not a
test with people:

- Teal stays clearly apart from amber and from orange in both themes, and both stay
  apart from grey.
- Amber and orange are clearly apart in the dark theme and closer in the light theme.
  Their marks differ in shape: a solid closed lock with a badge, and an open outline.
- Teal looks greyish to people with red-green color blindness, so `DNS Secured` and
  `No Internet` are close in color in both themes. This is the one weak pair, and both
  are closed solid locks: they differ by the grey cross badge.

This is why no state relies on color: each has its own shape and its own words. Contrast themes use the colors the person chose.

### Everything else, mapped to WinUI resources

| Role | Resource |
|---|---|
| Window background | `MicaBackdrop` |
| Card | `CardBackgroundFillColorDefaultBrush`, `CardStrokeColorDefaultBrush`, `OverlayCornerRadius` |
| Text, secondary text | `TextFillColorPrimaryBrush`, `TextFillColorSecondaryBrush` |
| Accent action (primary) | `AccentButtonStyle`, filled in the brand teal (section 6, decision 35) |
| Other buttons | `DefaultButtonStyle` |
| Links | `HyperlinkButton`, teal and underlined (section 6, decision 35) |
| Page title | `SubtitleTextBlockStyle` (20/28) |
| Label | `BodyStrongTextBlockStyle` (14/20) |
| Body | `BodyTextBlockStyle` (14/20) |
| Caption | `CaptionTextBlockStyle` (12/16) |
| Control icons | Segoe Fluent Icons, 16 px |

Spacing steps: 4 (label to its sentence), 8 (between buttons), 12 (inside a card),
16 (between blocks), 24 (window padding). The window is 640 wide multiplied by
Windows' Text size factor, and as tall as Home's content (owner, 2026-12-10, which
replaces "opens at 460 by 640"; section 6, decision 58); smallest size 360 by 480, and
never less than Home's fitted size (section 6, item 107); one scrolling column, buttons wrap.

## 4. Component inventory

> **Replaced in part on 2026-12-09** (section 6, decisions 39 to 42; note added at the
> owner's request). The card of every page is the Windows Community Toolkit's settings
> card or expander; a card that leads somewhere is `PageLinkCard`. Home's line, end
> icons, footer, `Details` button and More menu no longer exist. Back is the title
> bar's own button.

Token names are resource keys for `App.xaml`. `DnsGuardian` prefix throughout.

| Component | States | Tokens and notes |
|---|---|---|
| State mark | Secured, Partly Secured, Not Secured, No Internet; each in light, dark, contrast; sizes 16 (tray), 32 (notification), 36 or 44 (Home) | `DnsGuardianState*Brush`, `DnsGuardianStateMarkSize`. One geometry per state, also exported as the tray `.ico` files. |
| State header | Four states; "Checking" before the first read | `DnsGuardianStateTitleTextBlockStyle`. Heading level 1, polite live region, as `StateInfoBar` today. |
| Provider line | Recognized provider; unrecognized; router; several providers; none (No Internet) | `BodyTextBlockStyle`, secondary color |
| Why sentence | One per state and cause | First line of the existing explanation |
| Evidence row | Encryption required; fallback allowed; not encrypted; limited access; could not be read. One per active connection | `DnsGuardianEvidenceCardStyle` (A) or `DnsGuardianEvidenceLineStyle` (B). Text selectable. |
| Settings note | Always shown | `CaptionTextBlockStyle` |
| Accent action | Shown (Not Secured, Partly Secured); default style (organization or VPN signs); hidden (Secured, No Internet); unavailable during a change | `AccentButtonStyle`, with one sentence under it |
| Quiet actions | `Check again`: idle, checking. `Restore previous settings`: only with a snapshot. `Use automatic DNS`: on Home only for No Internet | `DefaultButtonStyle`, `DnsGuardianButtonSpacing` |
| Introduction card | Shown once on first run; closed | Card, close button named "Close this introduction" |
| Result card | Waiting for approval; applied and watching; kept; undone; declined; rollback not verified (error severity) | `InfoBar`. Assertive live region, as `DnsChangeResultText` today. |
| Organization or VPN card | Possible; Likely; absent | Card, link to Details |
| Offer to set provider again | Open; closed | Existing `ReapplyOfferInfoBar`, unchanged |
| Last line | Checked time; latest change or "No changes seen yet" | `CaptionTextBlockStyle` |
| Page links | Change DNS, History, Settings, Details | `HyperlinkButton`, `DnsGuardianPageLinkSpacing` |
| Page header | Title with back button | `SubtitleTextBlockStyle`; back button named "Back to Home" |
| Action card (Change DNS) | Four actions; available, unavailable during a change | `DnsGuardianActionCardStyle` |
| History row | Made by DNS Guardian; from the network; origin unknown | Card row, text selectable |
| Tray menu | State line (default item); `Use Quad9…` or `Use automatic DNS…` or neither; `Exit`. A tooltip on each (decision 38) | Native menu |
| Notification | Not Secured; Partly Secured; Secured again; provider changed | Title, body, `Open DNS Guardian` |

Layout tokens: `DnsGuardianPagePadding` (24), `DnsGuardianBlockSpacing` (16),
`DnsGuardianCardPadding` (16, 12), `DnsGuardianButtonSpacing` (8),
`DnsGuardianLabelSpacing` (4).

### Accessibility

How the design meets the fixed requirements. Approved by the owner on 2026-12-07. The
mockups do not show focus or 200% text; both are to be checked in the built app.

| Need | Design |
|---|---|
| Keyboard | Tab follows reading order: accent action when shown, `Check again`, the quiet action, `Explain my DNS`, then the page links. On opening, focus goes to `Check again`, never to an action that changes DNS, so a stray Enter cannot start a change. Each page has a Back button first; Alt+Left also returns to Home. Access keys: `Use Quad9` U, `Check again` V, `Restore previous settings` R. The tray menu keeps its `&` keys. |
| Narrator | The state title is a level 1 heading and a polite live region, as `StateInfoBar` is today. The state mark is hidden from Narrator, because the title already says the state. Each evidence row is read as one sentence ("This PC to Quad9, Wi-Fi, encryption required"); the line and its icon are hidden. The sentence under the accent action is its help text, so Narrator reads it with the button. The result card is an assertive live region, as `DnsChangeResultText` is today. The tray tooltip and the notification title carry the state in words. |
| Contrast themes | State brushes become `SystemColorWindowTextColorBrush`; the mark's shape and the words carry the state. The evidence line's style (solid, dashed, dotted) repeats the encryption setting without color. Mica gives way to the solid contrast background on its own. |
| 200% text | All text uses the WinUI text styles, so it scales. One column that scrolls; buttons wrap. When an evidence line no longer fits beside its two labels, the line and icon are dropped and the row is text only; the words already say everything the line does. |
| Minimum window size | 360 by 480 (approved), and never less than Home's fitted size (section 6, item 107). Nothing is cut off at that size at 100% text; at 200% the page scrolls. |
| Motion | No animation on the state. The progress ring during a change follows the Windows animation setting. The path on Home draws itself in once when it is shown and after a reading (decision 172), and not when animation effects are off. |

## 5. Open questions for the owner

1. **The state mark.** The owner chose B's layout and line with A's system colors on
   2026-12-07. In place of the Link mark the owner then considered a shield and a globe
   with a lock, rejected both, and chose a padlock with the letters DNS in it.
   Family as it stands after the owner's check on a real taskbar on 2026-12-07
   (section 3): closed teal lock for Secured, closed amber lock with a "!" badge for
   Partly Secured, open orange lock for Not Secured, closed grey lock with a grey cross
   badge for No Internet. The letters are left out below 32 px, so the 16 px tray
   icon is the lock alone. The evidence line carries the same icons, except an eye ("not
   private") for Not Secured: the Fluent `View` glyph (U+E890), shown with a `FontIcon`,
   so it needs no asset and no license notice. The locks are drawn by us.
2. **`DNS Partly Secured` gets `Use Quad9` as the accent action.** Confirmed by the owner
   on 2026-12-07.
3. **No confirmation dialog between `Use Quad9` on Home and the Windows prompt.** The
   sentence under the button is the explanation. The organization or VPN dialog stays.
   Approved by the owner on 2026-12-07.
4. **The state mark as the notification image**, so a notification does not rely on words
   alone. Approved by the owner on 2026-12-07.
5. **Shorter notification texts.** Approved by the owner on 2026-12-07. They live in
   `ProtectionNotificationPolicy` in Core and are covered by tests, so this touches code
   outside the app project.
6. **Quad9's partner count.** On 2026-12-07 quad9.net showed "25+", "20+", "around twenty"
   and "more than a dozen" on different pages. Decided 2026-12-07: no number in the app.
7. **Window sizes:** 640 wide multiplied by Windows' Text size factor, and as tall as
   Home's content (owner, 2026-12-10, which replaces "opens at 460 by 640" of
   2026-12-07; section 6, decision 58), smallest 360 by 480 with its Text size rule, and
   never less than Home's fitted size (section 6, item 107).
8. **Who draws the final marks and logo.** Decided 2026-12-07: Claude drafts them, and
   the owner approves them on a real taskbar. The 16 px tray icons need pixel-level
   drawing, in light and dark.
9. **Moving `Keep my DNS settings when DNS Guardian is closed` to Settings.** Approved by
   the owner on 2026-12-07.
10. **The provider line for `DNS Not Secured` and `No Internet`:** "Lookups go to your
    router" and "DNS is not judged without a connection" are new wording. Approved by the
    owner on 2026-12-07. `DNS Not Secured` has other causes, with their own provider line
    (section 3).
11. **`Preview` in the title bar:** decided 2026-12-07: keep until release. Release came
    with decision 176 (2026-12-17): a package for the public (`-Release`, through winget or
    the Store) shows `DNS Guardian` alone; test packages and developer builds keep `Preview`.

Decided in the interview, for the record: evidence on the first screen in every state; no
flyout; state line in the tray menu replaces `Open DNS Guardian`; `Check again` in the tray
menu; first run leads with `Use Quad9` after the introduction; no `Use Quad9` on Home when
secured by another provider; History as its own page; Diagnostics renamed Details; own
identity, AppThrive as publisher only; the four tray icons are redrawn; notification has
only `Open DNS Guardian`; the "secured again" notification stays; Store screenshots are
before and after, led by `DNS Not Secured`.

## 6. Decisions and wording added before implementation (2026-12-07)

Answers from the design session, approved by the owner, to the questions raised when the
brief was checked against the code. Where this section and an earlier one differ, this
section holds.

### Decisions

1. **`DNS Partly Secured`, why sentence:** "Not fully private. Lookups are set up to be
   encrypted, but Windows may fall back to unencrypted DNS."
2. **"<name> was not set by DNS Guardian, which sets only Quad9."** stays. On Home it is
   shown only for `DNS Secured` by another provider, as the secondary line under the
   buttons. It is not the why sentence. It stays in `Explain my DNS`. It is not shown for
   `DNS Partly Secured`, where the note under `Use Quad9` already names the provider.
3. **Confirmations:** none before `Use Quad9`. The confirmation before `Use Quad9 without
   malware blocking` (decision 68) and the organization or VPN confirmation stay.
4. **Organization or VPN card.** Likely: "An organization appears to run this PC" / "It
   may need this PC's DNS left as it is. Ask your IT administrator before changing it."
   Possible: "A VPN, a work account or DNS rules were found" / "They may depend on the
   current DNS settings. DNS Guardian asks you to confirm before changing DNS." Link in
   both: "See what was found". `Use Quad9` is not in accent in either case.
5. **Evidence rows.** One row per active connection. The right-hand label is the
   provider; several are joined with "and". The address line lists every address Windows
   holds, IPv4 first, wrapping. When one connection has servers with different settings,
   the weakest setting decides the line style and icon, and the sentence names each.
6. **Before the first read.** Title "Checking", provider line "Reading the DNS settings
   Windows holds." No state mark, with its space kept. No evidence rows, no accent
   action. `Verify now` is unavailable while the check runs. Page links work.
7. **Introduction card:** shown once, also to people upgrading. Needs one stored value.
8. **State mark sources.** `build/New-StateIcons.ps1` stays the single source. For the
   window it writes each mark as a white 144 px PNG, shown at 36 with a `BitmapIcon`, which
   paints the image's shape in the state brush, so the color follows the theme. This
   replaces the XAML geometry first agreed: the cut-outs around the badges are made by
   erasing pixels, which a geometry cannot express without a shape-subtraction library,
   and the image carries the letters and cut-outs exactly as the tray icon does. To be
   judged for sharpness on the built app at 100% and 150%. If it looks soft, the
   fallback is one file per display scale (scale-100, 125, 150, 200, 400) at exact pixel
   size, after checking that `BitmapIcon` picks the scale-qualified file; geometry is not
   a fallback. The Home mark is 36 (44 belonged to the layout not chosen). The line icon
   is its own image, 24, without letters and with the "!" badge lower right, for Secured,
   Partly Secured and No Internet; Not Secured uses the eye glyph. Letters and badge
   position follow the size a mark is shown at, never the pixel size of the file. For
   notifications the script writes each mark in its tray color at 256 px.
9. **Home texts are composed in `DnsGuardian.Core`,** so that they are unit-tested.
10. **No pass with a design skill.** Screenshots of the built app in light, dark and
    contrast themes go to the owner after Home and after the pages.
11. **Keyboard order and Narrator names are checked as each screen lands.**
12. **No Store release from `main`** until the implementation branch has merged.

### Decisions after the first version of Home's words (2026-12-07)

13. **`Use Quad9` on Home only when it would change the state.** Cause that leads for
    `DNS Not Secured`: a Windows policy that turns encryption off; a problem on the
    person's own Wi-Fi or Ethernet; a VPN or virtual adapter; another connection; then
    what could not be confirmed. Provider lines for the causes `Use Quad9` would not fix:

    | Cause | Provider line |
    |---|---|
    | A policy turns DNS over HTTPS off | A Windows policy turns DNS encryption off |
    | A VPN or virtual adapter with unencrypted DNS | A VPN or virtual network uses its own DNS |
    | Another connection with unencrypted DNS | Another connection uses its own DNS |
    | Another connection's fallback (`DNS Partly Secured`) | Another connection may fall back to unencrypted DNS |
    | No Wi-Fi or Ethernet connection to check | No Wi-Fi or Ethernet connection was found to check |
    | A policy value not understood, or nothing else applies | DNS Guardian could not confirm how lookups are set up |

    The why sentence is the existing sentence for that finding. Home shows "See what was
    found", leading to Details, and no `Use Quad9`; the button stays on Change DNS.
    Settings of the person's own connection that were not reported, or whose encryption
    could not be confirmed, keep "DNS Guardian could not confirm how lookups are set up"
    with `Use Quad9`, as in section 3.
    Mixed case: the person's own connection leads, `Use Quad9` is in accent, and the
    secondary line adds "A VPN or virtual network also uses its own DNS. Setting Quad9
    does not change that." ("Another connection also uses ..." for a connection of
    another kind; decision 46.)
14. **Extra evidence rows.** One per adapter that is a cause, after the person's own
    connections: "<adapter name>, not encrypted. Not managed by DNS Guardian." (or
    "encryption preferred, fallback allowed"), right-hand label "Its own DNS". In the
    policy case there is no extra row, and the person's own rows read "Wi-Fi, encryption
    set, turned off by a Windows policy", drawn as not encrypted.
15. **`Restore previous settings` on Home** when DNS Guardian's own record says it last
    changed settings and has not restored since; always on Change DNS. The saved
    settings themselves are in a folder the app cannot read. This needs one stored value
    in `preferences.json`.
16. **`Use automatic DNS` on Home for `No Internet` only when DNS servers are set by
    hand** on a connection. This changes section 4, which showed it unconditionally: with
    DNS from the network the button would change nothing. The sentence about the sign-in
    page is shown only together with the button.
17. **"Internet" with a capital everywhere,** including "your Internet provider".
18. **Further wording.** No Internet with no connection at all: why "Windows reports no
    Internet connection.", row "Wi-Fi, no Internet access, as Windows reports it".
    Encryption set but not confirmed: "Wi-Fi, encryption not confirmed", drawn as not
    encrypted. Servers of one connection that differ: "Wi-Fi: 9.9.9.9 encryption
    required; 192.168.1.1 not encrypted", label "Quad9 and your router". `DNS Partly
    Secured` by Quad9 itself: "Sets Quad9 again with encryption required, which turns the
    unencrypted fallback off. Windows asks for your approval first." Several
    unrecognized servers: "The DNS servers A and B are set without encryption. That does
    not mean they are unsafe: DNS Guardian only knows a few providers by name."
19. **Colors and icons** follow section 3, "Changed by the owner on 2026-12-07". Brushes:
    Secured #0B7880 light, #00CCCC dark; Partly Secured the system caution color light,
    #FFC107 dark; Not Secured #A8452F light, #D77757 dark; No Internet the secondary text
    color. The Partly Secured evidence line is dashed, in the Partly Secured brush. The
    tray set and the notification image follow the taskbar's and the notification's theme.
20. **Links are underlined** (owner, 2026-12-08), on Home and on every page. Link color
    is the brand teal (decision 35); before, it followed the Windows accent color,
    which can be close to the color of plain text. Links stay underlined.
21. **One action row on Home** (owner, 2026-12-08): `Verify now`, the quiet action when
    shown, then `Explain my DNS`, wrapping to a second row in a narrow window. The page
    links wrap the same way.
22. **The record of previous settings after an upgrade** (owner, 2026-12-08) starts from
    the app's own history: "yes" when the most recent change was made by DNS Guardian,
    otherwise "no".
23. **Built in step 5 and 6, where the mock-ups and the table left a gap** (engineering;
    the owner can change any of it):
    - The introduction is recorded as shown the first time the window opens with it. It
      stays until it is closed or the app ends, and does not return.
    - While a change runs, the window is on Change DNS with the progress card first on
      the page. When the change ends, the window goes to Home, focus goes to `Verify
      now`, and the result card is under the provider line. The card stays until it is
      closed or the next change starts.
    - Progress after `Use automatic DNS`: "DNS now comes from the network. Watching your
      connection", with the same sentence. `Restore previous settings` is not watched,
      so it shows only "Waiting for your approval".
    - A change undone after `Use automatic DNS`: "Windows stopped reporting Internet
      access after the change, so your previous settings were put back."
    - "The change was made, but could not be confirmed" when Windows reports no active
      Wi-Fi or Ethernet connection afterwards: "Windows reports no active Wi-Fi or
      Ethernet connection to check. The state on Home is what Windows reports now."
    - Choosing Cancel in a confirmation shows no card: nothing was asked of Windows.
    - With the organization or VPN card, `Use Quad9` is an ordinary button after
      `Verify now`, without the sentence under it, as in the mock-up; the sentence is
      still its help text for a screen reader. The card's link replaces the second "See
      what was found".
    - A setting that could not be saved is said on the Settings page.
24. **After the design review of the page screenshots** (owner, 2026-12-08):
    - The organization or VPN card on Home. "An organization appears to run this PC"
      is shown in every state. "A VPN, a work account or DNS rules were found" is shown
      only when Home offers `Use Quad9`: these signs are common on personal PCs, and
      the card is about a change. Details lists the signs in both cases, and the
      confirmation before a change is unchanged.
    - Item 23 is agreed. One thing built in step 5 was not in it and is reversed: when
      the helper answers that Quad9 was set already, the result is checked against what
      Windows reports, as it was before the redesign. When Windows does not report the
      profile with encryption: a warning, "Nothing was changed, but Quad9 could not be
      confirmed", with the same sentence as "The change was made, but could not be
      confirmed". The title is engineering's adaptation; the owner can change it.
    - History: each entry is in a card, and its time is written in the style of Home's
      last line: "Today 10:30 PM", "Yesterday 10:30 PM", then the date with a comma, as
      in "December 6, 9:01 PM" (with the year when it is not this year). The first letter is a capital because the words start
      a line.
    - Settings, `Start with Windows`: the line under the switch no longer starts with
      "On." or "Off."; the switch says it.
25. **A History entry in parts** (owner, 2026-12-08): the connection's name, then
    "From: <settings before>" and "To: <settings after>" on lines of their own, then
    what is known of who made the change. The settings are worded as before. For a
    connection not seen before: "From: a connection DNS Guardian had not seen before".
26. **Home is reduced, and two pages are restructured** (owner, 2026-12-08; mock-ups
    "concept D", `artifacts/concepts/d-home.png` and `d-more.png`). This replaces
    "evidence on the first screen in every state" and the step 4 layout of Home.
    Presentation and navigation only: the states, what `HomeSummary` decides, the change
    flow, the tray and the notifications are as built.
    - **Home**, one centred column: the line (a PC icon, a line, the state mark at 96, a
      line, a destination icon), the state title, one sentence, and `Use Quad9` in
      accent with "Windows asks for your approval first" only when Home offers it. One
      card slot above the footer. Footer: a refresh icon button named `Verify now`
      (access key V) with "Checked today at 7:30 AM" beside it; at the right `Details`
      and a More button whose menu has `Change DNS` and `Settings`.
    - The end icons are 48 circles with a Segoe Fluent glyph: PC E7F4; cloud E753 for a
      named DNS provider; E8CE for "Your router" and "A server on your network"; globe
      E774 for No Internet. Caption under each, 12, secondary color: "This PC" and the
      row's right-hand label. A long caption is pulled inward. Tooltip on each end
      icon: the caption, with the addresses on the destination. The line's style is the
      evidence line's: solid, dashed, dotted, thin grey for No Internet; the mark
      replaces the small icon on the line.
    - The sentence: `DNS Secured` "Lookups are set to be encrypted"; `DNS Partly
      Secured` "Not fully private: Windows may fall back to unencrypted DNS"; `DNS Not
      Secured` "Lookups are not set to be encrypted"; `No Internet` "DNS is not judged
      without a connection".
    - With several connections, Home shows the one that decides the state.
    - **Details** is a new page, opened by the Details button: the why sentence; one
      card per connection (name, right-hand label, setting, addresses; other adapters
      that are a cause, as before); the settings note; "Last change: ..."; rows to
      `Explain my DNS`, `History` and `Technical details`. The page that was Details is
      now `Technical details`.
    - **Change DNS**: the lead sentence; one card "Quad9" with a "Recommended" tag, the
      approved sentence, and `Use Quad9` in accent at the right. Then "Other options",
      closed by default: `Quad9 without malware blocking` [Use], `Previous settings`
      [Restore], `Automatic DNS` [Use]. Each button's name for a screen reader stays
      the full one. "Why DNS Guardian sets only Quad9" stays at the bottom. All
      confirmations stay.
    - **Exit**: nowhere in the window. Settings says "Closing the window keeps DNS
      Guardian running in the notification area. To exit, right-click its icon there
      and choose Exit." What happens on exit is unchanged.
    - Gone from Home entirely: `Restore previous settings` (only on Change DNS),
      `Explain my DNS`, and the links to History, Settings and Details. The stored
      record that decided whether Home showed `Restore previous settings` is removed.
    - Accessibility: the line is one element read as one sentence; the icons and the
      mark are skipped by a screen reader. Focus at start is on `Verify now`.
27. **What the mock-ups of decision 26 did not draw** (engineering proposals of
    2026-12-08, built so that the app has a defined behavior and shown to the owner as
    screenshots; each waits for the owner's word and is one small change to alter):
    - Destination icon for "Not recognized" and "Not confirmed": a question mark
      (E897).
    - The card slot holds one card: the result of a change, else the offer to set the
      provider again, else the organization or VPN card, else the introduction. The
      next shows when the one before it is closed or no longer applies. With the
      organization or VPN card, `Use Quad9` stays in its place as an ordinary button
      instead of the accent one.
    - `Use automatic DNS` on Home for `No Internet` (only when servers are set by
      hand): an ordinary button where `Use Quad9` would be, with the sentence "If the
      sign-in page will not open, Use automatic DNS takes DNS servers from this
      network. Windows asks for your approval first." under it.
    - When the cause is a VPN or another connection: the line ends at that adapter,
      named in the caption ("Work VPN"), with glyph E705 for a VPN or virtual adapter
      and E839 for another connection, a dotted line, and the sentence that names the
      cause ("A VPN or virtual network uses its own DNS", "Another connection uses its
      own DNS", "Another connection may fall back to unencrypted DNS"). When the cause
      is a Windows policy: the line keeps its provider, dotted, and the sentence is "A
      Windows policy turns DNS encryption off". These sentences are the approved
      provider lines of decision 85; the fixed sentence of the state would be untrue
      here.
    - When settings could not be confirmed, or no Wi-Fi or Ethernet connection was
      found: the sentence is the approved provider line ("DNS Guardian could not
      confirm how lookups are set up", "No Wi-Fi or Ethernet connection was found to
      check").
    - Minimum size and 200% text: the column starts at the top and scrolls when it
      does not fit; the title and the sentence wrap; a caption may reach from its
      icon's outer edge to just short of the mark and wraps beyond that. The line has
      no text on it, so it is always drawn. The card and the footer do not scroll.
    - Kept from before, where decision 26 was silent: the lead sentence of Change DNS
      (the mock-up shortens it; the longer one says which connections are changed);
      the three rows under "Other options" use the mock-up's short sentences; a
      result that is a warning or an error keeps its sign, and one that needs no
      attention is a plain card as drawn; Back from a page opened on Details returns
      to Details.
    All of item 27 was accepted by the owner on 2026-12-08, with the known limit of the
    card order (on a PC an organization runs, the introduction never shows).
28. **After the review of the first screenshots of decision 26** (owner, 2026-12-08):
    - Home's line does not move between states or when a card shows. It sits at one
      distance from the top, which depends on the window's height only: where a column
      of the usual height would sit if centred between the title bar and the footer.
      The rest of the column flows down from it.
    - No focus rectangle at start or after navigation unless the keyboard is in use.
    - `Details` in the footer is in regular weight.
    - The state title drops from 40 to 32 when the window is too narrow for one line
      at 40. The title-bar text ends with an ellipsis before the window buttons.
    - The screenshot switch (`ScreenshotStates.cs`) stays in the repository with
      guards: the window's title bar says "Simulated" while anything is simulated; CI
      fails if the code is in a package build; a local build that contains it must
      have a build number below 1000, under every CI build.
29. **History, one line per change** (owner, 2026-12-08; mock-up
    `artifacts/concepts/d-history.png`). Only how the stored history is shown changes.
    - Entries are grouped by day under "Today", "Yesterday", then the date.
    - A row: an icon for the resulting setting (the Secured line icon when encrypted
      with no fallback, the Partly Secured icon for fallback, the eye otherwise), then
      "<from> → <to>" with the "to" label in semibold, using Home's labels (Quad9,
      Cloudflare, Your router, A server on your network, Not recognized). A connection
      seen for the first time: "First seen → <label>". Second line, 12: "<connection> ·
      by DNS Guardian, at your request", "· from the network" or "· origin unknown".
      The time is at the right.
    - The row opens to show "From" and "To": the addresses on one line, then the
      encryption setting and how it was set ("provided by the network", "set on this
      PC"). The DNS over HTTPS address is not shown here.
    - A screen reader reads a row as one sentence with the full detail, open or not.
    - Introduction: "Changes to DNS settings seen on this PC. Settings only, never your
      lookups or the websites you visit." `Clear this list` stays.
    - Explain my DNS gains a last section before the closing note, "When settings
      change": "DNS Guardian notices changes of DNS settings on this PC, including
      changes made while it was not running. It reports a change; it never undoes one
      by itself."
    - Engineering, where the request was silent: servers with differing settings read
      "Servers differ: no encryption, DNS over HTTPS, fallback allowed", weakest first,
      and the icon is the weakest; no servers reads "No DNS servers"; a provider and a
      router together read "Quad9 and your router". The sentence under the list about
      why most origins are unknown ("Windows does not tell apps which program changes
      DNS settings...") is no longer on the page, as in the mock-up; it is shown
      nowhere now.
30. **After the review of the second screenshots** (owner, 2026-12-08):
    - History row: the time is at the right of the first line, so that the second
      line has the row's full width.
    - History, opened row: the DNS over HTTPS address of that entry is a further line,
      12, under its setting, for From and for To. This replaces "not shown here" in
      item 29: a past entry's address is the evidence when something changes DNS to an
      unknown encrypted server.
    - "When settings change" on Explain my DNS has a third sentence: "Windows does not
      tell apps which program changes DNS settings, so most changes DNS Guardian did
      not make are of unknown origin."
    - "Servers differ: ..." is approved as written.
    - Text made in code takes its secondary color from a style, so that it follows
      the theme. Before, the brush was looked up once in code.

31. **Ten fixes from a review against the two people of section 1** (owner,
    2026-12-08; mock-up `artifacts/concepts/d-decision.png` for the first three).
    Nothing here changes how DNS is modified; the helper's own checks stay as they
    are and stay authoritative. The sixth item below removes one path that modified
    DNS.
    - **The decision on Home.** Under `Use Quad9`, two lines replace "Windows asks for
      your approval first": "Sets encrypted DNS from Quad9, a non-profit." and "Windows
      asks you first, and you can undo it." Where the first line had more to say it is
      kept: "Replaces <provider> with Quad9, with encryption required.", "Replaces it
      with Quad9, with encryption required.", "Sets Quad9 again with encryption
      required, which turns the unencrypted fallback off." The second line is always
      as written. Both are the button's help text for a screen reader.
    - **The shield.** Every button that raises the Windows prompt carries a shield
      before its label: `Use Quad9` (Home, Change DNS), the three buttons under "Other
      options", `Restore previous settings` on a result card, `Use automatic DNS` on
      Home. Accessible names are unchanged. Engineering note: the shield is Windows' own
      colored one, the stock icon SIID_SHIELD, read at run time (`UacShield`, in
      `Controls`: SHGetStockIconInfo, then SHDefExtractIcon at 16 times the window's display
      scale, shown at 16 by 16 and read again when the scale changes); no copy of it ships.
      It stays colored in a contrast theme, as Windows draws it on its own buttons, and a
      screen reader does not see it. Where Windows gives no icon, the control shows the
      plain outline shield of the Windows icon font (EA18), which was the first version,
      drawn as in the mock-up; the font's "Admin" glyph (E7EF) had been tried before it
      and reads as a window with a badge. The confirming buttons of the three questions
      that lead to the prompt (`Use without blocking`, `Use Windows Defaults`, `Change
      anyway`) carry the shield too, through a button style each of those dialogs sets;
      the other questions do not (decision 173).
    - **Undo on the result card.** After a `Use Quad9`, `Use Quad9 without malware
      blocking` or `Use automatic DNS` that was made and kept, the card has `Restore
      previous settings` at the right, also when the change was made but could not be
      confirmed. Not on the result of a restore, not on "Nothing was changed", not
      after a change that was put back.
    - **The change stays on Home.** A change no longer moves the window to Change DNS.
      Wherever it starts, the window shows Home, and the place of `Use Quad9` shows:
      "Waiting for your approval" / "Windows is asking whether DNS Guardian may change
      DNS settings. Nothing changes until you choose Yes."; then "Checking that the
      Internet still works" / "Up to 30 seconds. If it stops, your previous settings
      are put back.", during which Home shows the state Windows reports (read once
      when the watch begins; shown only, never recorded or notified about while a
      change runs); then the result card. The earlier titles "<what was set>. Watching
      your connection" are gone. The progress card on Change DNS is gone.
    - **No prompt for nothing.** On Change DNS, "In use" stands in place of the button
      of Quad9, Quad9 without malware blocking or Automatic DNS when the last check
      shows exactly that on every connection DNS Guardian changes: for a Quad9 choice,
      exactly its IPv4 and IPv6 servers, each with encryption required; for automatic
      DNS, no servers set by hand and no encryption settings left on the connection.
      Anything short of that keeps the button, and the helper decides. The row
      "Previous settings" is shown when the newest entry of the history was made by
      DNS Guardian and DNS Guardian has not restored since it was started, or when
      the history is empty; it is hidden when something else changed the settings
      last. Engineering notes: whether DNS Guardian's last change before a restart was
      itself a restore cannot be told from the history, so the row is then offered;
      and the row is hidden whole, because no wording was given for it.
    - **Result cards.** No "Technical detail" line on a result that needs no
      attention. Warnings and errors keep it.
    - **Shorter dialogs and Settings.** `Use Quad9 without malware blocking?`: "Quad9
      still encrypts your lookups, but no longer blocks websites known to spread
      malware or steal passwords. Choose this only when Quad9 blocks a website you are
      sure is safe." `Use automatic DNS?`: "Your Wi-Fi and Ethernet connections will
      take their DNS servers from the network. Lookups are then usually not encrypted.
      Your current settings are saved first." Settings, Notifications: "Tells you when
      DNS stops being secured, becomes secured again, or changes provider.", with the
      former text under a closed "More". Settings, Start with Windows: the switch and
      "Starts in the notification area when you sign in. It only observes." A further
      line shows only when Windows or an organization decides the switch.
    - **Plain words on Home.** `DNS Secured`: "Website lookups are set to be
      encrypted". `DNS Not Secured`: "Website lookups are not set to be encrypted". `No
      Internet`: "DNS cannot be checked without a connection". The others are
      unchanged.
    - **"Keep my DNS settings when DNS Guardian is closed" is removed** (the owner's
      revision of the decision of 2026-12-06): the setting, the dialog on exit, going
      back to automatic DNS on exit, and the card "Set your DNS provider again?". Exit
      from the tray exits. On Settings, in its place: "The settings you apply are
      Windows settings. They stay when DNS Guardian is closed or uninstalled." The two
      stored values that only this needed (the setting, and the provider last set
      through the app) are no longer kept; a file that has them is still read. Kept,
      as told to the owner beforehand: Exit is refused while a DNS change is running,
      and the window comes forward instead.
    - **One explanation.** The Explain my DNS page is gone. Details has, in order: its
      sentence, the connection cards, the settings note; three closed sections, "What
      this means", "What you can do" and "When settings change", with the page's texts
      unchanged; the last change; the rows `History` and `Technical details`; and the
      closing note "This explanation is written on this PC from your current settings.
      Nothing about your DNS is sent anywhere." Not moved, because Details or Technical
      details already says it: "Who answers your lookups" (the connection cards name
      who answers each connection), the reasons (the sentence at the top of Details,
      and "Why this status" on Technical details), and the expander "Technical
      details" (the Technical details page). Also not moved, and not strictly a
      duplicate: the page's first line, "For <state>, as checked today at <time>.";
      the state is in the window's title and the time in Home's footer, and the
      sections are rewritten with every check.
    - **Start with Windows, offered once.** A card, the first time Home has no other
      card to show: "Start with Windows?" / "DNS Guardian then watches from the
      notification area and tells you when your DNS protection changes. It only
      observes.", with `Turn on` at the right and a close button named "Close this
      offer". `Turn on` is the switch on Settings. Engineering notes: the card is
      offered only while that switch is off and can be turned on here, so not when it
      is on already or when Windows or an organization decides it; it is recorded as
      offered when it is first on screen (`HasOfferedStartWithWindows`), and stays
      until it is closed or the app ends. Order of Home's cards: the result of a
      change, the organization or VPN card, the introduction, this offer.

32. **Corrections from the design session's audit of wording against the code**
    (2026-12-08; request `artifacts/research/audit/request-for-development.md`, a
    working paper that is not in the repository). Wording only. Each replaces the
    text given earlier in this section, including two texts of decision 31:
    - Progress on Home: "Up to 30 seconds. If it stops, your previous settings are put
      back." is now "Less than a minute. If it stops, your previous settings are put
      back." The decision can come up to 36 seconds after the change.
    - Dialog `Use Quad9 without malware blocking?`: "Quad9 still encrypts your
      lookups, but no longer blocks ..." is now "Your lookups are still set to be
      encrypted, but Quad9 no longer blocks ...". Windows encrypts the lookups.
    - The organization or VPN card and the Technical details summary: "DNS Guardian
      asks (will ask) you to confirm before changing DNS." is now "... before it sets
      Quad9." A restore or going back to automatic DNS is not questioned.
    - "What you can do": "... and they are put back if the Internet stops working." now
      ends "... stops working right after the change."
    - Change DNS, "Why DNS Guardian sets only Quad9", the two descriptions: "A free,
      non-profit DNS service based in Switzerland. It does not keep a record of your
      IP address." is now "A free DNS service run by a non-profit based in
      Switzerland. Quad9 states that it does not keep a record of your IP address.";
      "The same free, non-profit DNS service as Quad9, with the same privacy: it does
      not keep a record of your IP address." is now "The same service from Quad9. Quad9
      states that it does not keep a record of your IP address."

33. **Wording approved by the owner after the audit** (2026-12-08; the design
    session's second request, a working paper that is not in the repository). Each
    replaces the text given earlier in this section. Nothing changes when or how DNS
    is modified.
    - **`Verify now` is `Check again`** everywhere: Home's footer button (name and
      tooltip; access key Alt+C), the tray menu (`&Check again`), "Choose Check
      again." under "What you can do", "requested with Check again" on Technical
      details. Sections 1 to 5 were changed to say `Check again` at the owner's
      request (2026-12-08); earlier items of this section that say `Verify now`
      mean this button.
    - **DNS Partly Secured.** Home: "Encrypted, but Windows may fall back to
      unencrypted DNS" (was "Not fully private: ..."). Details, first line: "Lookups
      are set up to be encrypted, but Windows may fall back to unencrypted DNS." (the
      opening "Not fully private." is gone).
    - **Encryption labels.** Home's line and tooltip: "encryption required",
      "encryption preferred, unencrypted fallback allowed", "encryption not
      confirmed", "not encrypted". On the Details cards the first two are followed by
      "(DNS over HTTPS)". History and Technical details share one set: "DNS over HTTPS
      required", "DNS over HTTPS, unencrypted fallback allowed", "no encryption",
      "encryption not confirmed". Engineering note: "unencrypted fallback allowed" is
      used on Home too, so that the fact is said one way; it makes Home's sentence for
      a screen reader two words longer.
    - **"What this means"** for DNS Secured and DNS Partly Secured ends: "The provider
      that answers your lookups still sees them. Encryption hides them on the way
      there. Some apps, such as web browsers, can use their own DNS. DNS Guardian
      reports Windows' settings only."
    - **Details.** Closing note: "This explanation is written on this PC from your
      current settings. DNS Guardian does not send it anywhere." "When settings
      change", third sentence: "DNS Guardian cannot tell which program changes DNS
      settings, so most changes it did not make are of unknown origin."
    - **Change DNS.** Quad9: "Encryption required. Quad9 states that it blocks websites
      known to spread malware or steal passwords, and that it does not keep a record
      of your IP address." Restore row: "What your connections had before DNS
      Guardian's last change"; what that was is not shown under it, because after a
      restart the app cannot tell whether a restore has already used it up. "Why DNS
      Guardian sets only Quad9" ends: "After it sets Quad9, DNS Guardian has Windows
      look up Quad9's own name once, to check that Quad9 answers." The two blocking
      descriptions begin "Quad9 states that ...".
    - **Result and progress.** After a kept `Use Quad9`: "Windows reported Internet access
      after the change (owner, 2026-12-13; it was "Windows still reports Internet
      access", which stopped being true when the Internet went later while the card
      was still shown). Your previous settings are saved. This is a Windows setting, so it stays
      if DNS Guardian is closed or removed." When the test lookup fails: "A test lookup
      through <name> got no answer, so your previous settings were put back. Try again
      later." While Windows asks: "... Nothing changes until you approve."
    - **Settings.** "The settings you apply are Windows settings. They stay when DNS
      Guardian is closed or uninstalled. To go back first, use Restore previous
      settings or Use automatic DNS." Notifications, under "More": "... and when
      something other than DNS Guardian changes your DNS provider while DNS is secured
      or partly secured."
    - **Technical details.** New section "What stays on this PC": "Your saved previous
      settings are kept in <folder> until an administrator deletes that folder." (the
      folder is the helper's own path) and "After you go back, Windows keeps an unused
      encryption entry for each Quad9 address. It does nothing unless that address is
      set again." The heading is engineering's. "Signs of an organization": "... no
      names of organizations or accounts are kept or shown.", because Windows hands
      the app such names with its answer and the app discards them.
    - **Said once: the app keeps running.** The first time the window is closed while
      the app stays in the notification area, one notification: "DNS Guardian is still
      running" / "It stays in the notification area so it can tell you when DNS
      settings change. To exit, right-click its icon and choose Exit." Remembered as
      `HasSaidAppKeepsRunning`. Not governed by the notification setting.
    - **The result of `Turn on`.** The Start with Windows card stays, and its text
      becomes "Start with Windows is on. You can turn it off in Settings." with a
      `Dismiss` button. When Windows refuses, the text is the one Settings shows for
      that state. Engineering's, for the case that Windows leaves the switch off
      without a reason: "Start with Windows is still off. Windows did not turn it on."
    - The package description Windows shows: "Shows whether your PC's DNS lookups are
      set to be encrypted."

34. **Quad9, an About block, and "open source"** (owner, 2026-12-08; the design
    session's third request).
    - "Why DNS Guardian sets only Quad9" on Change DNS ends: "DNS Guardian is not
      connected with Quad9." The same sentence is in `docs/privacy.md` and in the Store
      listing draft, and the release checklist asks whether it is still true.
    - Settings ends with a heading "About" and two lines: "Published by <publisher>."
      (the package's own publisher display name, not typed a second time) and the four
      documents "Privacy policy", "Terms of use", "License agreement", "Source code",
      separated by a middle dot. A document with an address is a link that opens in the
      default browser; one without is followed by "(not published yet)". While none
      has an address, the line is one sentence instead (owner,
      2026-12-08): "Privacy policy, Terms of use, License agreement and Source code:
      not published yet." The addresses are fixed values in `PublishedAddresses`; only an
      https address counts as one.
    - A Store release must not ship with a placeholder:
      `build/Assert-PublishedAddresses.ps1` fails while an address is empty.
      Engineering note: no script builds the Store package yet, so the check is a
      script of its own, on the release checklist, to be the first step of that script.
    - "open source" is removed where the documents said it of DNS Guardian as a fact:
      the README's first sentence, the draft letter to Microsoft and the listing draft.

35. **Button and link levels, in the brand teal** (owner, 2026-12-08; drawing
    `artifacts/concepts/d-cta.png`). No control does anything different and no wording
    changes.
    - **Four levels.** Primary, filled teal: `Use Quad9` on Home and on Change DNS,
      and only when the app recommends it; at most one on a screen. Secondary, the
      ordinary button: `Restore`, `Restore previous settings`, `Use` (both), `Turn
      on`, `Dismiss`, `Show a test notification`, `Clear this list`, the helper check,
      and every dialog button. Quiet: `Check again`, `Details`, More, Back, closing a
      card. Link, teal and underlined: navigation and explanation only ("See what was
      found", the heading "Why DNS Guardian sets only Quad9", the About links); a link
      never changes a setting.
    - **Rules.** Color points only to the more protective choice: a button that
      lowers protection is never primary. `Turn on` stays secondary. With signs of an
      organization or a VPN, `Use Quad9` is secondary on Change DNS as well as on
      Home. Teal means secured and the way to it, and nothing else.
    - **Side by side, the preferred choice is on the right.** In the dialogs that is
      `Cancel`, which is also the default button. No other place has two buttons, or
      a button and a link, in one row, so nothing moved.
    - **Colors.** The window's accent is the teal ramp, defined once in `App.xaml`
      (800 `#0B4C54`, 700 `#0A626B`, 600 `#0B7880`, 500 `#0F9194`, 400 `#2BB1B1`, 300
      `#5FD3CF`, 200 `#95DFDB`) under the names the Windows controls look up, so the
      switch, the progress ring and links take it too. Primary button: light theme
      600 with white text (5.2:1), under the pointer 700 (7.1:1), pressed 800 (9.7:1);
      dark theme 300 with black text (11.7:1), under the pointer 200 (13.9:1), pressed
      400 (8.0:1). The standard Windows treatment under the pointer and pressed was
      not kept: it gives 4.4:1 and 2.6:1 in the light theme and 3.1:1 pressed in the
      dark theme. Links: 700 in the light theme (6.4:1 on the page), 200 in the dark
      theme (10.8:1). Contrast themes have no such entries and keep Windows' colors.
    - **Engineering notes.** "Why DNS Guardian sets only Quad9" stays an expander,
      because nothing a control does was to change; its heading is drawn as a link.
      The drawing shows it as a bare link. Windows fills a dialog's default button
      with the accent color, which would have made `Cancel` teal; inside the app's
      dialogs the default button is drawn as an ordinary one
      (`DialogButtonResources.xaml`) and keeps the focus. A future dialog whose
      preferred answer confirms: `ContentDialog` puts its primary button on the left,
      so the confirming action would be given as the dialog's secondary button, which
      is drawn to the right of the primary, with `Cancel` as the primary on the left;
      not built.

36. **From the acceptance pre-check of build 0.1.1092.0, and the review of decisions 33
    and 34** (owner, 2026-12-08; the design session's fifth request). Nothing lets DNS
    change without the person's own action and the Windows prompt.
    - **When `Restore previous settings` is offered**, on Change DNS and on a result
      card: exactly while DNS Guardian made a change that was kept, has not put those
      settings back since (by a restore; a later change that is put back leaves an
      earlier kept one restorable), and nothing else has changed the DNS settings of the
      same connections since. Not on a fresh PC, after a declined prompt, or after a
      put-back alone. A change on another adapter, or a new adapter, does not hide it;
      a network supplying other servers does not either. The app keeps a note of its
      own for this (`KeptDnsChange`, in `preferences.json`: the time and the
      connections' identifiers), which does not depend on the History list. It is a
      hint for what is shown; the helper decides what can be restored. Engineering
      notes: on a PC upgraded from a build without the note, it is started once from
      the history, when the newest entries are DNS Guardian's own; if that change was
      itself a restore, the row is offered once too often, the helper answers that
      there is nothing to restore, and the note is dropped.
    - **One thing at a time on Home.** After `Use automatic DNS` was kept, and after a
      change was put back, the result card stands in for the action: `Use Quad9` and
      its two lines are not shown until the card is closed. After a declined prompt or
      "Nothing was changed" the action stays. The Start with Windows offer is made
      only when Home has no action to offer and no other card; until then it waits and
      is not counted as made.
    - **Layout.** The lock is at the same place in all states, with or without a card,
      for one window size and Text size. The card is part of the scrolling column, so
      nothing is drawn over the state, its sentence, the action or its lines; when
      they do not all fit, Home scrolls as one and the footer stays. The band above
      the lock gives way first: it is where the usual column would be centred, but
      never so low that a card of the usual height no longer fits under the column,
      and at least 8. Engineering note: at the default size this moves the lock up by
      about 40 compared with build 0.1.1095.0.
    - "The change was undone" has no "Technical detail" line. Such a line stays only
      where something failed and is unresolved.
    - The block shown while a change runs is centred: the ring above, the bold line
      and the caption under it.
    - **A change that was put back** gets one row in History, "The change was undone",
      "<connection> · put back by DNS Guardian", and Details says "Last change: ...,
      <connection>, made by DNS Guardian and put back." The second line and the Details
      wording are engineering's.
    - Restore row on Change DNS: "From before DNS Guardian's last change".
    - **Paragraphs.** "What this means" is four short paragraphs; "Why DNS Guardian
      sets only Quad9" is three, with "DNS Guardian is not connected with Quad9." at
      the end of the first. Under it, each provider is one description and one
      statement ("Quad9 states that it does not keep a record of your IP address,
      that it blocks ..., and that it checks signed answers for tampering (DNSSEC)."),
      then the DNS servers and the DNS over HTTPS address on their own small lines.
    - Every page opens with its sections closed, each time.
    - In a contrast theme the shield and the label of a button stand on the button's
      own ground, not in two boxes.
    - Not changed: "Only when Quad9 blocks a website you are sure is safe" still ends
      with one word on its own line; no shorter wording was given. "Preview" in the
      title bar at Text size 200% is left: the word is in every build until release
      and goes then.

37. **From the acceptance run on build 0.1.1099.0** (2026-12-09). Three corrections
    to decision 36 as built; no wording changes.
    - The Start with Windows offer is not made while a change is running. Before, it
      appeared under "Checking that the Internet still works", because Home then
      shows the state the change led to, which offers no action.
    - A change that was put back gets its History row also when Windows reports no
      connection afterwards, as with a cable pulled: the row then names the
      connection from before the change.
    - The Close button after the window is closed with its X and opened again: the
      pointer's leaving is now told to the child window that draws the title bar's
      buttons, when the window is hidden and when it is shown. The first attempt
      told the window itself and did nothing. The fault could not be made from the
      developer's shell, where sent pointer input does not act on the app's title
      bar. The owner tried build 0.1.1100.0 by hand on the development PC on
      2026-12-09: closed with the X and opened again, the Close button is not red
      with the pointer off the title bar. Whether that PC showed the fault on an
      earlier build was not checked. The acceptance guests, which did, show it
      on build 0.1.1100.0 as before: red after 10 of 10 reopenings, at 100% and
      at 150%, from the tray and from the Start menu, also with the pointer moved
      in small steps, until the pointer has been on the Close button itself
      (narrow replay of 2026-12-09). So this attempt does not work on the guests,
      and whether it does anything on a real PC is not known. Open: the owner's
      decision whether this is a matter of the guests or of pointer input sent by
      the test harness. Answered in item 104: it is a platform fault (issue 12232),
      and `WM_NCMOUSEMOVE` with `HTNOWHERE` mends it.

38. **What the notification-area icon does when clicked** (owner, 2026-12-09; request 7
    of the design session). On the owner's PC a left click appeared to do nothing: the
    code waited for a possible double-click and then showed the menu.
    - **Left click** opens the window on Home at once. Opened from the icon or its menu
      while hidden, the window goes to the corner of the work area nearest the icon, on
      the monitor that holds the icon, 12 units inside, and is made smaller when the
      work area is smaller than the window. It stays an ordinary window. Already open,
      it is brought forward and not moved. From the Start menu or a notification it
      opens where it was.
    - **Double-click** is two left clicks; the second finds the window open. When the
      window opened under the pointer (an icon in the overflow), the page takes no
      pointer input for one double-click time, so the second click lands on nothing.
    - **Keyboard:** Enter and Space on the focused icon open the window; the
      context-menu key and Shift+F10 show the menu. For this the icon now uses the
      current style of icon messages (`NOTIFYICON_VERSION_4`). Before, Windows reported
      the keyboard as mouse clicks, so Enter and Space led to the menu after the wait.
    - **Menu:** the state line (default, bold); then `Use Quad9…` when Home recommends
      `Use Quad9` (not with signs of an organization or a VPN), otherwise
      `Use automatic DNS…` when Home offers it or when the state is `DNS Secured` and
      Change DNS offers it, otherwise nothing; a separator; `Exit`. Neither while a
      change runs, and not the action a result card stands in for on Home.
      `Use Quad9…` opens Home and puts the focus where every opening puts it.
      `Use automatic DNS…` opens the window and shows "Use automatic DNS?" with `Cancel`
      as the default. `Check again` left the menu; a window that comes back from being
      hidden checks again by itself. `Restore previous settings` is not in the menu.
    - **Tooltips:** `Opens DNS Guardian.` / `Opens DNS Guardian to set encrypted DNS from
      Quad9. Nothing changes until you confirm.` / `Opens DNS Guardian to go back to the
      network's DNS, usually not encrypted. Nothing changes until you confirm.` /
      `Closes DNS Guardian. Your DNS settings stay as they are.` Done on the native menu:
      Windows tells the menu's owner which item is highlighted, and one standard Windows
      tooltip control is shown to the left of that item (to the right when there is no
      room). For the standard look the app now loads version 6 of the Windows common
      controls. The tooltip is light also when Windows is in dark mode, as the native
      menu is.
    - **A known limit, accepted by the owner on 2026-12-09: Narrator.** A screen reader
      reads the items' names and not the tooltips. The annotation Windows documents for menu items
      (`IAccPropServices::SetHmenuPropStr`) was built and tried on local build
      0.1.709.0: it reported success, and neither a help text nor a changed name reached
      a reader of the menu, so it was removed. The window says the same before any
      change.
    - Not tried on the development PC, which has one monitor at 125% and where sent
      pointer input is not used: a second monitor, 150%, a real double-click with the
      icon in the overflow, and whether the window takes the keyboard focus when opened.

39. **Pages built the way Windows Settings builds them** (owner, 2026-12-09; request 8
    of the design session). The owner's priority: "familiarity, ease of use and minimal
    friction come before distinctiveness."
    - **The pattern.** A page is a large, left-aligned title and a stack of cards.
      Every card has an optional icon, a title, an optional description of one or two
      lines in the secondary text color, and at most one control at its right end: a
      switch with its On or Off word, a button, or an arrow. Cards of a group sit four
      pixels apart; a group has a small heading. An expander is a card with an arrow,
      its rows inside the same surface. Almost no loose text. Switches, not check
      boxes. In a narrow window, which is this app's ordinary window, the control
      moves under the text of its card.
    - **How it is built.** The cards are the Windows Community Toolkit's `SettingsCard`
      and `SettingsExpander` (package `CommunityToolkit.WinUI.Controls.SettingsControls`
      8.3.261208, MIT), referenced as a package with no source copied. It was built
      against Windows App SDK 1.8 and runs on 2.7 as it is. It brings `Triggers`,
      `Helpers`, `Extensions` and `CommunityToolkit.Common`; none of the five names a
      network or process type. The teal accent of decision 35 reaches the switches
      through the app's accent colors. One spacing and one group-heading style, in
      `App.xaml`, serve every page.
    - **Settings** (the pilot): `Notifications` is an expander with the switch, the
      long explanation as a row and `Show a test notification` as a row with the button
      `Show`; `Start with Windows` is a card with the switch, whose description is the
      ordinary sentence or, when Windows or an organization decides the switch, the
      sentence for that case, and `Open Windows startup settings` is a card of its own
      when it applies; under `Good to know`, `Your DNS settings stay in Windows` (its
      arrow opens Change DNS) and `DNS Guardian keeps running when you close the
      window`; under `About`, one card `DNS Guardian`. The check box `Notify me when
      DNS protection changes` and the expander `More` are gone.

40. **Home as a status row and cards** (owner, 2026-12-09; request 8 of the design
    session, part D; the model is the Windows Update page). This replaces the centred
    Home with its line (decisions 26 to 29 and the layout rules of decision 36): the
    line from This PC through the lock to the provider, its end icons and captions,
    the footer, the `Details` button and the More menu are gone.
    - **The status row.** The state mark at the left, 64 units. Beside it the state
      name (the level 1 heading, a polite live region), the state's sentence, and a
      caption: who answers as the far end of the line named it, "·", "Checked today at
      <time>", and `Check again` as a quiet icon button (Alt+C; the focus goes there
      on opening). At the right end the action when Home has one: `Use Quad9` filled
      when it is recommended, ordinary with signs of an organization or a VPN;
      `Use automatic DNS` ordinary. When fewer than 260 units would be left for the
      words beside it, the action goes under them, at the right: the ordinary case
      in the default window. Under the row, aligned with the words, the action's
      lines; while a change runs, the ring with its two lines in their place.
    - **The card slot**, one card at a time, with the rules it had.
    - **One card per connection** (icon and description replaced by decision 45): the icon of what answers, the connection's name,
      and "<who answers> · <setting in plain words>", for example "Your router · not
      encrypted". Its arrow opens Details. Added by the developer, because Details
      and Technical details would otherwise be out of reach: when there is no
      connection to show, one card named `Details` stands in.
    - **Three cards that lead on**: `Change DNS` ("Quad9, previous settings, automatic
      DNS"), `History` (the "Last change: …" sentence, or "No changes seen yet."),
      `Settings` ("Notifications, Start with Windows, About"). No heading over them:
      the request's text names none, and its drawing's "More" is not in its list of
      new words.
    - It is one column that scrolls; nothing covers anything. The column is as wide as
      the window, up to 900 units, at the left.
    - In the default window (460 by 640 units) Home leaves empty, measured on local
      build 0.1.714.0 at 125%: about 17% of the height in `DNS Not Secured` with
      `Use Quad9`, about 30% in `DNS Secured` and `No Internet` without a card, and
      nothing with a card in the slot, where the last card can need scrolling.

41. **Details, Change DNS, Technical details and History as card pages** (owner,
    2026-12-09; request 8, part D).
    - **Details.** The lead sentence, the connection cards and the caption stay. The
      three sections are expanders with an icon each. "Last change: …" is the
      description of the `History` card; `Technical details` has the description
      "Addresses, encryption settings and what stays on this PC".
    - **Change DNS.** The lead sentence stays. `Quad9` with its `Recommended` tag is a
      card with today's sentence as its description and `Use Quad9` as its control.
      `Other options` is an expander with three rows. `Why DNS Guardian sets only
      Quad9` is an ordinary expander header, no longer drawn as a link.
    - **Technical details.** Every group is a card: its name, and under it what was
      read, in the words it had. `DNS servers and encryption settings` is an expander
      that is open when the page opens, with rows `IPv4` and `IPv6` and a `Copy`
      button that puts the group's text on the clipboard and sends nothing anywhere.
      The administrator helper check has its button on its card. Build is last.
    - **History.** Its rows are four pixels apart, as cards are. They were Windows'
      own expanders already, with the corners, padding and text styles of a card, so
      nothing else was changed.
    - **Where Settings wins over the request's text.** The request asks for a card's
      button "under the text, at the right" in the narrow window. Windows Settings and
      the toolkit put a wrapped control under the text at the left, and the request
      says that Settings wins where the two disagree. So it is at the left on every
      card. Home's status row is not a card and keeps its action at the right, as the
      Windows Update page does.
    - **Cards that lead somewhere.** The toolkit's card claims to UI Automation that it
      can be invoked and does not provide the means (an Invoke failed on local build
      0.1.715.0). `PageLinkCard` is that card with an automation peer of the app's own:
      a button, named by the card's title, described by its description, that can be
      invoked. No toolkit source is copied.

42. **The title bar** (owner, 2026-12-09; request 8, part E).
    - The visible title is `DNS Guardian`. The state is no longer in the visible title
      bar; it stays in the window's title ("DNS Guardian - DNS Secured"), which the
      taskbar, Alt+Tab and a screen reader use. Checked on local build 0.1.717.0: the
      window's title keeps the state after the title bar's text is the name alone.
    - `Preview` or `Simulated` stays as the subtitle, except in a package for the public
      (build property `DnsGuardianPublicPackage`, set by `-Release`), which shows the name
      alone (decision 176). `Simulated` is never removed.
    - Back is the title bar control's own back button: shown on a page, hidden on
      Home, named "Back to Home" or "Back to Details" with the tooltip "… (Alt+Left)".
      The page's own Back button is gone. Alt+Left works as before. The mouse's back
      button now goes back too; before, it did nothing.
    - On a page the keyboard focus starts on Back, in the title bar, so never on a
      button that changes DNS.
    - Each page title is in the large page-title style, at the left, at the top of
      the content.
    - The three window buttons and the code that matches them to the theme
      (issue 21) and tells them the pointer left are not touched.
    - **Checked, and not checked.** On the development PC the app was switched
      between light and dark twenty times on a page with Back shown, closed to the
      tray and reopened: one process throughout, no error entry, the window buttons
      visible. The contrast-theme switches of issues 27 and 28, and Windows' own light
      and dark switch, were **not** run: the developer does not change Windows
      settings on that PC. They are for the acceptance session and the owner before
      this is merged. If they bring a fault back, this is one commit to revert, after
      which Back returns to the page.

43. **After the review of request 8** (owner and design session, 2026-12-09). The
    developer's four departures in decisions 40 to 42 and `PageLinkCard` are accepted.
    - Home's caption wraps, and `Check again` stays in view, at the smallest window
      width. That was so since local build 0.1.714.0; the picture the review saw was
      from 0.1.713.0.
    - Technical details, `All network adapters`: an expander, closed when the page
      opens, with one row per adapter (its name, and each fact as a label and a
      value: `Kind`, `Included` or the other first words of the reason, `Device`,
      `Adapter ID`, `IPv4 DNS`, `IPv6 DNS`) and a `Copy` button that copies the group
      as the text it was. No fixed-width block. `Kind` is a new label.
    - Settings: the long paragraph inside `Notifications` has the text style of a
      card's description.
    - **Window buttons white on the light title bar (issue 28).** The review asked
      whether the faint buttons in two light captures were only an inactive window.
      They were not: in an active window, copied from the screen, the buttons'
      brightest point was 255 on a bar of 243 and no point was darker than the bar,
      which is what issue 28 reports. It could be made on the development PC with the
      test build, which can show light content while Windows is in dark mode: the app
      starts dark, the content turns light, and the buttons stay white although the
      title bar's theme is named Light. It was there before request 8 (a capture of
      the build of 2026-12-08 measures the same). Mended by naming the color of the
      three symbols as well as the theme: black on light, white on dark, a grey for a
      window that is not in front, and none in a contrast theme. Measured after it:
      darkest point 0 on the light bar, also after dark and light again. Still for the
      acceptance session: the same with Windows' own switch and after a contrast
      theme, which is how issue 28 was found (step y9), and whether issue 27 is
      affected.
    - **A click on the tray icon with the window open behind another window** did
      nothing that could be seen (owner, build 0.1.1106.0). The window now asks
      Windows for the foreground directly, restores itself when minimized, and, when
      Windows refuses the foreground, is put above the other windows without taking
      the keyboard. It is not made a topmost or modal window: it would then stay over
      whatever the person turns to next. Not confirmed on the development PC, where a
      real click cannot be sent and a window could not be staged behind another by
      script; the owner's own click is the check.

44. **After the acceptance pre-check of build 0.1.1107.0** (owner, 2026-12-10; issues
    29 and 30).
    - **The smallest window (issue 29).** The rule is the owner's: at the smallest
      size the window allows, at every display scale and every Text size, no text or
      control is cut off or covers another, and that size fits the screen's work
      area. The numbers: 360 by 480 in the units a person sees at every display
      scale; the width grows with Windows' Text size by 100 units for each whole
      step (410 at 150%, 460 at 200%, 485 at 225%) and the height does not, since
      every page scrolls; neither is ever more than the work area of the screen the
      window is on. It is worked out again when the display scale changes, when Text
      size changes and when the window moves, and a window that is then too small is
      made larger at once. Before, it was worked out once, when the window was made.
      Once Home has been fitted, the smallest size is Home's fitted size instead, with
      these numbers as its floor (item 107).
    - **The title bar.** The app's name comes first and is shown whole. "Preview" is
      shown only where both fit whole; where they do not, it is left out, not
      shortened and never under the window buttons.
    - **Tooltips (issue 30).** The tooltips of Back, of `Check again` and of the X
      of a card on Home are shown under the pointer only, not when the keyboard
      focus arrives. Back takes the focus whenever a page opens, and no place beside
      these buttons is free of text at every window size. The developer's choice
      among three: the others were a tooltip to the right of Back, over the app's
      name, and no tooltip at all. What a person using only the keyboard loses is
      the written name of an icon and the hint "Alt+Left"; the names are still given
      to a screen reader.
    - **Settings and a screen reader.** The switches `Notifications` and `Start with
      Windows` carry their card's description, so that title, description and state
      are in one place. The header of the `Notifications` card still has the same
      name as its switch: that is how the toolkit's expander is built, and renaming
      either is a wording decision that was not asked for.
    - Not confirmed on the development PC, where Windows settings are not changed:
      Text size above 100%, a change of display scale while the app runs, and the
      tooltips under a real pointer.

45. **A VPN is told from your own connection** (owner, 2026-12-09, request 9; amended
    2026-12-10). This replaces, for connection cards, what decisions 40 and 43 say about
    their icon and description.
    - **Icons.** A connection card's icon is the kind of connection, with the glyph
      Windows uses (Segoe Fluent Icons): Ethernet `E839`, Wi-Fi `E701`, VPN or virtual
      network `E705`, cellular `EC3B`, Bluetooth `E702`, anything else `E968`. It no
      longer shows where lookups go.
    - **Which connections get a card.** Every adapter Windows reports as connected that
      has DNS servers, because that is where lookups can go. Not only those with
      Internet access.
    - **Two groups,** only when a VPN or virtual network with its own DNS servers is
      active: `Wi-Fi and Ethernet`, then `VPN or virtual network`, on Home and on
      Details. On Home the cards that lead on follow after a gap of 16 units. Within a
      group the connection Windows prefers for the Internet comes first (the one
      Windows names as its Internet connection), then those with Internet access, then
      Windows' own order. Windows names one preferred connection, not a full order.
    - **Internet access on a Wi-Fi or Ethernet card.** The description begins
      `Internet access`, `Limited Internet access` (a network that asks for sign-in),
      `No Internet access` or `Internet access not reported`, from Windows' own report
      for that connection; never a guess, never a test. While Windows reports no
      Internet access for the PC as a whole the card keeps the sentence it had, which
      already says so. On Details it is the row `Internet`.
    - **Not on a VPN or virtual-network card on Home** (owner and design session,
      2026-12-10). Windows reports a tunnel as a connection without Internet access of
      its own while traffic goes through it (seen with WireGuard and Tailscale), and
      "No Internet access" there would read as "the VPN is down". On Details the row
      `Internet` stays, with "None of its own, as Windows reports" in that case.
    - **A card's own mark.** On Home at the right end of the card, before the arrow; on
      Details at the right of the card's first line: the eye or the lock in the color of
      that connection's own state. For a VPN or virtual network it is a gray
      information sign unless Windows holds required encryption for it (amendment): the
      tunnel may encrypt those lookups itself.
    - **A VPN or virtual-network card.** On Home: "<from>", then on
      a second line "<Its own DNS, or the provider> · <assessment>. A VPN usually uses
      its own DNS. Not managed by DNS Guardian." Where a hardware card says "not
      encrypted" it says "no encryption set in Windows" (amendment). On Details: rows
      `From`, `Device`, `Kind`, `Internet`, `DNS servers`, `Encryption`, and the longer
      note. `Device` is left out when it would repeat `From` word for word, which is
      the ordinary case today. Wi-Fi and Ethernet cards have the rows `Internet`,
      `DNS servers` and `Encryption`.
    - **Where a VPN comes from.** Evidence only. Validated on the development PC on
      2026-12-10 with a WireGuard tunnel, a Tailscale tunnel and Hyper-V adapters:
      Windows reports each adapter's device description ("WireGuard Tunnel",
      "Tailscale Tunnel", "Hyper-V Virtual Ethernet Adapter"), and that is what `From`
      shows. **Open:** a VPN connection set up in Windows Settings (part D, step 1)
      is not read, because none was at hand to validate with; it waits for a PC that
      has one. The wording `Windows VPN connection "{name}"` is in place and tested
      with made-up facts. Decided against (owner, 2026-12-10): the driver's provider,
      which Windows reports reliably but which is "WireGuard LLC" for Tailscale too
      and would read as the product's maker. Not possible: the program behind the
      tunnel, since Windows offers no documented link from an adapter to a program.
      `Not identified` when Windows gives no description.
    - **A VPN without DNS servers of its own has no card.** Tailscale on the
      development PC is connected, and Windows lists no DNS server on its adapter
      (only the three placeholder addresses): it directs names through Windows'
      name-resolution rules instead. A card is for a place lookups are sent by an
      adapter's own DNS servers. What the app shows of it: its entry under "All
      network adapters" with a `From` row; the count of name-resolution rules on
      Technical details, which is also a sign for the Home card "A VPN, a work
      account or DNS rules were found"; and the sentence that a VPN that directs DNS
      another way is not detected.
    - **The state at the top** is the state of the person's own connections. A VPN or
      virtual network no longer lowers it. With one active, the sentence under the
      state gains "A VPN or virtual network also uses its own DNS." A connection that
      is neither Wi-Fi nor Ethernet nor a VPN or virtual network still counts for the
      state and stands in the first group. The heading names the kinds in it (owner,
      2026-12-10): `Wi-Fi and Ethernet` with only those, `Wi-Fi, Ethernet and Cellular`
      when a cellular connection is in it, `Your connections` when it holds a kind
      that has no word, such as Bluetooth or one Windows does not classify. A phone's
      hotspot is Wi-Fi or Ethernet as Windows reports it.
    - **The opening sentence of Details, and "What this means".** With a VPN or
      virtual network for which Windows holds no required encryption, they speak of
      the person's own connections: "Every DNS server on your Wi-Fi and Ethernet
      connections is set up for encrypted lookups, with no unencrypted fallback.";
      "Lookups on your Wi-Fi and Ethernet connections are set up to be encrypted, but
      Windows may fall back to unencrypted DNS."; and "What this means" begins "On
      your own connections, Windows is set up ..." and adds a paragraph about the
      VPN. The sentences for `DNS Not Secured` and `No Internet` name their own cause
      and needed no change.
    - **Names.** The caption under the state names a provider, never an adapter.
      History calls a VPN's DNS server "Its own DNS". In a sentence an adapter's name
      is introduced by its kind and set in quotation marks.
    - **One notification,** "VPN or virtual network connected", when such an adapter
      connects while the app runs; never at start, never repeated, none on disconnect.
      (Changed by decision 46: the first time that VPN is seen, and not again.)
    - Not confirmed on the development PC: the notification itself (the tunnel was not
      connected or disconnected there), a VPN connection made in Windows Settings,
      Wi-Fi, cellular and Bluetooth adapters, contrast themes.
46. **After the acceptance re-check of build 0.1.1110.0 (owner, 2026-12-10).**
    - **One name:** "VPN or virtual network", also in Home's secondary line and in
      "Who answers" on Details, which said "VPN or other connection". A connection of
      another kind that DNS Guardian leaves alone is "another connection".
    - **The marks stand in one column.** On Home each connection card's mark is level
      with the card's arrow, whatever the number of lines, and the information mark is
      as large as the lock. The card's description is drawn under the name inside the
      card's header for this; it looks as before.
    - **History:** the row of a VPN or virtual network without required encryption
      carries the gray information mark, not the orange eye.
    - **The VPN notification is sent once for each VPN:** the first time DNS Guardian
      sees it with DNS servers, which is when History gets its row "First seen". Not
      at later connects of the same one, also not after DNS Guardian was closed and
      started. A VPN never seen before is announced also when it is found connected
      at the start (developer's reading of "the first time"; before, nothing found at
      the start was announced).
    - **A connection seen for the first time is not said to have changed.** The
      notification's cause reads "<name> is a new connection." where it read "The DNS
      settings of <name> changed." (developer's proposal for the wording). A VPN or
      virtual network is never named as the cause: it does not count towards the
      state.
    - **When a VPN's DNS servers take the first place (owner, 2026-12-10, later the
      same day).** Every time a VPN or virtual network connects and Windows then puts
      its DNS servers ahead of the person's own connection, whether that VPN was seen
      before or not: "A VPN's DNS now comes first", ""<name>" (<its device>)
      connected, and Windows now puts its DNS servers first, before <who answers> on
      <the person's connection>. Your settings are unchanged and come first again
      when it disconnects." It replaces "VPN or virtual network connected" for that
      connect. "First" is the lowest interface metric among the connected adapters
      with DNS servers, as Windows holds it. Not at the start of the app, not when
      the order goes back, and not when the order cannot be told. Title and wording
      are the developer's proposal.
    - (The title of that notification is `DNS via VPN` since decision 47.)
    - **Tooltips under the pointer only** now also on the X of every result card
      (issue 30). On the card "Start with Windows?" Tab reaches `Turn on` before the
      X (issue 31). On Technical details all rows of "All network adapters" are
      drawn, so that the mouse wheel reaches the end of the page in the smallest
      window (issue 32).

47. **Which connection is asked first; a fifth state, `DNS via VPN` (owner, 2026-12-10,
    request 10).**
    - **Three cases for a VPN or virtual network.** *Asked first*: it has DNS servers
      and the lowest interface metric of all connected adapters with DNS servers,
      alone, or a name-resolution rule for every name sends lookups to servers
      reached through it. *Asked for some names*: rules send particular names to
      servers reached through it. *Neither*: as before. A tie in the metrics is not
      "first". One wording everywhere: "asked first" and "asked for some names".
      (Item 108 replaces "asked first" in what the person reads with "preferred", the
      tag with `Preferred` or `Asked for every name`, and this item's sentences for the
      state, Details and the row `Lookups`.)
    - **Cards.** A connected VPN or virtual network gets a card when it has DNS
      servers or rules point to it, so Tailscale now has one. The tag stands beside
      the card's title, drawn like `Recommended` on Change DNS, and moves under the
      title when both do not fit. A some-names card reads "<its device> · <first
      name> and <n> more. Not managed by DNS Guardian."; the first name is the
      shortest ordinary name, reverse-lookup zones come last. On Details the card
      has a row `Lookups` ("Asked first: Windows prefers this connection. Its
      interface metric is 5, against 25 for Ethernet 2; the lowest comes first.",
      or "Asked for 67 names, by name-resolution rules on this PC.") and the names
      in a closed expander. Among the VPN cards the one asked first comes first.
    - **The state.** `DNS via VPN`, with "Windows asks a VPN or virtual network
      first for your lookups. DNS Guardian cannot see inside it.", the caption
      `VPN "<name>" · Checked today at ...`, and the tray tooltip `DNS Guardian: DNS
      via VPN "<name>"`. Details opens with "Windows asks a VPN or virtual network
      first for your lookups, so its DNS servers see them. DNS Guardian cannot see
      how it protects them." It is not a verdict: your own connections keep their
      state and marks, `Use Quad9` is still offered when they are not secured, and
      `No Internet` comes before it. The sentence "A VPN or virtual network also
      uses its own DNS." stays for a VPN that is neither first nor rule-bound.
    - **The mark.** Not the plate with the letters VPN of the request: at 16 and 20
      pixels its letters could not be read on the taskbar. The owner chose the
      "Virtual Network" icon of Microsoft's Fluent UI System Icons (MIT), two angle
      brackets with three dots, in Microsoft's proportions, after a bolder and a
      wider drawing were tried. White on a dark taskbar, near-black on a light one,
      the color of text in the window, Windows' colors in a contrast theme. The
      state is carried by the shape and by the name in the tooltip and the window.
    - **Notifications.** Starts to be asked first: title `DNS via VPN`, the sentence
      of decision 46. Starts to be asked for some names: "A VPN is now asked for
      some names", ""<name>" (<its device>). Your other lookups are unchanged. Not
      managed by DNS Guardian.", no names. `DNS via VPN` ends (owner's amendment of
      the same day: notify on any change of who is asked first): the name of the
      state that follows, whatever it is, with ""<name>" (<its device>)
      disconnected. <who answers> on <your connection> comes first again.", and
      ", not encrypted" or the like when that connection is not secured ("is no
      longer asked first" in place of "disconnected" when the VPN is still
      connected). One that stops being asked for some names: nothing.
    - **No repeats from a tunnel that keeps reconnecting.** At most two
      notifications about who is asked first, one pair, within ten minutes. Further
      ones are held back; after the ten minutes Windows is read again and what is
      then true is said, if it differs from what was last said.
    - Not confirmed on the development PC: every notification here (the tunnel was
      not connected or disconnected there), a rule for every name, rules set by
      policy, the tray icon under the pointer.
48. **Ask Quad9 (owner, 2026-12-10, request 11).**
    - **The card,** on Details above History: title `Ask Quad9`, "Sends one lookup
      that only Quad9 answers, to see whether Quad9 answers yours and how it
      arrived. If Quad9 does not answer, one more lookup, of a name Akamai runs,
      shows which DNS service did." (replaced by decision 51), button `Test`. While it runs: "Asking…" and
      the button unavailable. Then the result sentence, and as a caption "Tested
      today at <time>. One lookup, just now. It shows this lookup, not every
      lookup." (and "The address is the DNS service's own, as Akamai's server saw
      it." when the second lookup ran), until the page is left or the test is run
      again. Only the button starts it.
    - **The sentences:** "Quad9 answered, and received the lookup over DNS over
      HTTPS." (or "DNS over TLS", "DNSCrypt"); "... as plain DNS, without DNS
      encryption."; with a VPN asked first "... as plain DNS. It went through
      "<name>", which may protect it in its own way."; "Quad9 answered. How the
      lookup arrived was not recognized."; "Quad9 did not answer this lookup.
      Another DNS service did." or "... It was answered from the address <address>
      (<its name>)." or "... from Quad9's network (<address>)."; "The test lookup
      got no reply." An answer that is not one of Quad9's six documented values is
      never shown.
    - **Amendment (owner, 2026-12-10):** when Quad9 received the lookup encrypted
      (DNS over HTTPS, DNS over TLS or DNSCrypt) while Windows holds no encryption
      for the connection it asks first, the sentence is followed by "It left this PC
      without DNS encryption, so a device on the way, usually your router, passed it
      on." That is: the state at the top is `DNS Not Secured` and the connection
      Windows prefers is not encrypted; never while a VPN or a rule is asked first.
    - **Amendment (the approved DDR plan, 2026-12-21):** where Windows reports how the lookup
      left this PC (`DnsQueryRaw`), the sentence ends with "It left this PC unencrypted." or
      "It left this PC encrypted, over DNS over HTTPS." (or "... over DNS over TLS."), and the
      device-on-the-way sentence above is said only when Windows reports nothing or
      unencrypted. Only on the card of the connection Windows asks first, and never while a VPN
      is asked first.
    - **After `Use Quad9`** the result card gains that sentence as its last, from a
      second lookup made after the change was kept. The lookup that decides whether
      a change is kept, and the rule, are untouched (part B2, the second way).
    - It does not decide the state, and a result that does not fit what Windows
      holds is shown beside it as it is, without alarm.
49. **A rule for every name that does not lead to a VPN: `DNS via Rule` (owner,
    2026-12-10, request 12).**
    - **The state,** after `No Internet` and `DNS via VPN`: `DNS via Rule`, "A rule
      on this PC sends every lookup to <where> first. DNS Guardian cannot see how
      they are handled there.", caption `Rule for every name · Checked today at
      ...`, tray tooltip `DNS Guardian: DNS via Rule`, the mark of `DNS via VPN`.
      <where> is "a program on this PC (127.0.0.1)" for a loopback address,
      otherwise the address, with "and 2 more" for further servers.
    - **Details** opens with the same sentence and "Windows looks at such rules
      before your connections' own DNS servers, and this one is for every name."
      The request's wording ("... asked only for what the rule does not cover or
      when its servers do not answer") was not used: Microsoft's page says the rules
      are looked at first and a resolution is tried on a match, and says nothing
      about what happens when a rule's servers do not answer.
    - **The card,** above the connections on Home: `Rule for every name`, tag `Asked
      first`, "Sends every lookup to <where>. Set on this PC. Not managed by DNS
      Guardian." (or "Set by policy."). On Details its rows are `Names` ("Every
      name"), `DNS servers`, `Set` ("On this PC" or "By policy") and `Set by` ("Not
      identified"), with the caption "Ask Quad9, below, shows whether Quad9 answers
      behind this rule." Rules for particular names that lead to no VPN are listed
      on Details under `Name-resolution rules`, titled "Rule for 2 names".
    - **Not a verdict.** The connections keep their state and marks. `Use Quad9` is
      offered only as an ordinary button, with the question before it.
    - **Told and recorded.** Appears: `DNS via Rule`, "A rule on this PC now sends
      every lookup to <where> first. DNS Guardian did not set it." Servers change:
      `DNS via Rule`, "The rule for every name now sends lookups to <where>." Gone:
      the name of the state that follows, "The rule that sent every lookup to
      <where> is gone. <who answers> on <your connection> comes first again." Each
      is a row in History in those words (the row for "gone" holds its first
      sentence), with the neutral mark and "Rule for every name · origin unknown".
    - Not confirmed on any PC: all of it. No such rule was created on the
      development PC; tests and a simulated rule in the screenshot build cover it.
50. **Quad9's test runs by itself (owner, 2026-12-10, request 13, part A).** At the
    first reading after the app starts, on `Check again`, and after a network or DNS
    change when what was observed has changed. Never on a timer, only with normal
    Internet access, at most once a minute by itself (a change within the minute is
    tested once when it is over). By itself it is Quad9's test alone; who else
    answered is asked only with `Test`. No notification, nothing in History, no part
    in the state. The card "Ask Quad9" shows the result of the test made for the
    settings as they are, with its time, and goes back to its description when the
    settings change; it no longer goes back when the page is left. After `Use
    Quad9` the result card takes its sentence from that same test.
51. **The DNS service names itself; Akamai is no longer asked (owner, 2026-12-10,
    request 15).**
    - **What Windows can ask.** Windows' resolver sends a lookup of record type 64
      (SVCB) like any other and hands back each answer's data; on the owner's PC the
      router passed the question on and three answers named `dns.quad9.net`. The app
      reads the target name of each answer strictly and ignores the rest. It sends
      no request of its own.
    - **When.** Only when Quad9's test was not answered by Quad9 and the first stop
      is on the local network. With the `Test` button and with the test made by
      itself.
    - **Wording.** "Quad9 did not answer this lookup. The DNS service behind your
      router names itself dns.google (Google Public DNS)."; without a match on the
      list, without the bracket; no answer: "Quad9 did not answer this lookup.
      Another DNS service did. DNS Guardian cannot tell which from this PC." When the
      first stop is not local the sentence stays "... Another DNS service did."
    - **A second caption under every result:** "An answer that arrived over an
      unencrypted stretch could be forged by someone on that stretch."
    - **The card's description:** "... If Quad9 does not answer and your router is
      asked first, one more lookup asks the DNS service behind it to name itself."
    - **The list** has eleven entries, each with its host names
      (`docs/dns-providers.md`). OpenDNS and Mullvad were looked at and not added.
    - Removed: the lookup of `whoami.ds.akahelp.net`, the reverse lookup, the
      sentences "It was answered from the address ..." and "... from <provider>'s
      network (...)", and the caption "The address is the DNS service's own, as
      Akamai's server saw it."
52. **The strip on Home: the path a lookup takes (owner, 2026-12-10, request 13,
    part B; the owner looked at the drawing of the whole page).**
    - **Where.** One card under the state row, in place of the connection cards and
      their headings (and of the rule's card of decision 49), which stay on Details.
      Its arrow opens Details.
    - **One line** when there is one path: This PC, then "Your router" (or "A server
      on your network") when lookups are handed over there, then the DNS service.
      Each stop is a circle with a sign and its name under it; a DNS service that is
      not known has a dashed outline and the name "Not known".
    - **The mark on each stretch,** each with its own shape and line style: a lock on
      a solid line (encrypted), the Partly Secured lock on a long-dashed line
      (encrypted, fallback allowed), an eye on a dotted line (readable), a question
      mark on a dashed line (not known), and "VPN" or "Rule" in a pill on a plain
      line in the color of text.
    - **A line per path,** at most four, with headings: `Asked first · VPN "Quad9"`,
      `Asked next · Ethernet 2`, `Asked for some names · Tailscale`, `VPN "<name>"`
      for one that is neither, `Asked first · Rule for every name`, and `Your
      connection · Ethernet 2` wherever Microsoft's stated order supports no order
      word. Beyond four: "2 more on Details."
    - **The sentence,** from fixed phrases: "Encrypted from this PC all the way to
      Quad9."; "Encrypted from this PC to Quad9, unless Windows falls back to
      unencrypted DNS."; "Readable from this PC all the way to <provider>.";
      "Readable on your network as far as the router. Encrypted from there to
      Quad9, as Quad9 reported at 11:17 AM." (or "Readable from there ...",
      "Beyond it, not known.", "Beyond it, the DNS service names itself dns.google
      (Google Public DNS); how lookups reach it is not known."); "Inside the VPN
      first, which DNS Guardian cannot see into. If it does not answer, lookups go
      encrypted to Quad9." (or "... leave this PC readable as far as the router.");
      "Sent by a rule to <where> first, which DNS Guardian cannot see into."; "Not
      checked without Internet access."; while a test runs, "Asking Quad9…" with a
      question mark on the stretch it will fill.
    - **Under `Use Quad9`,** when the current test says Quad9 answered, the first stop
      is local and Windows holds no encryption for it: "Quad9 already answers through
      your router. Set here too, it stays if the router changes, and lookups leave
      this PC encrypted." The button keeps its style.
    - **How it gives way.** The labels under the stops wrap; a narrow window scrolls
      as before; and when the card is narrower than the drawing needs at the Text
      size in use, the drawing is not shown and the sentence remains.
    - **For a screen reader** the strip is one element, "The path a lookup takes",
      described by the sentence and each line in words.
    - **Built on the owner's word of 2026-12-10** (was "proposed, not built"):
      shorter state sentences now that the strip explains
      them: "Lookups are set to be encrypted" (`DNS Secured`); "Encrypted, but
      Windows may fall back" (`DNS Partly Secured`); "Lookups leave this PC without
      encryption" (`DNS Not Secured`); "Windows asks a VPN first for your lookups"
      (`DNS via VPN`, keeping "DNS Guardian cannot see inside it." in the strip's
      sentence); "A rule sends every lookup elsewhere first" (`DNS via Rule`);
      `No Internet` unchanged. Details keeps its longer opening sentences.
    - Not confirmed on the development PC: a contrast theme, Text size 200%, a
      real tunnel or rule (drawn from simulated states).
53. **How a change came about, in place of "origin unknown" (owner, 2026-12-10,
    request 14).** For a change DNS Guardian did not make, History's row, the History
    card's "Last change" on Home and Details, and the notification say what the
    connection's settings before and after show: "changed by the network";
    "switched to automatic on this PC, outside DNS Guardian"; "set on this PC,
    outside DNS Guardian"; "changed on this PC, outside DNS Guardian"; "encryption
    setting changed on this PC, outside DNS Guardian"; "first seen"; and "how it
    changed is not known" when Windows did not say where the servers came from, and
    for the rule for every name. Found at the first reading after the app started:
    ", while DNS Guardian was not running" is added. The opened row has a row
    `Which program`: "Not known. DNS Guardian cannot tell which program changes DNS
    settings." The notification: "The DNS settings of Ethernet 2 were switched to
    automatic on this PC, outside DNS Guardian. DNS was secured before." No program
    is named or guessed, nothing new is read, and nothing stored changes: rows
    recorded by earlier builds get the new words too, because the kind follows from
    the settings they already hold. Not built: "set by policy". Whether a policy
    set a connection's servers is not among what is recorded for it, and reading it
    would be a new reading.
54. **The strip as numbered rows (owner, 2026-12-10, request 16; replaces the layout
    of decision 52, whose facts and sources stand).**
    - **"This PC" is gone.** One row per path, divided by hairlines, at most four.
      Each row, from the left: the place for its number; the connection it belongs
      to, as an icon with its label under it; the stretches and stops with the marks
      they had; the DNS service at the end.
    - **What a row starts with.** Ethernet, Wi-Fi, cellular: the glyph Details uses,
      and the connection's name. A VPN or virtual network: the VPN glyph, and the
      device as Windows names it (`WireGuard Tunnel`); the adapter's name when
      Windows does not identify it; and `WireGuard Tunnel "Quad9"` when two rows
      would read the same. A rule for every name: a filter glyph (`E71C`; its card
      on Details has no icon) and `Rule for every name`. The caption under the
      state names a VPN as its row does: `WireGuard Tunnel · Checked today at ...`.
    - **Nothing in a circle** but a row's number. Icons are 24 units (16 before);
      the lock, eye and question mark stand on the line; the `VPN` and `Rule` pills
      keep their outline.
    - **The mark at the end of a row** is the app's DNS lock, 36 units (40 since decision 172), earned by
      how the lookup arrives, for any provider: the `DNS Secured` mark (encrypted),
      the `DNS Partly Secured` mark (Windows may fall back), the `DNS Not Secured`
      mark (plain DNS). Inside a VPN or behind a rule: a plate with the letters DNS,
      filled in the color of text. Not known: the same plate as a dashed outline.
    - **The number,** in a filled circle: `1` for a VPN asked first by its interface
      metric and `2` for your own connection behind it; `1` for a rule for every
      name, with no number on the rows beside it; none for a single path.
    - **The explainer,** centered at the bottom under a hairline, one sentence to a
      line: for one path the sentences of decision 52; for numbered rows "Windows
      asks 1 first, then 2." (replaced by item 108) and "DNS Guardian cannot see inside this VPN." (or, for a
      tunnel made by WireGuard's own driver, "WireGuard encrypts what goes through
      it. Beyond it, DNS Guardian cannot see."); for a rule
      "1 comes before your connections' own DNS servers." (replaced by item 108); without Internet access
      "Not checked without Internet access." It replaces "Inside the VPN first,
      which DNS Guardian cannot see into. If it does not answer, lookups ..." and,
      beside other rows, "Sent by a rule to <where> first, ...". The text is not
      made smaller; the longest case is three lines at the default size.
    - **Teal means encrypted on that stretch, by encrypted DNS or by a VPN.** A
      VPN's line and its `VPN` pill are teal only when Windows reports that the
      tunnel's device is run by WireGuard's own kernel driver (driver service
      `WireGuard`, `wireguard.sys`), which cannot carry anything unencrypted. Every
      other VPN or virtual network stays neutral, also one on Wintun
      (`wintun.sys`), the general tunnel driver of the same publisher that
      Tailscale uses and that encrypts nothing itself: "driver provider WireGuard
      LLC" is therefore not the test. Nothing is decided by a product's or an
      adapter's name. The row still ends in the neutral DNS plate. Sources:
      `docs/architecture.md`.
    - **A VPN asked only for some names has no row on Home** and stays on Details
      with its tag. Its notification, "A VPN is now asked for some names", is
      removed on the owner's word.
    - **For a screen reader** the card is still one element: the rows in order as
      sentences, the number spoken as "First" and "Next", then the explainer with
      the rows' names in place of the numbers.
    - Not confirmed on the development PC: a contrast theme, Text size 200%.
55. **After request 16 was accepted (owner, 2026-12-10).**
    - Tailscale's tunnel stays neutral: only WireGuard's own driver is accepted.
    - The stop "Your router" has the glyph of a box on the network (`E8CE`), as in the
      drawings. It was drawn with the Ethernet glyph (`E839`), which the row's own
      start now uses.
    - History gets a row when a VPN or virtual network starts or stops being asked for
      some names: in bold, `"Tailscale" is now asked for 67 names by name-resolution
      rules.` or `"Tailscale" is no longer asked for some names by name-resolution
      rules.`; under it `Tailscale · how it changed is not known`; opened, `To`: `67
      names` (or `No names`) with "Sent to it by name-resolution rules. Which names is
      shown on Details, not kept here.", and the row `Which program`. The number of
      names, never a name; no DNS server; the gray mark; no notification. A change in
      the number while it stays asked makes no row.
    - **Beyond the tunnel.** When a VPN is asked first and Quad9's test answered
      that the lookup arrived as plain DNS, the explainer says, after the sentence
      about the tunnel: "Beyond the tunnel the lookup was plain DNS, and Quad9
      answered it at 1:35 PM." It follows "WireGuard encrypts what goes through
      it." for WireGuard's own driver (replacing "Beyond it, DNS Guardian cannot
      see." in that case only) and "DNS Guardian cannot see inside this VPN." for
      any other. With "Windows asks 1 first, then 2." that is three sentences, and
      the last wraps at the default size: four lines, one over the three request 16
      asked for. On Details the test's sentence says the same for WireGuard's own
      driver: `Quad9 answered, and received the lookup as plain DNS. It went
      through "Quad9", which encrypts what goes through it.` (any other VPN:
      "..., which may protect it in its own way.", as before).
    - The filter glyph for a rule, a row without a number for a VPN that is neither
      asked first nor asked for some names, and the WireGuard sentence on a single
      path are accepted as built.
56. **The mark at the end of a row says how the lookup got there, never who answered
    it (owner, 2026-12-10).**
    - **The rule.** The lock is earned by the way, not by the provider:
      - *Teal closed lock:* the lookup arrived encrypted, for any provider.
      - *Orange open lock:* the lookup travelled readable, as plain DNS. This
        includes Quad9: when Quad9's test reports plain DNS and no VPN is asked
        first, the row ends in the open lock labelled `Quad9`. (Amber lock with
        "!": encrypted, but Windows may fall back.)
      - *Neutral DNS plate:* the app cannot say. This is the case inside a VPN,
        where the request was plain DNS but a tunnel carried it and the app cannot
        see where the tunnel ends; also behind a rule. As a dashed outline when
        nothing is known at all.
    - **The reason.** Being answered by Quad9 is not the same as being protected on
      the way. A lock that followed the provider would show a closed lock for
      lookups anyone on the path could read, and would treat other providers
      reached encrypted as worse than they are. The name under the mark says who;
      the mark says how. The lock never changes because of who the provider is.
    - **In the build.** The mark is computed from the row's last stretch alone
      (`LookupPathLine.EndMark`); the provider's name is not an input. A test pins
      each case, and one that the same way of arriving gives the same mark for
      every label.
    - **On Details,** the test's sentence about a tunnel on WireGuard's own driver
      names it as Home does, with the adapter's name beside it: `It went through
      WireGuard Tunnel "Quad9", which encrypts what goes through it.` The
      explainer's four lines on Home stay as they are.
57. **The DNS square is the mark of the "via" states (owner, 2026-12-10; replaces the
    Virtual Network symbol of decision 46).**
    - **The mark.** A full square tile with rounded corners and the letters DNS cut
      out of it, at their natural shape, filling the width with almost no padding.
      No lock shape: in these states the app has judged nothing.
    - **Where.** Everywhere the Virtual Network symbol was: Home's top mark, the
      notification-area icon on dark and light taskbars, the notification's image
      and the line icon. `DNS via Rule` uses the same files and changes with them.
    - **Colors,** the app's neutral ones: `#FFFFFF` on a dark taskbar or theme,
      `#1B1B1B` on a light one, the letters cut out. In the window the mark is
      painted in the state's brush like the other marks, so a contrast theme gives
      it Windows' text color.
    - **One mark at the top and at the end of a row.** The same square ends a row
      of the strip wherever the filled DNS plate ended one (inside a VPN, behind a
      rule). The dashed plate for "not known" is unchanged.
    - **Sizes.** The letters stay at every size and are Segoe UI Bold, scaled to
      the tile's width. Letters placed on the pixel grid by hand were drawn for 16
      pixels (4 wide, 6 tall, as first asked) and for 20 pixels and shown beside
      the scaled ones; the owner found scaled better at both sizes.
    - **The rule for the top mark.** The top mark is the state's mark and follows
      the weakest stretch of the first row; it is not a copy of the row's end mark.
      A router that forwards encrypted still shows the open lock at the top,
      because the first stretch, from this PC to the router, is readable, while
      the row ends in the closed lock. Only the "via" states have one mark in both
      places, because there the app judges neither the way nor the end.
    - The Fluent icon's notice is removed from `THIRD-PARTY-NOTICES.md`: nothing of
      it is in the app any more.
58. **The window is 640 wide and as tall as Home's content (owner, 2026-12-10;
    replaces "opens at 460 by 640" in section 3 and open item 7).**
    - **Width.** 640 units multiplied by Windows' Text size factor (640 at 100%,
      960 at 150%, 1280 at 200%), or the work area's width less the usual margin
      (12 units at each side) where that is less. The aim is that Home's lines break
      in the same places at every Text size. (Revised by the owner the same day: the
      first rule, in build 0.1.1129.0, was 640 units at every Text size.)
    - **Height.** It fits Home's content, so that nothing scrolls and no empty space
      is left under the last card. Never less than the smallest height (480 units),
      never more than the work area less the usual margin (12 units) above and
      below; past that the page scrolls as before.
    - **When.** Fitted when the window is shown, and again whenever Home's content
      changes height while it is open: a state change, a row added or removed, a
      card dismissed. A change of Text size fits the width again too. Opened at the
      tray corner, that corner
      stays: the bottom edge stays where it is and the top moves. Elsewhere the top
      left corner stays, unless the window would reach past the work area.
    - **The person's size wins.** Once the person resizes the window by hand, their
      size is kept until the app exits: it is never made smaller, and is made larger
      only where Home needs more room than it gives (item 107; before, nothing
      re-fitted it). A maximized window is left alone.
      "By hand" is what Windows reports as such: dragging an edge or resizing with
      the keyboard. A size set by a program is fitted again. (Build 0.1.1135.0
      guessed it from the sizes and stopped fitting after Text size went to 200%.)
    - **The page's column.** Its largest width, 900 units, is multiplied by the
      Text size factor as the window's width is; fixed, it left the right third of
      a 1280-wide window empty.
    - **Other pages.** Details, Change DNS, History, Settings and Technical details
      never resize the window; they scroll inside it. Coming back to Home fits
      again, unless the person has resized.
    - **Measured** on the development PC (display scale 125%, Text size 100%), in
      units: `DNS Secured` 584 with the first-run card; `DNS Not Secured` 652;
      `DNS via VPN` 737; `DNS via VPN` over a router with the organization card
      790. The smallest size and its Text size rule are unchanged.
    - Nothing a page says or does changes.
59. **The strip's pictures follow Windows' Text size (owner, 2026-12-10, on build
    0.1.1130.0).** The icon at the start of each row, the lock, eye or question mark
    on a line, the router's icon and the mark at the end of a row (lock, DNS square,
    dashed plate) are multiplied by the Text size factor, as the numbered circles,
    the pills and the stops' widths are. At Text size 200% they were smaller than
    the capital letters of the labels under them. The row's height grows by the
    same factor, so each line still meets the middle of its icons. The mark at the
    top of Home and the icons on cards stay as they are. The drawing is made again
    when Text size changes, and gives way to the sentences when the card is narrower
    than it needs.
60. **History is a line in Home's header, not a card (owner, 2026-12-10; drawing
    `d-history-link.png`, the frames marked B).**
    - Home's `History` card is gone. Its sentence stands under the caption, in the
      caption's style and color, followed by a link with the text `History` that
      opens the History page. Before any change has been seen: "No changes seen
      yet." and the link.
    - The link is a real link in the link color, reached by the keyboard after
      `Check again`, with the accessible name "History". The sentence is plain text
      of the header. No tooltip.
    - The line wraps as the caption does. A space that does not break joins the
      link to the sentence's last word, so the link is never cut off and never
      alone on a line.
    - The line is in the text column of the status row, so it never covers or
      pushes aside `Use Quad9`; in the narrow window it is above the button, as the
      caption is.
    - Home's cards are then the strip, `Change DNS` and `Settings`, and the window's
      fitted height follows. Details keeps its `History` card. The History page,
      its rows and what is recorded do not change.
61. **A connection's DNS servers are listed by kind, as Windows Settings does (owner,
    2026-12-10).**
    - Where a connection's DNS servers are shown as data there is a row `IPv4 DNS
      servers` and a row `IPv6 DNS servers`, each with its own addresses, the
      provider's name in parentheses when the addresses are a provider's DNS
      Guardian knows, and how they were set. A row is shown only when that kind has
      servers.
    - **Details, connection cards:** in place of the one row `DNS servers`, and of
      the sentence "IPv4: … IPv6: …" when the two kinds were set differently. Also
      on the card of a VPN that only name-resolution rules point to, with "Named by
      the rules; the connection has none of its own."
    - **History, opened rows:** under `From` and `To`, each kind as a small label
      with its addresses, the provider, and "· set on this PC" or "· provided by
      the network"; the line under them is the encryption setting alone.
    - **Not** in sentences, not for a single address that stands alone (a rule's
      DNS server), not on Home. Technical details already lists `IPv4 DNS` and
      `IPv6 DNS` and stays as it is.
    - The name in parentheses says whose addresses these are, by the address alone;
      who answers is said elsewhere (the state, the strip, `Ask Quad9`).
    - What a screen reader hears follows the same split.
62. **Under `DNS Secured` the sentence names the provider; "Last change" is shorter
    (owner, 2026-12-10).**
    - The sentence under `DNS Secured` is "Encrypted Internet DNS lookups are sent
      to <provider>", with "Unknown" when the far end is not a provider DNS Guardian
      knows by name. It replaces "Lookups are set to be encrypted" (decision 52).
      The addition "A VPN or virtual network also uses its own DNS." stays.
    - The caption under it is then only "Checked today at <time>" and `Check
      again`: the provider is no longer said twice. The other states keep their
      sentences and their captions, which still begin with who answers.
    - In the line "Last change: …" the words "changed on this PC" are left out:
      "Last change: today 2:06 PM, Ethernet 2, outside DNS Guardian." The kinds
      that say what was done keep their words. History's rows and the notification
      are not shortened.
63. **Hover text on three kinds of picture in Home's strip (owner, 2026-12-10).**
    Each repeats facts that Details shows and adds none; nothing new is read or
    stored.
    - **The mark at the end of a row:** the provider's name and that connection's
      DNS server addresses as Windows holds them, a line "IPv4: …" and a line
      "IPv6: …". Where the end comes from Quad9's test or from what the DNS service
      names itself (behind a router, or through a VPN), that is said and no
      address is given: "Quad9 answered a test lookup at {time}. Its addresses are
      not known from this PC."; "The DNS service named itself {name} when asked at
      {time}. Its addresses are not known from this PC." An end that is not known:
      "Which DNS service answers behind this stop is not known from this PC."
    - **"Your router" or "A server on your network":** its addresses by kind, as
      the DNS servers Windows was given for that connection, and how they were set.
    - **The icon at the start of a row:** the connection's name, the adapter's
      description as Windows gives it, and "DNS servers: " with how they were set.
      For a VPN: the device as Windows names it, "Named "{adapter}" in Windows",
      and the tunnel's DNS server addresses by kind.
    - A rule for every name has no hover text: its one address already stands
      under its mark.
    - The strip stays one card that opens Details. The pictures are not controls:
      the keyboard order and the card's accessible text are unchanged. The hover
      text is Windows' own tooltip, so it follows Text size and the contrast theme.

64. **Home reviewed (request 17; owner, 2026-12-11; drawing
    `artifacts/concepts/d-home-review.png`).** Nothing here changes when or how DNS
    is changed, what is read, or what is stored, except that a web page is opened
    when its link is pressed and Windows is asked which app opens web addresses.
    Where an earlier decision differs, this one stands.
    - **A. The header in one reading order:** the state, one sentence, then one
      line of small text: "Checked today at {time}" with `Check again`, a middle
      dot, the last change in short form ("Last change today 3:03 AM, by DNS
      Guardian"; "Last change today 2:27 AM, WireGuard Tunnel first seen";
      "No changes seen yet"), a middle dot, the link `History`. The line wraps as
      text and the link stays last. The caption no longer begins with who answers
      (decision 62). The button and its reason are not in the header. Every
      sentence under a state ends with a full stop.
    - **The second sentence under `DNS Not Secured`,** after "Lookups leave this
      PC without encryption.": behind a router with nothing known beyond it, or
      another service answering, "Whoever runs this network, and possibly your
      Internet provider, can see which websites you look up."; behind a router
      when Quad9's test says the lookup arrived encrypted, "Whoever runs this
      network can see which websites you look up."; unencrypted straight to a DNS
      service on the Internet, "Whoever runs this network, and your Internet
      provider, can see which websites you look up."; where an organization likely
      runs the network, none. It is about the connection Windows asks first, and
      is not added where the cause is one `Use Quad9` would not fix. It comes
      before "A VPN or virtual network also uses its own DNS."
    - **B. The action and its reason in one card,** a settings card with a title,
      the tag `Recommended`, a description, and the button at the right:

      | Case | Title | Description |
      |---|---|---|
      | `DNS Not Secured`, ordinary | Encrypt your lookups with Quad9 | A free DNS service run by a non-profit. Windows asks you first, and you can undo it. |
      | Quad9 already answers through the router | Set Quad9 on this PC too | Quad9 already answers through your router. Set here too, it stays if the router changes, and lookups leave this PC encrypted. |
      | `DNS Not Secured`, a provider or server set by hand | Encrypt your lookups with Quad9 | Replaces {provider} with Quad9, with encryption required. Windows asks you first, and you can undo it. |
      | `DNS Partly Secured` | Require encryption with Quad9 | The reason as before, then "Windows asks you first, and you can undo it." |
      | `DNS via VPN`, own connection not secured | {Connection} is asked second, without encryption | You can set Quad9 on it. The VPN is still asked first. Windows asks you first, and you can undo it. |
      | `DNS via Rule`, own connection not secured | {Connection} is set without encryption | You can set Quad9 on it. The rule is still asked first. Windows asks you first, and you can undo it. |
      | `No Internet`, DNS servers set by hand | Use this network's own DNS | If the sign-in page will not open, Use automatic DNS takes DNS servers from this network. Windows asks for your approval first. |

      In `DNS Not Secured` and `DNS Partly Secured` the card is directly under the
      header, above the first-run card, with the tag, an accent border and the
      filled button; when the change is confirmed first (decision 35) it has no
      tag, no accent border and an ordinary button. In `DNS via VPN` and `DNS via
      Rule` it comes after the strip, with no tag and an ordinary button. "Asked
      second" is said only behind a VPN, where Microsoft's stated order supports
      it. The button's accessible name stays `Use Quad9`; the card's title and
      description are read before it and are its help text. While a change runs
      the card is not shown and the progress stands under the header's text.
    - **C. The card "A VPN, a work account or DNS rules were found" leaves Home.**
      The dialog after `Use Quad9` is unchanged. The card "An organization appears
      to run this PC" stays.
    - **D. The strip's sentence** is not shown where it would only repeat the
      header (one row, your own connection, encrypted with no stop); it then
      shows only in a window too narrow for the drawing. Behind a router:
      "Readable as far as your router. How lookups travel after that is not
      known."; "… Encrypted from there to Quad9."; "… Readable from there to
      Quad9."; "… Quad9 answers beyond it; how lookups reach it is not known."
      The time of the test and the name a DNS service gives itself are in the
      hover text and on Details. The VPN sentences are unchanged.
    - **E. `Change DNS` is `DNS setting`.** The card on Home says what is in use:
      "In use: Quad9", "In use: Quad9 without malware blocking", "In use:
      automatic, from your network", "In use: {provider}, set in Windows", "In
      use: DNS servers set in Windows", "In use: different settings on different
      connections". The page is a flat list: `Quad9` with `Recommended`, `Quad9
      without malware blocking`, `Automatic` ("From your network. Usually not
      encrypted"), and `Your previous settings` when some are saved (what they
      were, in the same words, when the change history still holds that, and
      "Saved {day} at {time}"), with `Restore`. The choice in use has no button:
      a check mark, "In use", and the accent border. When what is in use is none
      of them, a last row names it. Under the list: "Prefer another provider? Set
      it in Windows Settings. DNS Guardian still tells you whether your DNS is
      encrypted.", the middle sentence a link to `ms-settings:network`. Every
      confirmation, the Windows prompt, the rollback and decision 35 are
      unchanged, and so is the notification-area menu.
    - **F and H. `Checked with Quad9`** in place of `Ask Quad9`, with no `Test`
      button: the result, "Tested today at {time}. One lookup, not every
      lookup.", and the sentence about forged answers where it applies. Only when
      the app's own test says Quad9 answered: the link "See Quad9's own check
      page", then "Opens on.quad9.net in {browser}." ("your browser" when Windows
      gives no name); the caution, "That page shows what {browser} uses. A browser
      with its own secure DNS setting, or a VPN, can show a different answer from
      Windows.", or for Firefox and Brave "{Browser} can use its own DNS service
      by default. If the page says No, look at DNS over HTTPS in {Browser}'s
      settings."; the link "Try another browser", which opens the address through
      Windows' Open with chooser; and "If that page says No while DNS Guardian
      says Quad9 answered, that browser is not using Windows' DNS. Look for
      "secure DNS" or "DNS over HTTPS" in its settings." The result card after
      `Use Quad9` carries the first link and where it opens. The app makes no
      request itself and never looks into a browser.
    - **G.** Under `DNS Secured`: "Lookups go to {provider}, encrypted." Where the
      provider is not known by name: "Lookups go to an unrecognized DNS service,
      encrypted." (in place of "Unknown" of decision 62, which does not read in
      this sentence).

65. **From the acceptance run on build 0.1.1141.0 (2026-12-11).** Faults of
    decision 64 as built, put right without a change to the design:
    - Alt+C chooses `Check again` again. The access key stands on the header's small
      line and its key tip on the button: Windows does not find the access key of a
      control set inside a line of text.
    - The recommendation card gets its tag, accent border and filled button back as
      soon as a name-resolution rule or another sign that made the change one that is
      confirmed first is gone, not only at the next `Check again`. For this the signs
      of an organization are asked of Windows with every reading of the DNS settings.
    - In a contrast theme the recommended card and the choice in use have the frame
      every other card has; before, they had none.
    - No row of the header's small line begins with a middle dot.
    - The row `Your previous settings` names what DNS Guardian's own choices set as
      the page names those choices: "Quad9", "Quad9 without malware blocking", not
      "Quad9 (no malware blocking), set in Windows".
    - At Text size 200% the card's button stays at the right while the card is wide
      enough, as in the window the app sizes for itself; it goes under the text only
      where the card is too narrow, as in the narrowest window.

66. **The header's small text is two lines (owner, 2026-12-11, after build
    0.1.1142.0).** "Checked today at {time}" with `Check again` is one line; the last
    change with the link `History` is the line under it. Part A of decision 64 made
    them one line divided by middle dots; the owner: "keep them separate." The middle
    dot between "Checked" and the last change is gone; the one before `History` stays.
    Tab order, names and Alt+C are unchanged.

67. **From the acceptance run on build 0.1.1143.0 (2026-12-11).** Faults of
    decision 66 as built:
    - The second line starts 5 units under the first (was 2) and the focus rectangle
      of `Check again` is drawn 1 unit outside the button (was 3). Before, the second
      line lay over the button's lowest two pixel rows: a click there gave the focus
      and made no check, the focus rectangle lay on the second line's letters, and in
      Night sky the button's outline lacked its two lowest rows. Home is 3 units taller.
    - The key tip "C" stands at the right of the button, not under it, where it covered
      words of the second line.
    - A result of Quad9's test is no longer shown with a reading it was not made for,
      also not for the second before a reading has settled ("Set Quad9 on this PC
      too" for about a second after a rule to Quad9 was removed).

68. **A rule Windows makes for itself has its own description (owner, 2026-12-11).**
    Windows 11 was seen to hold a name-resolution rule for one of Windows Update's
    hosts on a PC where nobody had set a rule; the app took it for a sign of a VPN.
    A rule stored on this PC under a name that starts with `DNS_RESILIENCY_`, for
    particular names:
    - On Details, under "Name-resolution rules", its card reads "Rule for 1 name" /
      "Sends lookups of {names} to {server}. Set on this PC under a name Windows gives
      rules it makes for its own use (DNS_RESILIENCY). Not managed by DNS Guardian."
      Its rows are those of every rule ("Set by: Not identified") and one more: "Name:
      Starts with DNS_RESILIENCY, as rules Windows makes for its own use do".
    - It is not counted as a sign of a VPN or an organization. With no other sign the
      card on Home keeps `Recommended`, the accent border and the filled button, and
      `Use Quad9` goes straight to the Windows prompt.
    - The words say what the rule is named, never that Windows made it: the name is a
      label, not proof. A rule for every name, a rule set by policy and every other
      local rule are described and counted as before.
    - Technical details says how many local rules carry the label.
    - Where such a rule comes from, as read on the test guest: Windows Update's healing
      client wrote it shortly after a start and it was gone after a restart
      (`docs/product-decisions.md`, decision 117). The app shows none of this.

69. **A choice is in use also on a connection with IPv6 switched off (2026-12-11,
    seen on the owner's PC with build 0.1.1145.0).** There Windows reports no IPv6 DNS
    server whatever is set, so after `Use Quad9` the page still offered `Use Quad9`
    with `Recommended`, no row was marked "In use", and Home's card said "In use:
    Quad9, set in Windows". A choice now counts as in use when the connection has all
    of its servers of each address family it carries. That a family is not carried is
    taken only from Windows reporting an interface for the other family and none for
    this one. The row `Your previous settings` names such settings "Quad9" too.
    After the run on build 0.1.1148.0 (decision 120): `Your previous settings` stays
    when IPv6 is switched on again after `Use Quad9`; the wording of History's row for
    that moment is kept for now.
    Corrected after the run on build 0.1.1147.0: that naming, which knows only the
    servers, had also marked `Quad9` "In use" where only its IPv4 servers were typed
    in Windows Settings on a connection that carries IPv6. There Home's card reads
    "In use: Quad9, set in Windows" and the row keeps its button `Use Quad9`.

70. **History records rules for particular names that appear or go (owner,
    2026-12-11).** For a rule that leads to no VPN; rules that lead to a VPN keep
    their row with a count.
    - One rule appears: "A rule on this PC now sends lookups of {names} to {server}.
      DNS Guardian did not set it." One goes: "The rule that sent lookups of {names}
      to {server} is gone." {names} is the first three, then "and N more"; {server}
      as on Home ("a program on this PC (127.0.0.1)", "… and 1 more").
    - Several in one reading are one row: "3 rules for particular names appeared on
      this PC. DNS Guardian did not set them.", "2 rules for particular names are
      gone.", "1 rule for particular names appeared on this PC and 1 is gone. DNS
      Guardian did not set them."
    - Second line of the row: "Name-resolution rules · how it changed is not known",
      with ", while DNS Guardian was not running" when found at the first reading
      after the start. The gray mark that judges nothing.
    - Opened, in place of "From" and "To": for each rule the label "Appeared" or
      "Gone", then "Names" with every name, "DNS servers" with every address, and
      where it is set in Details' words ("Set on this PC", "Set by policy", "Set on
      this PC under a name Windows gives rules it makes for its own use
      (DNS_RESILIENCY)"). When names were not kept: "…, and 500 more names that were
      not kept". Then "Which program" / "Not known. DNS Guardian cannot tell which
      program changes DNS settings."
    - For a screen reader the row's name is its two lines and "The opened row lists
      each rule's names and DNS servers."; the opened row's lines are read one by
      one, because a rule can have very many names.
    - Home's second small line: "Last change today {time}, Name-resolution rules, how
      it changed is not known".
    - No notification, no change of state, nothing repaired.

71. **Notifications when Quad9 blocks a name: tabled (owner, 2026-12-12).** The card on
    Settings, the notification, the lines on History and the card on Technical details
    that this entry described are not in the release. The texts are kept with the work
    on the branch `parked/block-notifications`; `docs/product-decisions.md`, 122.
72. **Why the last check was made: two reasons more (2026-12-12; from the acceptance
    run on 0.1.1153.0, not yet read by the owner).** On Technical details, after "Last
    check:", and in the copied details after "Checked at <time> UTC,": "made for a DNS
    change you chose in DNS Guardian" for the readings the app makes before, during
    and after such a change, and "made when the window was opened again" for the
    reading made when the window comes back from the notification area. Both said
    "requested with Check again" before, which now stands only for `Check again`.
73. **`DNS setting`: one Quad9 card, with malware blocking as a setting inside it
    (owner, 2026-12-12; drawing `artifacts/concepts/d-dns-setting-combined.png`).** This
    replaces, in entry 64 part E, the two rows `Quad9` and `Quad9 without malware
    blocking`; the rest of the page is as there.
    - **Neither Quad9 choice in use:** the card is one row as before: `Quad9` with the
      tag `Recommended`, "Encryption required. Quad9 states that it blocks websites
      known to spread malware or steal passwords, and that it does not keep a record
      of your IP address.", and `Use Quad9`. There is no row for "without malware
      blocking".
    - **Quad9 in use:** the first row has the tag, "Encryption required. Quad9 states
      that it does not keep a record of your IP address." and the check mark with "In
      use". Under it, inside the same card and its accent border, a second row:
      `Malware blocking`, the value "On", "Quad9 states that it blocks websites known
      to spread malware or steal passwords. Turn it off only when it blocks a website
      you are sure is safe.", and an ordinary button `Turn off`.
    - **Quad9 without malware blocking in use:** the first row is the same, with "In
      use". The second row has the value "Off", "Off. Quad9 no longer blocks websites
      known to spread malware or steal passwords.", and the button `Turn on`, filled
      as `Use Quad9` is, and an ordinary button where `Use Quad9` would be one (a
      change that is confirmed first).
    - `Turn off` applies Quad9 without malware blocking, after the dialog `Use Quad9
      without malware blocking?` (decision 68) and the Windows prompt. `Turn on`
      applies Quad9. Nothing else about either change differs. They are buttons and
      not a switch: the value is what was last read from Windows, so a change that is
      cancelled or declined never shows as made.
    - Both buttons carry the shield every button on this page has that leads to the
      Windows prompt. (The drawing shows it on `Turn on` only.)
    - For a screen reader the buttons are "Turn off malware blocking" and "Turn on
      malware blocking", each read with the row's description; the value is read with
      the row, "Malware blocking, On" or "Malware blocking, Off".
    - Home's card still says "In use: Quad9" or "In use: Quad9 without malware
      blocking", and so does the row `Your previous settings`. History, Home's
      sentence and the result card name that profile "Quad9 (no malware blocking)", as
      before (decision 59); this entry first said History had the other name, which
      was wrong (acceptance run on 0.1.1158.0, point ER: two names, the owner's to
      settle). The notification-area menu is unchanged.
74. **A change the app was ended during: a row in History (owner, 2026-12-12; decision
    125; the texts are not yet read by the owner).** When the app was ended while a
    change waited for its check and the change is not in place at the next start:
    - History's row: the headline "The change was not kept" in place of "before →
      after"; second line "{connection} · not kept, DNS Guardian was ended before its
      check"; the mark and the settings shown are those found at that start, as in the
      row of a change that was put back. The row's time is when the change was applied.
    - Opened, under the label "What happened": "DNS Guardian made a change at your
      request and was ended before it could check that the Internet still works. The
      change is not in place: these are the settings found when DNS Guardian next
      started." (Until build 0.1.1158.0 the middle sentence was "A change that is not
      checked is put back.", which is not true at a sign-out.)
    - Home's second small line: "Last change today {time}, not kept by DNS Guardian";
      Details' History card: "Last change: today {time}, {connection}, made by DNS
      Guardian and not kept."
    - No card on Home, no notification, no prompt, and no change: Home shows the state
      and offers `Use Quad9` as always.
    - When the change is still in place at the next start (a sign-out or a shutdown
      during the check, where Windows ends the helper too): no new text. History and
      Home say what they say after any change of DNS Guardian's, with the time the
      change was made ("… → Quad9", "{connection} · by DNS Guardian, at your request";
      "Last change today {time}, by DNS Guardian"), there is no notification, and `Your
      previous settings` is offered. The change stays in place (owner, 2026-12-12,
      decision 126). Nothing says that it was never checked.
75. **A breadcrumb in place of the page title (owner, 2026-12-12; drawing
    `artifacts/concepts/d-breadcrumb.png`).** On every page but Home, where the page's
    title stood:
    - The standard WinUI breadcrumb control in the size and weight of a page title
      (28, SemiBold). The first step is `Home`; then the pages taken to get here, in
      order; the last is the page shown and is not a link: "Home > DNS setting", "Home
      > Details > Technical details", "Home > History", "Home > Details > History".
      The earlier steps are in the quieter text color and come forward under the
      pointer, as in Windows Settings. In a contrast theme, which has no quieter
      text, the earlier steps are in the theme's color for links, the page's name
      and the chevrons in its color for text, and a step under the pointer or with
      the keyboard focus is in its highlight color (changed after build 0.1.1161.0,
      where every part was in the theme's text color and the links could not be told
      from the page's name).
    - It follows the list of pages Back uses. Choosing an earlier step goes back to
      that page and takes the later ones off the list.
    - When the steps do not fit, the earlier ones fold into the control's "..." item,
      which opens a short list of them: in the smallest window, "... > Technical
      details".
    - The Back arrow in the title bar, Alt+Left and the mouse's back button are as
      before. Backspace goes back a page too, as in Windows Settings: not while a
      field that takes text has the keyboard focus, not while one of the app's
      questions is open, and not on Home.
    - For a screen reader the breadcrumb is the page's heading (level 1) and has the
      page's name; its steps are named by their words. When a page opens the keyboard
      focus is on Back, as before, and never on a button that changes DNS. Tab goes
      from Back to the breadcrumb's links and then into the page.
    - When a page is shown, a screen reader is told its name: "DNS setting",
      "Details", "Technical details", "History", "Settings", and "Home" on coming
      back to Home (owner, 2026-12-13). Back alone says where the person came from,
      not where they are. Where the focus is on Back already as the page changes,
      a screen reader reads nothing of Back, so the app says it too: "Details. Back
      to Home." Not after a click or a tap on Back itself: Narrator then reads Back
      with its new name, and the app says the page's name alone (acceptance run on
      build 0.1.1168.0: "Back to Home" was heard twice).
    - A click or a tap on a card or link that opens a page does not move the
      keyboard focus onto it: the focus stays where it was, on Back when the page
      has one, and then the rule above applies ("Technical details. Back to
      Details."). Before, the focus went to the card and straight back to Back,
      and Narrator read nothing of Back (the same run). Tab, Enter and Space on a
      card are as before.
    - Home's strip card, which opens Details, is named "Details: the path a lookup
      takes" for a screen reader (it was "The path a lookup takes").
    - A page the person comes back to is where it was scrolled to. A page that is
      opened starts at its top. Either way its sections are closed (owner,
      2026-12-13: "I don't see the point of keeping them open"), so a page that had
      a section open is shorter when the person comes back and is then about where
      it was, not exactly.
    - While one page gives way to another the keyboard focus is on Back and stays
      there; nothing moves it into the new page until the person does.
    - No right-click menu for going back.

76. **The path in Home's strip: always three parts on the person's own connections
    (owner, 2026-12-13; drawing `artifacts/concepts/d-path-three-parts.png`, column
    "Proposed").**
    - Every row of a Wi-Fi, Ethernet or cellular connection is drawn as the
      connection, the first stop on the network, and the DNS service, with a mark on
      each of the two stretches. The shape no longer changes with the state. A VPN's
      row and a rule's row are as before, without a middle stop.
    - The first stop, from the connection's DNS servers and its default gateway:
      "Your router" (a DNS server is the gateway); "A DNS server on your network" (a
      DNS server at a local-network address that is not the gateway; it was called
      "Your router", which was wrong); and with no DNS server on the local network,
      "Your router" when the gateway is at a private or link-local address, "This
      network" when there is no gateway or it is not at such an address (100.64.0.0/10
      included). The IPv4 gateway decides when there is one, because an IPv6 gateway
      is at a link-local address on every network. Where an organization likely runs
      the PC nothing is called "your router", as elsewhere in the app.
    - Pictures: the router keeps its picture; a DNS server that is not the router is a
      computer beside its screen, as in the drawing; "This network" is several points
      joined.
    - The first stretch is marked as before (lock, lock with fallback, eye, not
      known). The second: the same mark where lookups go straight to a provider,
      because Windows' setting covers the whole way; from Quad9's test or what the
      service names itself where the stop is a DNS server, otherwise not known. The
      end mark and the top mark keep their rules.
    - Hover text and the spoken description say what the stop does: "passes these
      lookups on and cannot read them" (with ", unless Windows falls back to
      unencrypted DNS" where fallback is allowed), "passes these lookups on and can
      read them", or "answers these lookups and passes them on". Nothing is said of the stop
      while Windows reports no Internet access. The hover text of a stop that passes
      lookups on gives the gateway's address; of one that answers, the DNS servers'
      addresses, as before.
    - The row as a screen reader hears it (owner, 2026-12-13: the developer to choose
      "the ideal wording that makes things clear to the average user"): the stops are
      said as words inside a sentence ("your router", "this network", "its own
      DNS"); "…then on to a DNS service that is not known." where nothing tells what
      lies beyond a stop that answers, and "…then on to Quad9, though how is not
      known." where only the service is known; a possible fallback is said once, at
      the end of the stretch it applies to ("…then encrypted to Cloudflare, unless
      Windows falls back to unencrypted DNS."); and where nothing is known of any
      stretch, as without Internet access, "Ethernet: how lookups travel is not
      known." Before: "…then not known how to Not known.", "encrypted, with fallback
      allowed to Your router", "not known how to Your router, then not known how to
      Not reached."
    - What a screen reader hears of the card is the rows, and after them only what
      the rows do not say (acceptance run on build 0.1.1168.0, where things were
      heard twice). Where the first row is the person's own connection, the
      sentence under the drawing is not read: "…then encrypted to Quad9." was
      followed by "Readable as far as your router. Encrypted from there to
      Quad9." It is still read while Quad9 is asked ("Asking Quad9…"), without
      Internet access ("Not checked without Internet access."), and for a VPN or a
      rule. Numbered rows begin "Asked first," and "Asked next," (they were
      "First," and "Next,"), and "Windows asks 1 first, then 2." is then not read.
      For a tunnel that always encrypts the row says "encrypted inside the VPN",
      and "WireGuard encrypts what goes through it." is not read after it; where
      nothing is known beyond the tunnel a screen reader hears "Beyond the VPN,
      DNS Guardian cannot see." What is drawn keeps every sentence.
    - Sentences under the strip: unchanged where they were true with the stop drawn
      ("Encrypted from this PC all the way to Quad9.", "Readable from this PC all the
      way to Cloudflare.", "Readable as far as your router. …"). Changed: "the server
      on your network" is "the DNS server on your network"; and the reason on the card
      with `Use Quad9` says "Quad9 already answers through a DNS server on your
      network. Set here too, it stays if that server changes, and lookups leave this
      PC encrypted." where the DNS server is not the router.
    - A connection with both a DNS server on the network and a provider's: the stop
      is the local server alone ("Your router", not "Quad9 and your router" as
      before), the first stretch carries the weaker setting, and the end is not taken
      from the settings.
    - Details: each connection card has a row "IPv4 default gateway" and "IPv6 default
      gateway", after the DNS servers, each only when Windows holds one.
    - The gateway is read whenever the app reads the connections (a network or DNS
      change, `Check again`, the window opened). A default route that changes with
      nothing else happening is shown at the next reading (acceptance run on build
      0.1.1166.0; accepted).
    - Not changed here, and still saying "your router" for any DNS server at a
      local-network address: the label on Details' connection cards, Home's and
      Details' sentences about where lookups go, History, notifications, and the
      sentences of Quad9's test. History and notifications cannot know the gateway,
      which is not stored.

77. **The version in the About card (owner, 2026-12-13: "i'd like to see the version
    number in the about card").** The card `DNS Guardian` under `About` on Settings
    begins with a line "Version <number>", for example "Version 0.1.1169.0": the four
    parts of the installed package's own version, as Windows shows it under Installed
    apps. It stands before "Published by <publisher>." and the line of documents, so
    the card now has three lines where decision 34 says two. Like the publisher's
    line it can be selected and copied, and it is read from the package, not typed.
    The same words begin the build line on Technical details, which is unchanged.

78. **The keyboard focus is not moved while Home is open (2026-12-13; point FS of the
    run on build 0.1.1169.0).** Home puts the focus on `Check again` when Home is
    shown: at start, on coming back from a page, when the window is opened. After that
    a new reading leaves the focus where the person put it, whatever caused the
    reading. Before, every reading moved it to `Check again`.
    - The card with the path is one control for as long as there is a path to draw; a
      reading replaces its drawing and what a screen reader is told of it
      (`FullDescription`). A screen reader does not say the card anew when its words
      change; the state's name and sentence are still announced once per change of
      state, and the card can be read again at any time.
    - When the control that has the focus is itself taken away by a reading (the card
      with `Use Quad9` once DNS is secured), Windows moves the focus to the next
      control, as it does anywhere.
    - A click in the empty part of the line "Last change … · History" does nothing; only
      the word `History` is the link (point FX a). The same for `Try another browser`.
    - History, a connection first seen, for a screen reader: "Ethernet 2, first seen:
      Your router. IPv4 DNS servers: <address>, provided by the network, No
      encryption." without "To" before the servers (point FU). A change still says
      "From … To …".

79. **The components' versions on Technical details (owner, 2026-12-13: "add the
    dependency versions to technical details").** The card `Build` on Technical
    details has a second line under the build line: "Components in use: .NET
    <version>, Windows App SDK <version>, Windows Community Toolkit <version>." Each
    version is read from the component as it is loaded now, not typed: the .NET
    runtime's own description, the Windows App SDK runtime's own report, and the
    toolkit's assembly. A version that cannot be read is "(version not reported)" and
    is never guessed. The About card on Settings keeps to the app's own version
    (decision 77): these are for someone who reports a problem. The Windows App SDK
    runtime travels inside the app's own package (decision 174), so its version in
    use is the one the app was built with; it is read from the loaded runtime file and
    shown as major.minor.
80. **`Check again` stands beside its text, not inside it (2026-12-13; drafts 29 and 30
    of the run on build 0.1.1173.0).** The line "Checked today at <time>" and the
    button `Check again` are a text and a button side by side, in that order, the
    button where it was. Inside the line of text, the button was taken out of the page
    and put back by Windows at every reading, and lost the keyboard focus each time.
    - When Home is shown (at start, on coming back from a page, when the window is
      opened, after a DNS change) the focus is on `Check again` and stays there: the
      rectangle is drawn for a keyboard user, Narrator says "Home", then "Check again,
      button", and Tab goes on to `History`.
    - After `Check again` is chosen the focus is still on it.
    - A reading never moves the focus, the first after a start included (decision 78).
    - A change started from Home or from `DNS setting` shows Home with its progress in
      place of the card with the button pressed; the focus is on `Check again` from
      then on, before the Windows prompt too.
    - Where the text wraps, the button stands beside its first line.
81. **Home puts the keyboard focus on the card with the path, never on `Check again`
    (owner, 2026-12-13).** This replaces the first sentence of decision 78 and the
    first, second and fourth points of decision 80.
    - When Home is shown (at start, on coming back from a page, when the window is
      opened, when a DNS change shows Home, when the introduction or the Start with
      Windows offer is closed) the focus goes to the card "Details: the path a lookup
      takes". Narrator says "Home", then the card with its sentences.
    - Not to the card with `Use Quad9`, also where it stands above: the focus never
      starts on a button that changes DNS.
    - It is given once per showing, and not at all after the person has pressed a key
      or a pointer button. A reading never moves the focus.
    - `Check again` is the first control Tab reaches on Home. When the person puts the
      focus on it and presses it, the focus stays on it.
    - On every other page the focus goes to Back when the page opens, as before.
82. **The end of the path is "being checked" until Quad9's test has answered (owner,
    2026-12-13).** Three things can stand at the end of a row behind a first stop on
    the local network: a DNS service (Quad9, or the name the service gave itself),
    "Not known", and now "Asking Quad9…" under a turning ring.
    - Being checked, drawn: the first stretch as Windows' settings have it (eye or
      lock); the second stretch a grey dashed line with a small turning ring in place
      of its mark; at the end a turning ring, and under it "Asking Quad9…". Hover
      text of the end: "DNS Guardian is asking Quad9 whether it answers behind this
      stop."
    - Under the drawing: "Readable as far as your router. Asking Quad9 where lookups
      go from there." (the first sentence as the first stretch is).
    - For a screen reader: "Ethernet: readable by others to your router, which answers
      these lookups and passes them on, then on to a DNS service that is being
      checked. Asking Quad9…". Nothing is announced when the answer comes; the card
      can be read again.
    - The sentence under the state, in DNS Not Secured behind a router, while being
      checked: "Lookups leave this PC without encryption. Whoever runs this network
      can see which websites you look up." Then, by the answer: unchanged when the
      lookup reached Quad9 encrypted; with "and possibly your Internet provider"
      otherwise.
    - It shows from the first reading after a change until the test answers, usually
      some seconds; ten seconds longer at most when another test was made just
      before. "Not known" is a finding and shows only after an answer.
    - Where the DNS servers set on this PC are a provider's, nothing on Home waits for
      the test and nothing says "Asking Quad9…".
    - The test is made by itself only while the window is open, and at most once in
      ten seconds.
83. **Home is shown with no control holding the keyboard focus (owner, 2026-12-14).**
    This replaces decision 81's first two points.
    - When Home is shown (at start, on coming back from a page, when the window is
      opened, when a DNS change shows Home, when the introduction or the Start with
      Windows offer is closed) the page itself has the focus. No rectangle is drawn
      anywhere. Enter and Space do nothing. The arrow keys, Page Up and Page Down
      scroll the page.
    - The first Tab goes to `Check again`; Shift+Tab goes to the last control. Tab and
      Shift+Tab never stop on the page itself.
    - Home is not scrolled when it is shown.
    - A screen reader says "Home" where Home is shown again, and the window's title
      ("DNS Guardian - <state>") when the window opens; no control is read by itself.
    - A click on an empty part of a page leaves no control with the focus.
    - A reading never moves the focus (decision 78). When the person puts the focus on
      `Check again` and presses it, it stays there (decision 80).
    - On every other page the focus goes to Back when the page opens, as before.
84. **The About card opens to show the third-party notices (owner, 2026-12-14).** The
    card `DNS Guardian` under `About` is a card that opens, like the groups on
    Details. Its lines: "Version <number>", "Published by <publisher>.", the line of
    documents, and "Third-party notices are inside this card."
    - Opened: the title "Third-party notices", then the notices as headings,
      paragraphs and list items: what the licence of DNS Guardian covers; each
      component shipped in the package with what it is, its licence and where that was
      read; the licence texts of MIT (as .NET gives it), the Windows Community Toolkit
      and WebView2 in full; what is used only to build or to test; and that Quad9 is
      no component.
    - The text can be selected and copied. A screen reader finds its headings.
    - The card is closed whenever Settings is opened.
    - If the file cannot be read: "The third-party notices could not be read from the
      app's folder."
85. **A VPN that is asked first is "being checked" too (owner, 2026-12-14).** Until
    Quad9's test has answered, the VPN's row ends in a turning ring with "Asking
    Quad9…" under it, in place of "Its own DNS"; the stretch keeps its pill `VPN`.
    - Under the drawing, with a connection of the person's own asked next: "Windows
      asks 1 first, then 2." (replaced by item 108) / "WireGuard encrypts what goes through it." (or "DNS
      Guardian cannot see inside this VPN.") / "Asking Quad9 what lies beyond it."
    - Hover text of the end: "DNS Guardian is asking Quad9 whether it answers beyond
      this VPN."
    - For a screen reader: "Asked first, WireGuard Tunnel: encrypted inside the VPN to
      a DNS service that is being checked. … Asking Quad9…".
    - After the answer, as before: "Quad9" where it answered, "Its own DNS" otherwise.
86. **No helper check on Technical details; one line about administrator rights
    (owner, 2026-12-14).** The card `Administrator helper check` and its button
    `Check administrator helper` are gone. The card `Build` has three lines: the build
    line, "Components in use: …", and "Only the helper that changes DNS settings runs
    with administrator rights: Windows starts it for one change, after you approve its
    prompt, and it ends when that change is done." No button on Technical details
    leads to a Windows prompt.
87. **`DNS options` (owner, 2026-12-14).** Home's card that was `DNS setting` reads `DNS
    options`, and under it: "Choose between Quad9's non-blocking vs protective service
    or revert to Windows default/DHCP assigned DNS." The page it opens is named `DNS
    options` wherever it was named `DNS setting`: the breadcrumb, what a screen reader
    is told when it opens, and the explanation's "…open DNS options and choose
    Automatic…". The card no longer says what is in use; the page
    marks it, as before.
88. **The DNS options page: the value of Malware blocking, and `Windows default`
    (owner, 2026-12-14).**
    - Quad9 card, row `Malware blocking`: the button, then the value to its right. On:
      `Turn off`, a check mark, "On", mark and word in the accent color. Off: `Turn
      on`, "Off" in secondary text, no mark.
    - The row that was `Automatic`: title `Windows default`; under it "DNS is assigned
      automatically by your network. Usually not encrypted."; button `Use Windows
      Defaults`, with the shield.
      In use: "In use" with its check mark in place of the button.
    - The same action everywhere: Home's button `Use Windows Defaults`; the question
      "Use Windows Defaults?" with `Use Windows Defaults` and `Cancel`; the
      notification area's `Use Windows Defaults…`; and the sentences that name it.
      (Decision 87's "choose Automatic" is "choose Use Windows Defaults".)
89. **`Preferences` (owner, 2026-12-14).** Home's card that was `Settings` reads
    `Preferences`, with "Start with Windows, Notifications, About" under it. The page
    is named `Preferences` wherever it was named `Settings`: the breadcrumb, what a
    screen reader is told when it opens, "Back to Preferences", and "Start with
    Windows is on. You can turn it off in Preferences." On the page the card `Start
    with Windows` comes first, then `Notifications`, then "Good to know" and "About".
    "Settings" by itself is no longer a name in the app; Windows Settings keeps its
    name.
90. **The About card on Home, the notices as a list with links, Technical details on
    Preferences (owner, 2026-12-14).**
    - Home ends with the small heading "About" and the card `DNS Guardian` (version,
      publisher, documents, "Third-party notices are inside this card."). Preferences
      ends with the card `Technical details`, after "Good to know"; under Home's card
      `Preferences`: "Start with Windows, Notifications, Technical details". Details
      keeps the card `History`.
    - Opened, the About card is a list in one panel, its parts divided by hairlines
      ("row" below means such a part): a row "Third-party notices" with the opening
      words; a row "In this app"; a row for each component (name; what it is and its
      licence; links such as `Package on nuget.org`, `Licence`, `Project`); a row
      "Licence texts" and three closed parts, one for each text; closed parts "Licence
      files that ship with the app", "Used to build or to test, not in the app" and
      "How this list was made"; a row "Not a component".
    - A closed part opens and closes by a click on its title, or Enter or Space.
    - A link opens its address in the person's browser.
91. **From the pre-check on build 0.1.1179.0 (2026-12-14).**
    - `History` in Home's header is a link of its own beside the text "Last change …",
      as `Check again` is beside "Checked today at …". Same name, same look, same
      place; a click beside it does nothing.
    - On Home no control gets the focus unless the person gives it one, or Windows
      gives it back to where it was (the button a question was asked from). Tab goes
      round the window without stopping on the page. After the result card is closed
      with its X the page has the focus.
    - `Check again` does not show "being checked" while the settings are the ones
      already answered for: the answer held stays until the new one is there.
    - "Asking Quad9…" is on one line. With Windows' animation effects off the rings
      are still.
92. **About as a page, Third-party licenses as a page under it (owner, 2026-12-14).**
    This replaces decision 90's first, third and fourth points and decision 84.
    - Home ends with the card `About`, "Version, publisher and third-party licenses",
      below `Preferences`; no heading "About" and no card that opens on Home.
    - Page `About` ("Home > About"): the card `DNS Guardian` with "Version <number>",
      "Published by <publisher>." and the line of documents; the card `Third-party
      licenses`, "The software in DNS Guardian that others wrote, each with its
      license".
    - Page `Third-party licenses` ("Home > About > Third-party licenses"; Back is "Back
      to About"): one paragraph of opening words; the heading "In this app" and a card
      for each of the seven components (name; what it is and its license; links such
      as `Package on nuget.org`, `License`, `Project`); the heading "License texts"
      and three cards that open, one for each text; cards that open "License files
      that ship with the app", "Used to build or to test, not in the app" and "How
      this list was made"; a card "Not a component".
    - A card that opens does so by a click on its title, or Enter or Space, and is
      closed whenever the page is shown. A link opens its address in the browser.
    - If the file cannot be read, the page says: "The third-party licenses could not
      be read from the app's folder."
93. **Draft 34 accepted, `Build` on About, Home's area named "Dashboard" (owner,
    2026-12-14).**
    - A click on the title bar to come back leaves nothing with the focus: accepted as
      it is (decision 91's fourth point).
    - Page `About`, from the top: the card `DNS Guardian`; the card `Build`, with the
      three lines of decision 86; the card `Third-party licenses`. Technical details
      has no card `Build` and ends with `Change notifications`. This changes decision
      92's second point and where decisions 79 and 86 put the card.
    - For a screen reader, the scrolling area of Home, which holds the focus when Home
      is shown, is named "Dashboard"; on the other pages it has no name. The word is
      not shown on screen: the page is "Home" in the title, the breadcrumb and Back.

94. **Two sentences brought up to date (2026-12-14).**
    - DNS options, "Why DNS Guardian sets only Quad9", third paragraph, last sentence:
      "That second lookup is also made when you choose Check again, and by itself when
      this window is opened or a network or DNS change is seen while it is open: at
      most once in ten seconds, and never on a timer." It said "when the app starts"
      and "at most once a minute by itself".
    - Preferences, under `Notifications`: "A notification is shown when DNS stops being
      secured, when it becomes secured again, when something other than DNS Guardian
      changes your DNS provider while DNS is secured or partly secured, when a VPN or
      virtual network starts or stops being asked first, and when one with its own DNS
      connects for the first time. …" It also said "when one starts to be asked for
      some names", a notification removed with decision 54.

95. **From the pre-check on build 0.1.1189.0 (2026-12-14).**
    - Third-party licenses: under each component its links stand in a row, each a link
      of its own (`Package on nuget.org`, `License`, `Project`, `Source`), 16 units
      apart, with no middle dots; the row wraps where it does not fit. Narrator's
      Enter on a link opens it.
    - The Windows SDK projection's second link reads "The license address its package
      gives, which downloads a file".
    - Home: the Tab from `About` goes on to `Check again`, not to the page. A card of
      Home that goes while one of its controls has the focus leaves the focus on the
      page, also with the app behind another window.

96. **The card with the path holds "Checked" and the latest change (owner,
    2026-12-14).** This replaces the two small lines of Home's header (request 17,
    part A, kept apart since 2026-12-11) and where decision 91 put the link `History`.
    - Header: the mark, the state, one sentence. Nothing else.
    - The card with the path, from the top: the drawing; a hairline and the sentences
      (where there are any); a hairline; centered, "Checked today at <time>" with the
      `Check again` icon after it; centered under it, "Last change today <time>, …",
      a middle dot, a space, the link `History`.
    - One frame round all of it. The path's part opens Details and is highlighted under
      the pointer; the two lines are not part of it.
    - Tab order: `Use Quad9` (where its card is above the path), a card from the app,
      the path, `Check again`, `History`, `DNS options`, `Preferences`, `About`.

97. **A card `DNS options` on Details; "Dashboard" only while the page has the focus
    (owner, 2026-12-14).**
    - Details, after `Checked with Quad9` and before `History`: the card `DNS options`,
      "Choose between Quad9's non-blocking vs protective service or revert to Windows
      default/DHCP assigned DNS.", with the icon it has on Home. Breadcrumb from there:
      "Home > Details > DNS options".
    - For a screen reader the page of Home is named "Dashboard" only while the page
      itself holds the focus; with a control focused it has no name.
    - Home's cards `DNS options`, `Preferences` and `About` stay cards.

98. **From the pre-check on build 0.1.1197.0 (2026-12-14).**
    - The line of the latest change wraps as text and each of its lines is centered;
      `History` follows the middle dot and a space on the last line and is never alone
      at the start of a line. `Check again` stays on the middle of the first line of
      "Checked today at …" at every Text size.
    - A click on a part of a page that is no control gives the page the focus: no
      control keeps it or its rectangle.
    - In a contrast theme every card has the same frame, the color of a button's text.
    - Without Internet access and without a connection, the card `Details` stands in
      the path's place, inside the same frame, with the two lines under it.
    - Third-party licenses: every link is underlined and wraps where it is wider than
      its card; the titles of the cards that open wrap.
    - The app's questions: the button that carries the choice wraps its name where it
      is narrower than the name.

99. **The first Home fits a laptop's screen; the path's highlight (owner, 2026-12-14).**
    - The introduction never stands beside a card with `Use Quad9` or `Use Windows
      Defaults`. It comes the first time Home has no action to offer, before the offer
      "Start with Windows?". Home's one card from the app is, in this order of
      precedence: a result, the organization's card, the introduction, the offer.
    - The window is as tall as Home needs, up to the work area's whole height. The
      margin above and below is kept only while Home fits inside it.
    - Under the pointer the path's part of its card is highlighted as the cards
      `DNS options`, `Preferences` and `About` are. The two lines under it are not.

100. **A breadcrumb that does not fit is drawn smaller (owner, 2026-12-14).**
    - In the size of a page title (28 units) where all its steps fit.
    - Where they do not: the whole breadcrumb smaller, just enough to fit, down to the
      size of body text and no further. That is half its size at Text size 100% and
      about seven tenths at 200%, because Windows enlarges large text less.
    - Only at that size are the earlier steps folded into "...". The last step, the
      page's name, is never cut.

101. **From the pre-check on build 0.1.1202.0 (2026-12-14).**
    - After a change of Text size the page has the window's new size, as after every
      resize the app makes.
    - A question's words scroll where the question is taller than the window allows;
      none is cut.
    - Between the middle dot and `History`: one space.

102. **No offer to start with Windows; `No Internet` as a status (owner, 2026-12-14).**
    - Home has no card "Start with Windows?". Starting with Windows is on from the
      first start; its switch is on Preferences.
    - The introduction: "DNS Guardian checks how Windows is set up to look up website
      names. It changes no DNS setting unless you ask. It starts with Windows; you can
      turn that off in Preferences." (draft)
    - `No Internet`, under the state: "DNS Guardian waits for Internet access, then
      checks again by itself." (draft, to be settled on pictures of the variants: no
      connection; connected without Internet; limited; and each with DNS servers set
      by hand, which adds the card "Use this network's own DNS").

103. **A more striking path on Home (owner choice, decision 172: options A, B and C).**
    The path keeps every shape, word, state and color of decisions 52 to 56, 76 and 82
    (`LookupPath.cs` is unchanged); only how it is drawn changes. Sizes of decision 54
    change: a stretch's line is 3 units (was 2; dash patterns are in multiples of the
    thickness, so they keep their proportions), the mark at the end of a row is 40
    (was 36), and the icons stay 24.
    - **A. Lit where encrypted.** Under a stretch marked encrypted, and under one inside
      a tunnel that always encrypts, a 10-unit line with round ends in the Secured
      color at 25% (dark) or 16% (light). Behind the DNS Secured lock at the end, and no
      other, a 64-unit radial halo in the Secured color, 34% (dark) or 22% (light) at
      its middle, fading to none. In a contrast theme there is neither glow nor halo.
    - **B. What others can read.** A caption-size token over each stretch: encrypted or
      inside a tunnel that always encrypts, seven dots in the Secured color in a solid
      outline; encrypted with fallback allowed, the same dots in the Partly Secured color
      in a dashed outline; readable, `example.com` in text color in a dotted outline in
      the Not Secured color. None where the app cannot say: not known, inside a VPN,
      by a rule, being checked. `example.com` with a plain outline stands over the
      start of a row, unless its first stretch is readable, and over an end that is a
      named DNS service or a VPN's own DNS (none over Not known). The name is a sample,
      and each hover text says so: "example.com is an example, not a name you looked
      up." The hover texts are in `PathTokens` (Core), which a test owns. Tokens are
      hidden from a screen reader, whose sentence already says encrypted or readable;
      they grow with Text size, and the drawing's narrowest width counts the widest
      one. They add about 26 units to a row's height.
    - **C. Drawn in after each check.** When Home is shown, after a reading ends, and
      when a reading changes the drawing, each stretch (with its mark and token) is
      revealed from its start to its end in turn, 250 ms each, with Windows' decelerate
      curve. Stops, labels, the end mark and the state mark never move. Once, never
      looped, and not while "Asking Quad9…" shows. With Windows' animation effects off
      the drawing appears at once, as the rings are still then.

104. **Starting DNS Guardian again brings the window forward where it is; the Close button after a hide (owner, 2026-12-17).**
    The owner found that each start seemed to open a new copy. Within one package it
    does not: the second start is handed to the running copy (`Program.cs`, an
    `AppInstance` key) and ends after about 140 ms. What the owner saw were two
    differently signed packages on one PC, a test build and a release; Windows treats
    each as its own app, with its own Start entry, tray icon and start at sign-in. One
    copy across differently signed packages is out of scope.
    - **Which page.** Hidden in the tray: Home, in front, with a fresh read, as before.
      Open on any page: brought to the front on the same page (before, it jumped to
      Home). Minimized: restored on the same page, in front. While a DNS change is
      running the window keeps the change's page in every case. The tray icon and a
      notification still open Home (decision 38), and a start at sign-in stays quiet.
      The rule is `WindowOpeningPage` (Core), which a test owns. A relaunch keeping the
      page was behavior that came from code, not from a recorded decision.
    - **How the start is handed over.** As Microsoft's single-instance sample does: the
      redirect runs on another thread, the new process waits for it with
      `CoWaitForMultipleObjects`, lets the running copy take the foreground
      (`AllowSetForegroundWindow`) before redirecting, and calls `SetForegroundWindow`
      on the running copy's visible main window after. No mutex: the app carries the
      Windows App SDK inside its package, so the `AppInstance` key is enough.
    - **Answer to the open question of item 37.** The red Close button after closing
      with the X and opening again is a platform fault, not the test harness:
      microsoft-ui-xaml issue 12232 (open, no reply from Microsoft), the same trigger
      as here. The pointer's leaving was told to `ReunionWindowingCaptionControls`
      (item 37) with no effect on a real PC either. What works is the issue's
      workaround: `WM_NCMOUSEMOVE` with `HTNOWHERE` and the pointer's screen position,
      sent to the top-level window just before a hidden window is shown. Nothing is sent
      when the window is hidden. The faded title of issue 12359 was not seen and is not
      handled here.
    - **Seen on a real PC** (2026-12-17, with a loose test registration of this
      change): close with the X, start from Start with the pointer away, 10 of 10 with
      the Close button neutral at 0.2, 1 and 3 seconds, and red (454 red pixels) only
      with the pointer on it before the click.

105. **Who can read a lookup, taught where it is drawn (owner, 2026-12-21; decision 178).**
    The owner ticked three lessons the Mac app had iterated on.
    - **The eye is a button.** On a row's first readable stretch only. Name "How to
      encrypt this stretch", hover text "Not encrypted on this stretch: someone here can
      read each name looked up, such as example.com. Press to see how to encrypt it on this
      PC." A panel opens on a press (Enter, Space, touch, Narrator) and never by itself:
      title "Not encrypted between <connection> and <first stop>", "Someone on this network
      can read and record each name this PC looks up here, such as example.com.", the
      heading "To encrypt it on this PC", three numbered steps (Press Use Quad9. Windows
      asks for your approval. DNS Guardian checks that the Internet still works and, if it
      stops, puts your previous settings back.) and the Use Quad9
      button with the shield. Five cases (`ReadableStretchHelp`, Core): the steps; signs of
      an organization or a VPN or a rule, where a caution comes first, the button is
      plain and the second step reads "DNS Guardian asks you to confirm, then Windows asks
      for your approval."; Quad9 set on another connection while this one uses its own
      setting (said, and the steps stay where Home offers Use Quad9); a change running; Home offering nothing to press. The panel has no
      height of its own and shows whole in the window the app sizes for Home (item 107); on a
      screen too short for it, it scrolls inside the window, and scrolled to its end it shows
      its button whole.
    - **Who records.** Under a readable path Home says "Anyone on this network can record
      each name." (or "Anyone on the way to <service> can record each name."). One line of
      what the named provider's own policy states about logging IP addresses follows on
      Home, and on each connection on Details: "Quad9 states it does not log your IP
      address." and so on. A press, "What the policy says", opens the quote, a link to the
      page, the day it was read and "DNS Guardian cannot verify what a provider does."
      Where no single provider can be named (several services, a router, a VPN, a rule) the line is "Logging of your IP address: Not known."
      with the reason, and no press. Details gives each connection the line Home's strip gives its row, so the two never name different services. Never "does" or "does not", always "states" (rule 6).
    - **Details' statement.** One sentence under each connection's facts (rule 2: it is
      true of what Windows holds, and there is none where the setting is not confirmed).
    - Rules 1 to 9 hold: nothing is hidden, nothing alarms, and the panel says less in
      plain words and the precise term (DNS over HTTPS) stays one step down on Details.
    - **Untouched:** states, marks, colors, the helper, when DNS changes, every network
      contact, notifications.

106. **Home's button reads `Secure my DNS` (owner, 2026-12-22; decision 180).** A person
    who does not know Quad9 cannot tell what `Use Quad9` does, so the button names the
    outcome, and the sentence beside it names the provider before the press.
    - **The button.** Label and accessible name `Secure my DNS`, sentence case, no
      ellipsis; the shield stays before it. Access key S (Alt+S), in place of U; no other
      control in the window uses S. Narrator says "Secure my DNS, button", then the card's
      title and sentence as its help text, then "Alt, S". The eye panel's button is the
      same action and reads the same.
    - **The sentence beside it** names Quad9 and says the change can be undone, in every
      case. The ordinary case (Quad9 replaces no provider or server set by hand) reads
      "Switches this PC to Quad9's encrypted DNS. You can undo it." With Quad9 already
      answering through the router: "Sets Quad9 on this PC, so lookups are encrypted as
      they leave it, even if the router changes. Windows asks you first, and you can undo
      it." (behind a DNS server that is not the router, "…even if that server changes…").
      These replace the ordinary row of item 64's table and decision 171 (c)'s sentence.
    - **Sentences that name the button** say `Secure my DNS`: the eye panel's first step,
      now "Press Secure my DNS to switch this PC to Quad9's encrypted DNS." (item 105), and
      its paragraph where Home offers nothing to press; Details' statement for a
      connection whose lookups leave unencrypted; the advice under "What you can do" on
      Details, "DNS Guardian can set this up for you with Quad9: choose Secure my DNS on
      Home."; the notification for a Wi-Fi network not seen before.
    - **Where this brief names Home's `Use Quad9`** (section 1, principle 3; section 6,
      items 13, 31, 35, 64, 81 and 105, among others), read `Secure my DNS`; its access
      key U in the Keyboard row of section 4 is S. `Use Quad9` on Change DNS, now `DNS
      options`, is unchanged.
    - **Untouched:** `DNS options` (`Use Quad9`, `Use Quad9 without malware blocking`,
      `Use automatic DNS`), the notification-area menu's `Use Quad9…`, History, result
      cards and notifications that record what was set, the dialogs, the shield, what the
      change does and the helper.

107. **The eye's panel shows whole at a large Text size (owner, 2026-12-22; decision
    181).** At Text size 200% the panel was capped at 480 units and scrolled in every
    window, with `Secure my DNS` below the scroll. The owner wanted the scroll bar gone.
    - **The panel** has no height of its own: it is as tall as its words, and its pop-up
      keeps it inside the window. On a screen too short for it, it scrolls inside the
      window, starts at its title, and scrolled to its end shows its button whole.
    - **The window never shrinks below Home's fitted size.** Once Home has been fitted at
      the Text size in use, a drag of an edge stops at that size, on every page, until
      Home is fitted again; it is lowered where Home becomes shorter and raised where it
      becomes taller. It is never larger than the work area. Item 44's numbers stay as the
      floor: before the first fit, and after Text size changes until Home is shown again.
      On a 3840 by 2160 screen at display scale 125% the ordinary Home at Text size 200%
      is 1280 by 860 units; the smallest window there was 460 by 480.
    - **A size the person sets** is kept, never made smaller, and made larger only where
      Home needs more room than it gives (item 58). Nothing is resized while the person
      drags the window; it is fitted once the drag ends.
    - **Step 3** of the panel reads "DNS Guardian checks that the Internet still works
      and, if it stops, puts your previous settings back." (item 105).
    - **Not chosen:** scaling the page down to fit a smaller window, which would shrink
      text a person enlarged on purpose with Windows' Text size.
    - **Untouched:** the panel's other words, the quote "What the policy says" opens,
      Text size itself, what the app's own check does, and the helper.

108. **Which answer Windows uses, not an order of asking (owner, 2026-12-27; decision
    182).** Home said "Windows asks 1 first, then 2." under a VPN's row and the person's
    own. Measured on Windows 11 with two ordinary connections, Windows sends each lookup
    to both connections' DNS servers at the same moment and uses 1's answer unless 1 says
    the name does not exist or does not answer; a rule for some names sent them to its
    own server alone. The owner chose the new sentence, and to correct every sentence
    that said a VPN or a rule is asked first.
    - **Home, under rows 1 and 2:** "Windows uses 1's answer if it has one, and may ask
      2 at the same time.", with 1 and 2 in bold, the 1 of "1's" too. "May": a VPN can
      keep lookups from leaving any other way, as WireGuard is designed to outside a
      full tunnel, and DNS Guardian cannot see whether it does.
    - **Beside a rule for every name:** "1 is asked instead of your connections' own DNS
      servers." A VPN that a rule for every name sends lookups to is 1, the person's own
      row has no number, and the line reads "A rule sends every name to 1."
    - **For a screen reader** the rows carry no order words ("Asked first," and "Asked
      next," are gone), and the sentence under the drawing is read with the rows' names
      in place of 1 and 2: "Windows uses WireGuard Tunnel's answer if it has one, and
      may ask Ethernet 2 at the same time."; "The rule for every name is asked instead
      of your connections' own DNS servers."; "A rule sends every name to WireGuard
      Tunnel."
    - **The states.** `DNS via VPN` reads "Windows prefers a VPN's DNS for your
      lookups." and Details opens with "Windows prefers a VPN or virtual network's DNS
      servers for your lookups, so they see them. DNS Guardian cannot see how it
      protects them." `DNS via Rule` reads "A rule sends every lookup elsewhere." and
      Details opens with "A rule on this PC sends every lookup to <where>. DNS Guardian
      cannot see how they are handled there."
    - **Home's other lines.** A VPN alone: "Inside the VPN, which DNS Guardian cannot
      see into." One path through a rule: "Sent by a rule to <where>, which DNS
      Guardian cannot see into." The IP logging line: "A rule sends lookups to <where>,
      which DNS Guardian cannot see into." The card under the path behind a VPN:
      "<connection> is set without encryption" (it read "… is asked second, without
      encryption"), or "<connection> may fall back to unencrypted DNS", with "… Windows
      still prefers the VPN. …"; beside a rule "… The rule still sends every lookup
      elsewhere. …". The eye's panel: "Windows prefers a VPN: <name>." and "A rule for
      every name sends lookups to <where>."
    - **Details.** The VPN's tag is `Preferred`, or `Asked for every name` where a rule
      for every name sends lookups to it; the rule's own card has no tag, since its
      title says it. Row `Lookups`: "Preferred: Windows uses this connection's answer if
      it has one. Its interface metric is 5, against 25 for Ethernet 2; Windows prefers
      the lowest." or "Asked for every name: a name-resolution rule sends every name to
      DNS servers reached through this connection." "What this means" ends "Windows
      uses the answer of the connection it prefers, if it has one. While "<name>" is
      connected, that is its DNS server. Your other connections may be asked at the
      same time." A connection's statement: "Windows prefers <VPN> over these servers."
      or "A rule for every name sends lookups to <where> instead of these servers."
    - **Notifications, History and Preferences.** "… is no longer preferred." in place
      of "… is no longer asked first."; "A rule on this PC now sends every lookup to
      <where>. DNS Guardian did not set it."; rows already in History keep their words.
      Preferences: "… when Windows starts or stops preferring a VPN or virtual network,
      …".
    - **Kept:** "Windows now puts its DNS servers first, before …" and "… comes first
      again" in notifications, which say which DNS Windows prefers; "Windows looks at
      such rules before your connections' own DNS servers".
    - **Where this brief quotes the earlier words** (items 47, 49, 52, 54, 55, 64, 76,
      85 and 94), read these.
    - Not measured: a VPN of any kind, and a rule for every name. Microsoft's page "VPN
      name resolution", about Windows' own VPN profiles, says the preferred interface is
      asked first and every interface after a timeout; "may ask 2" holds either way.

109. **Every connection numbered by interface metric; the metric on Details only
    (owner, 2026-12-27; decision 183).** The owner asked why the adapter's metric was
    not used to order the rows, and chose "Number every connection by metric on Home;
    show the metric on Details only" over also showing each metric on Home. Windows was
    measured to use the answer of the connection with the lower metric.
    - **Home.** Each connection with DNS servers is numbered 1, 2, 3 by its lowest
      interface metric, the lowest first, and the rows stand in that order; the number is
      the only sign of the metric, and no figure is drawn. The sentence under the rows
      grows: "Windows uses 1's answer if it has one, and may ask 2 and 3 at the same
      time." Connections with equal metrics get no number, and numbering stops at the
      first tie; where only 1 is numbered the sentence ends "…may ask the others at the
      same time." No number is given when a metric is unknown or one connection alone
      has DNS servers. A VPN asked only for some names has no row and no number.
    - **A rule for every name** keeps 1, and the rows beside it stay unnumbered whatever
      their metrics, because Windows sent the names such a rule covers to its servers
      alone.
    - **For a screen reader** the sentence is read with the connections' names in place
      of the numbers, and each card's `Preference` row is part of what the card says.
    - **Details.** Each card of a connection with DNS servers has a row `Preference`
      after `Internet`: "1st. Interface metric 5, the lowest. Windows prefers the
      lowest.", "2nd. Interface metric 25, after WireGuard Tunnel's 5. Windows prefers
      the lowest.", "Not numbered. Interface metric 25, the same as Wi-Fi's. DNS
      Guardian cannot say which Windows prefers.", "Not numbered. Interface metric 25. A
      rule for every name decides, not the metric.", or, for one connection alone,
      "Interface metric 25. No other connection has DNS servers." The preferred VPN's
      row `Lookups` keeps its words (item 108).
    - Equal metrics: Windows still chose one connection, but the measurement did not
      find its rule, so none is named.
110. **How a lookup travels (owner, 2026-12-27; decision 183).** Chosen from the preview
    the owner approved: Home's look, larger; motion once on opening and on each press of
    `Send an example`, never looped; both entries (the footer link and `See what it
    changes`); one line always under the drawing; `Now` and `After`.
    - **Drawn:** an app, Windows, the hosts file only when the person's file lists
      names ("Hosts file", counted on hover with up to 20 names), Windows' name rules,
      then each connection's route with Home's marks, joined to Name rules by a fork the
      dot travels. Nothing is claimed inside or beyond a VPN.
    - **A rule for every name** (a rule of its own, or a VPN one sends every name to) is
      the only way the example travels: "Windows checks its name rules: one sends every
      name, example.com included, to <where>." and "Windows asks it instead of your
      connections' own DNS servers." The measurement found 130 of 130 such lookups went
      to the rule's server alone.
    - **A rule for some names** gets a pass of its own after the example's, with its
      name on the dot; each sentence is lit when the dot of its pass reaches the stop it
      speaks of.
    - **After** changes only what Secure my DNS changes: active hardware Wi-Fi and
      Ethernet. A tethered phone or any connection Home marks "Not managed by DNS
      Guardian." stays as it is.
    - **The hosts file (owner: yes).** The one new thing read from Windows: the names in
      `drivers\etc\hosts`, counted, held in memory while the page is open, never stored,
      logged or put in History. "Windows looks in the hosts file first: example.com is
      not among its 23 names." or the same with "lists example.com, so Windows answers
      from it and asks no DNS server." The file is read from the path Windows' own
      setting names.
    - **Browsers (owner: no).** The 11 December rule stands: no browser setting is
      read. The left-out line says browsers may use their own DNS.
    - **Which answer.** "Windows may send the name to the DNS servers of A and B at the
      same moment, and uses the preferred connection's answer if it has one." The view
      does not say which service answered. A rule for some names sends those names to
      the rule's servers only. No metric figure is shown, and equal metrics are not
      numbered (item 108).
    - **Colour** says encrypted or readable only. No firewall stop, no "answer used",
      no alarm words, no promise about Quad9 blocking beyond what was measured, and
      nothing fetched from the network.
    - **Motion:** a dot crosses each leg in 320 ms, branches together, the sentences
      lighting in turn. With animation effects off nothing moves and nothing is dimmed.
    - **Words always shown:** "example.com is an example, not a name you looked up."
      and "Not drawn: the hosts file, Windows' cache, add-on name providers, firewall
      filters, and browsers that use their own DNS." (the hosts file is dropped from
      it when read).
    - **Untouched:** Home's drawing and words, and every path that changes DNS.

### Wording from the mock-ups

The mock-up sources are not in the repository. These are their texts.

Home, fixed: "These are the settings Windows holds, not proof of how each lookup
travels." Buttons: `Use Quad9`, `Verify now`, `Restore previous settings`, `Use automatic
DNS`, `Explain my DNS`. Page links: `Change DNS`, `History`, `Settings`, `Details`.

| State | Provider line | Why | Evidence sentence | Under the accent action | Secondary line | Quiet action |
|---|---|---|---|---|---|---|
| DNS Secured | by Quad9 | Every DNS server in use is set up for encrypted lookups, with no unencrypted fallback. | Wi-Fi, encryption required | none | none (another provider: decision 2) | `Restore previous settings`, with a snapshot |
| DNS Partly Secured | by Cloudflare | decision 1 | Wi-Fi, encryption preferred, fallback allowed | Replaces Cloudflare with Quad9, with encryption required. Windows asks for your approval first. | To keep Cloudflare, turn off fallback in Windows Settings: Network & internet, Wi-Fi, DNS server assignment. | |
| DNS Not Secured | see section 3 and decision 13 | see section 3 and decision 13 | Wi-Fi, not encrypted (not read: "Wi-Fi, settings not reported") | Sets Quad9 with encryption required. Windows asks for your approval first. Your current settings are saved, and put back if the connection stops working. ("Replaces <provider> with Quad9, ..." or "Replaces it with Quad9, ..." by cause) | Known provider: To keep Google Public DNS, turn on encryption in Windows Settings: Network & internet, Wi-Fi, DNS server assignment. | |
| No Internet | DNS is not judged without a connection | Windows does not report normal Internet access. This network may require you to sign in. | Wi-Fi, limited access, as Windows reports it. Right-hand label "Not reached". Address line "Quad9 is set: 9.9.9.9 ..." | none | If the sign-in page will not open, Use automatic DNS takes DNS servers from this network. Windows asks for your approval first. | `Use automatic DNS` |

Right-hand labels: the provider's name, "Your router", "A server on your network", "Not
recognized", "Not confirmed", "Not reached". Not-read address line: "No DNS server
reported".

Last line: "Checked today at 14:31." followed by "No changes seen yet." or "Last change:
today 14:02, Wi-Fi, made by DNS Guardian." (or "origin unknown").

Introduction card: "DNS Guardian checks how Windows is set up to look up website names.
It changes nothing unless you ask." Close button named "Close this introduction".

Change DNS page. Lead: "Windows asks for your approval before any change. DNS Guardian
changes your active Wi-Fi and Ethernet connections only, and saves your current settings
first."

| Card title | Sentence | Button |
|---|---|---|
| Quad9, recommended | Encryption required. Quad9 blocks websites known to spread malware or steal passwords, and states it does not keep a record of your IP address. | `Use Quad9` |
| Quad9 without malware blocking | The same encryption and privacy, but no website is blocked. Choose this only when Quad9 blocks a website you are sure is safe. | `Use Quad9 without malware blocking` |
| Previous settings | Puts back the settings your connections had before DNS Guardian last changed them. | `Restore previous settings` |
| Automatic DNS | Takes DNS servers from the network you are connected to. Lookups are then usually not encrypted. Use this if a network's sign-in page will not open. | `Use automatic DNS` |

Then the expander "Why DNS Guardian sets only Quad9". The four actions stay on the page,
unavailable, until a change has finished.

Progress: "Waiting for your approval" / "Windows is asking whether DNS Guardian may
change DNS settings. Nothing changes until you choose Yes." Then "Quad9 is set on Wi-Fi.
Watching your connection" / "If Windows stops reporting Internet access, your previous
settings are put back. This takes up to 30 seconds."

Explain my DNS: headings "What this means", "Who answers your lookups", "Why", "What you
can do", expander "Technical details", and the closing note "This explanation is written
on this PC from your current settings. Nothing about your DNS is sent anywhere." The
advice now reads "choose Use Quad9 on Home".

History: the existing lead without its sentence on unknown origins, which moves under the
list: "Windows does not tell apps which program changes DNS settings, so most changes
DNS Guardian did not make are of unknown origin." Then `Clear this list`.

Settings: headings "Notifications", "Start with Windows", "When DNS Guardian is closed",
"Exit", each with today's text. Exit: "Closing the window keeps DNS Guardian running in
the notification area. Exit ends it; your DNS settings stay as they are unless you chose
otherwise above."

Details: headings "All network adapters", "Signs of an organization", "Change
notifications", "Build", "Administrator helper check", each with today's text.

Tray: tooltip "DNS Guardian: DNS Secured by Quad9"; menu "DNS Secured by Quad9" (default,
opens the window), `Verify now`, separator, `Exit`.

### Result card (final table)

The title says what happened to the settings, and is "Nothing was changed" whenever they
are untouched. Recovery instructions are never shortened. "<connections>" is the names of
the connections that were changed when DNS Guardian can read them after the change (for
example "Wi-Fi"), otherwise "your Wi-Fi and Ethernet connections". Rows marked + were
added from the code; the others are the design session's drafts. Confirmed by the owner
on 2026-12-07 with these severities: no row uses Success, because a green check under a
`DNS Not Secured` mark would mislead and green must not return as a second "good" color.
Informational for results that did what was asked or left everything untouched by the
person's choice; Warning where something went wrong but the settings are known; Error
for the two rows named.

| Outcome in the code | Severity | Title | Text |
|---|---|---|---|
| Completed, a Quad9 profile | Informational | <profile> is set on <connections> | Windows reported Internet access after the change. Your previous settings are saved. |
| RolledBack, Internet lost | Warning | The change was undone | Windows stopped reporting Internet access after <profile> was set, so your previous settings were put back. |
| RolledBack, no answer | Warning | The change was undone | <profile> did not answer a test lookup, so your previous settings were put back. Try again later. |
| ElevationDeclined | Informational | Nothing was changed | You declined the Windows prompt. |
| NoChangeNeeded, a Quad9 profile | Informational | Nothing was changed | Your Wi-Fi and Ethernet connections were already set to <profile>. |
| NotStarted, no Internet | Informational | Nothing was changed | Windows does not report normal Internet access right now. If this network needs you to sign in, sign in first and then try again. |
| + NotStarted, not a profile DNS Guardian sets (cannot be reached from the window) | Informational | Nothing was changed | <name> is not a provider DNS Guardian sets. |
| Failed, helper not started | Warning | Nothing was changed | The part of DNS Guardian that changes settings could not be started. |
| + Failed, helper refused or reported failure | Warning | The change could not be made | The state on Home is what Windows reports now. |
| Completed, but not confirmed | Warning | The change was made, but could not be confirmed | Windows does not report <profile> with encryption on <connection>. The state on Home is what Windows reports now. |
| RollbackFailed | Error | Your previous settings may not be back | DNS Guardian tried to put them back and could not confirm that it worked. If the Internet does not work, open Windows Settings, Network & internet, choose your connection, and set DNS server assignment to Automatic. |
| OutcomeUnknown | Error | DNS Guardian could not confirm what happened | The state on Home is what Windows reports now. If the Internet stops working, choose Restore previous settings or Use automatic DNS. |
| Completed, restore | Informational | Your previous settings were put back | The state on Home is what Windows reports now. |
| NoChangeNeeded, restore | Informational | Nothing was changed | There are no previous settings to put back. |
| Completed, automatic | Informational | DNS now comes from the network | Your Wi-Fi and Ethernet connections take their DNS servers from the network. Lookups are not encrypted unless the network provides that. |
| NoChangeNeeded, automatic | Informational | Nothing was changed | Your connections already take their DNS servers from the network. |

The "(as in a hotel or café)" of today's no-Internet message is dropped, as drafted. The
technical detail the helper returns stays available under the card, labelled as such.

### Notifications (final table, confirmed by the owner on 2026-12-07)

The title is the state name exactly, or "DNS provider changed". The body is the cause,
"The DNS settings of <connections> changed. ", when DNS Guardian saw a connection change
other than by its own action, followed by one fact. One button, `Open DNS Guardian`.
When they are shown does not change. Change from today: the cause sentence now also
leads the three lower rows when a connection is named; today only the first three have it.

| From | To | Title | Fact |
|---|---|---|---|
| DNS Secured | DNS Not Secured | DNS Not Secured | DNS was secured before. |
| DNS Partly Secured | DNS Not Secured | DNS Not Secured | DNS was partly secured before. |
| DNS Secured | DNS Partly Secured | DNS Partly Secured | Windows may now fall back to unencrypted DNS. |
| DNS Not Secured | DNS Partly Secured | DNS Partly Secured | DNS is provided by <providers>, but Windows may fall back to unencrypted DNS. |
| DNS Not Secured or DNS Partly Secured | DNS Secured | DNS Secured | DNS is provided by <providers>. |
| Same state, other provider, servers changed | | DNS provider changed | DNS is now provided by <providers>. Before, it was <provider>. (second sentence only when known) |

No notification: first evaluation, No Internet, a change DNS Guardian made itself, an
unchanged state with the same provider.
