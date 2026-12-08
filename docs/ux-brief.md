# UX brief and visual system

Status: approved by the owner on 2026-12-07 for implementation. Implemented so far: the
four tray icons (`build/New-StateIcons.ps1`). Everything else is still to be built.
This work changes presentation and flow only. It adds no feature, no network contact, no
telemetry, and no change to when DNS is modified.

Mockups: https://claude.ai/artifact/3E29whXiNMUUooFz8Npc1X

## 1. UX brief

### User

One person in three moments. They install the app themselves.

| Moment | How often | Question | Served by |
|---|---|---|---|
| The glance | Daily, two seconds | Am I still private? | Tray icon, tooltip, tray menu, notification |
| The look | Occasional, after a trigger | What changed, and why? | Home |
| The inspection | Rare | Which adapters and servers exactly? | Details |

### Jobs

1. Tell me the state of my DNS at a glance, in words I understand.
2. Tell me who answers my lookups and why the state is what it is.
3. Let me fix it in one step, and show me what happened.
4. Let me go back to what I had.
5. Tell me once when protection changes, and stay quiet otherwise.

### Principles

1. **Same layout in all four states.** Only the mark, the words, the evidence and the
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

Home with drill-in pages and a back button. No permanent navigation pane.

| Screen | Holds | Reached from |
|---|---|---|
| Home | State mark, state, provider line, one sentence of why, evidence rows, settings note, accent action when needed, `Verify now`, `Restore previous settings` when a snapshot exists, `Explain my DNS`, last check and latest change, links to the four pages. Also: introduction card (first run), result card (after a change), organization or VPN card (only when signs are found), the existing offer to set the provider again. | Tray left click, tray menu first item, notification |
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
- **Left click:** opens the window on Home.
- **Right click:** native menu. First item is the state ("DNS Secured by Quad9"), enabled
  and default, and opens the window. Then `Verify now`, a separator, `Exit`.
- **Notification:** title is the state name, body says what changed, one button,
  `Open DNS Guardian`.

## 3. Visual direction

### Chosen by the owner, 2026-12-07

| Element | Choice |
|---|---|
| Layout | B: the state mark above a large state title (`TitleLargeTextBlockStyle`) |
| Evidence | B: a line from "This PC" to the provider; solid, dashed or dotted repeats the encryption setting, with an icon on the line |
| State colors | Aliased as `DnsGuardianState*Brush`. Owner's decisions of 2026-12-07: `DNS Secured` is teal; `DNS Partly Secured` is the same teal lock with an amber badge; `DNS Not Secured` is amber, not red; `No Internet` is grey. Red is kept for real errors. The tray icons come in two sets, one for a dark and one for a light taskbar |
| State mark | A padlock with the letters DNS, drawn by us. Letters are left out below 32 px. Each mark fills its square to within one pixel on every side |

| State | State mark | Icon on the line |
|---|---|---|
| DNS Secured | Closed lock, solid body | The same, without letters |
| DNS Partly Secured | Closed lock, solid body, in the Secured teal, with a "!" in an amber round badge | The same, without letters |
| DNS Not Secured | Open lock, empty body, in amber. The shackle is a hook with its free end high above the body | Eye: `View` glyph (U+E890) of Segoe Fluent Icons |
| No Internet | Closed lock, solid body, in grey, with a grey cross in a round badge | The same, without letters |

Approved by the owner on 2026-12-07, after the first drawings. The badges follow Windows
Security: "!" means it works but needs a look, a cross means it does not work. The "!"
badge replaces a half-filled lock, which nothing else uses and which was the hardest
pair to tell from the solid lock at 16 px. The cross replaces a slash, which wiped out
the Wi-Fi arcs at 16 px. The letters DNS with a slash were tried for No Internet and
not used: unreadable at 16 px, and they say "DNS is broken" rather than "not judged".

Changed by the owner on 2026-12-07, after seeing the icons on the taskbar (dark, at
125% scaling):

- **Amber in place of red for `DNS Not Secured`.** It is the ordinary state of a home
  network, and red shouted. Red is now kept for real errors, such as a rollback that
  could not be confirmed. The owner tried a burnt orange and a clay orange on the
  taskbar first, then chose the amber and the teal of a terminal status line: #FFC107
  and #00CCCC on a dark ground. On a light ground the amber is the Windows caution color,
  #9D5D00; a yellow darkened enough to show there would turn mustard.
- **`DNS Partly Secured` is the teal lock with an amber "!" badge,** not an amber lock.
  The mark reads as "secured, with a caveat". Its badge and the `DNS Not Secured` lock
  share the amber and differ in shape: a badge on a closed teal lock, and an open
  outlined lock. In the window this mark has two colors, so it needs
  two tinted layers: the lock in `DnsGuardianStateSecuredBrush`, the badge in
  `DnsGuardianStatePartlySecuredBrush`. The evidence line for this state is dashed and
  drawn in the Secured brush; the amber is on the badge only.
- **`No Internet` is a lock, not Wi-Fi arcs.** A Wi-Fi symbol beside Windows' own network
  icon would confuse. It is a closed, solid grey lock with a grey cross badge. Closed, so
  that losing the connection does not look like losing protection: the state means "not
  judged". It has the same shape as the two teal locks, so the badge tells it apart: a
  grey cross, against no badge (`DNS Secured`) and an amber "!" (`DNS Partly Secured`).
  A yellow badge or a "!" was considered for it and not used, because teal and grey look
  alike to people with red-green color blindness.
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
- Teal means secured, and nothing else: alone for `DNS Secured`, with an amber "!" for
  `DNS Partly Secured`. Amber and grey keep their meaning wherever a state
  is shown. All pass on both grounds: the light-theme set is at least 4.7:1 on Mist, the
  dark-theme set at least 6.6:1 on Ink.
- Inside the app, teal appears in the app icon and as the `DNS Secured` color. Actions
  keep the Windows system accent, as the owner's brief requires. Reasons: a teal action
  button would blur what teal means, and a fixed accent would override the color the
  person chose in Windows.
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
| `DnsGuardianStatePartlySecuredBrush` (the badge; the lock uses the Secured brush) | `SystemFillColorCautionBrush` #9D5D00 | Amber #FFC107, the owner's pick on a dark taskbar (the system brush would be #FCE100) | #8A5300 | #F2C14E | `SystemColorWindowTextColorBrush` |
| `DnsGuardianStateNotSecuredBrush` | The same amber as the badge: `SystemFillColorCautionBrush` #9D5D00 (first proposed: `SystemFillColorCriticalBrush` #C42B1C) | The same amber as the badge: #FFC107 (first proposed: #FF99A4) | #B4261A | #FF9E8F | `SystemColorWindowTextColorBrush` |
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
| DNS Partly Secured, the badge (the lock is as DNS Secured) | #9D5D00: 4.73, 5.07 | #FFC107: 10.00, 8.69 |
| DNS Not Secured | #9D5D00: 4.73, 5.07 | #FFC107: 10.00, 8.69 |
| No Internet | #5C5C5C: 6.03, 6.46 | Window #CFCFCF: 10.46, 9.09. Tray #C8C8C8: 9.74, 8.46 |

The window and the tray use the same colors in each theme, except the grey, where the
window keeps a Windows system brush that differs slightly from the fixed tray color. A tray icon is a fixed image and cannot follow the theme, so there
are two sets and the app chooses by the taskbar's theme (see the state mark, above).
Every color is at least 4.5:1 on its own ground.

#### Color blindness

From a simulation of red-green color blindness (deuteranopia and protanopia), not a
test with people:

- Teal stays clearly apart from amber in both themes, and amber from grey.
- Teal looks greyish to people with red-green color blindness, so `DNS Secured` and
  `No Internet` are close in color in both themes. This is the one weak pair, and both
  are closed solid locks: they differ by the grey cross badge. `DNS Partly Secured` and
  `No Internet` differ by the badge too, amber "!" against grey cross.

This is why no state relies on color: each has its own shape and its own words. Contrast themes use the colors the person chose.

### Everything else, mapped to WinUI resources

| Role | Resource |
|---|---|
| Window background | `MicaBackdrop` |
| Card | `CardBackgroundFillColorDefaultBrush`, `CardStrokeColorDefaultBrush`, `OverlayCornerRadius` |
| Text, secondary text | `TextFillColorPrimaryBrush`, `TextFillColorSecondaryBrush` |
| Accent action | `AccentButtonStyle` |
| Other buttons | `DefaultButtonStyle` |
| Links | `HyperlinkButton` |
| Page title | `SubtitleTextBlockStyle` (20/28) |
| Label | `BodyStrongTextBlockStyle` (14/20) |
| Body | `BodyTextBlockStyle` (14/20) |
| Caption | `CaptionTextBlockStyle` (12/16) |
| Control icons | Segoe Fluent Icons, 16 px |

Spacing steps: 4 (label to its sentence), 8 (between buttons), 12 (inside a card),
16 (between blocks), 24 (window padding). Window opens at 460 by 640; smallest size
360 by 480; one scrolling column, buttons wrap.

## 4. Component inventory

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
| Quiet actions | `Verify now`: idle, checking. `Restore previous settings`: only with a snapshot. `Use automatic DNS`: on Home only for No Internet | `DefaultButtonStyle`, `DnsGuardianButtonSpacing` |
| Introduction card | Shown once on first run; closed | Card, close button named "Close this introduction" |
| Result card | Waiting for approval; applied and watching; kept; undone; declined; rollback not verified (error severity) | `InfoBar`. Assertive live region, as `DnsChangeResultText` today. |
| Organization or VPN card | Possible; Likely; absent | Card, link to Details |
| Offer to set provider again | Open; closed | Existing `ReapplyOfferInfoBar`, unchanged |
| Last line | Checked time; latest change or "No changes seen yet" | `CaptionTextBlockStyle` |
| Page links | Change DNS, History, Settings, Details | `HyperlinkButton`, `DnsGuardianPageLinkSpacing` |
| Page header | Title with back button | `SubtitleTextBlockStyle`; back button named "Back to Home" |
| Action card (Change DNS) | Four actions; available, unavailable during a change | `DnsGuardianActionCardStyle` |
| History row | Made by DNS Guardian; from the network; origin unknown | Card row, text selectable |
| Tray menu | State line (default item), `Verify now`, `Exit` | Native menu |
| Notification | Not Secured; Partly Secured; Secured again; provider changed | Title, body, `Open DNS Guardian` |

Layout tokens: `DnsGuardianPagePadding` (24), `DnsGuardianBlockSpacing` (16),
`DnsGuardianCardPadding` (16, 12), `DnsGuardianButtonSpacing` (8),
`DnsGuardianLabelSpacing` (4).

### Accessibility

How the design meets the fixed requirements. Approved by the owner on 2026-12-07. The
mockups do not show focus or 200% text; both are to be checked in the built app.

| Need | Design |
|---|---|
| Keyboard | Tab follows reading order: accent action when shown, `Verify now`, the quiet action, `Explain my DNS`, then the page links. On opening, focus goes to `Verify now`, never to an action that changes DNS, so a stray Enter cannot start a change. Each page has a Back button first; Alt+Left also returns to Home. Access keys: `Use Quad9` U, `Verify now` V, `Restore previous settings` R. The tray menu keeps its `&` keys. |
| Narrator | The state title is a level 1 heading and a polite live region, as `StateInfoBar` is today. The state mark is hidden from Narrator, because the title already says the state. Each evidence row is read as one sentence ("This PC to Quad9, Wi-Fi, encryption required"); the line and its icon are hidden. The sentence under the accent action is its help text, so Narrator reads it with the button. The result card is an assertive live region, as `DnsChangeResultText` is today. The tray tooltip and the notification title carry the state in words. |
| Contrast themes | State brushes become `SystemColorWindowTextColorBrush`; the mark's shape and the words carry the state. The evidence line's style (solid, dashed, dotted) repeats the encryption setting without color. Mica gives way to the solid contrast background on its own. |
| 200% text | All text uses the WinUI text styles, so it scales. One column that scrolls; buttons wrap. When an evidence line no longer fits beside its two labels, the line and icon are dropped and the row is text only; the words already say everything the line does. |
| Minimum window size | 360 by 480 (approved). Nothing is cut off at that size at 100% text; at 200% the page scrolls. |
| Motion | No animation on the state. The progress ring during a change follows the Windows animation setting. |

## 5. Open questions for the owner

1. **The state mark.** The owner chose B's layout and line with A's system colors on
   2026-12-07. In place of the Link mark the owner then considered a shield and a globe
   with a lock, rejected both, and chose a padlock with the letters DNS in it.
   Family as it stands after the owner's check on a real taskbar on 2026-12-07
   (section 3): closed teal lock for Secured, the same lock with an amber "!" badge for
   Partly Secured, open amber lock for Not Secured, closed grey lock with a grey cross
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
7. **Window sizes:** opens at 460 by 640, smallest 360 by 480. Approved by the owner on
   2026-12-07; to be checked at 200% text size.
8. **Who draws the final marks and logo.** Decided 2026-12-07: Claude drafts them, and
   the owner approves them on a real taskbar. The 16 px tray icons need pixel-level
   drawing, in light and dark.
9. **Moving `Keep my DNS settings when DNS Guardian is closed` to Settings.** Approved by
   the owner on 2026-12-07.
10. **The provider line for `DNS Not Secured` and `No Internet`:** "Lookups go to your
    router" and "DNS is not judged without a connection" are new wording. Approved by the
    owner on 2026-12-07. `DNS Not Secured` has other causes, with their own provider line
    (section 3).
11. **`Preview` in the title bar:** decided 2026-12-07: keep until release.

Decided in the interview, for the record: evidence on the first screen in every state; no
flyout; state line in the tray menu replaces `Open DNS Guardian`; `Verify now` in the tray
menu; first run leads with `Use Quad9` after the introduction; no `Use Quad9` on Home when
secured by another provider; History as its own page; Diagnostics renamed Details; own
identity, AppThrive as publisher only; the four tray icons are redrawn; notification has
only `Open DNS Guardian`; the "secured again" notification stays; Store screenshots are
before and after, led by `DNS Not Secured`.
