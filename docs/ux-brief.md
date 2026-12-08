# UX brief and visual system

Status: approved by the owner on 2026-12-07 for implementation. Implemented so far: the
four tray icons (`build/New-StateIcons.ps1`). Everything else is still to be built.
This work changes presentation and flow only. It adds no feature, no network contact, no
telemetry, and no change to when DNS is modified.

Mockups: https://claude.ai/artifact/B5KYjAEGRvyUGfvCYEaZBi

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
| State colors | A: Windows system status colors, aliased as `DnsGuardianState*Brush` |
| State mark | A padlock with the letters DNS, drawn by us. Letters are left out below 32 px |

| State | State mark | Icon on the line |
|---|---|---|
| DNS Secured | Closed lock, solid body | The same, without letters |
| DNS Partly Secured | Closed lock, solid body, with a "!" in a round badge | The same, without letters |
| DNS Not Secured | Open lock, empty body | Eye: `View` glyph (U+E890) of Segoe Fluent Icons |
| No Internet | Wi-Fi arcs with a cross in a round badge | The same |

Approved by the owner on 2026-12-07, after the first drawings. The badges follow Windows
Security: "!" means it works but needs a look, a cross means it does not work. The "!"
badge replaces a half-filled lock, which nothing else uses and which was the hardest
pair to tell from the solid lock at 16 px. The cross replaces a slash, which wiped out
the Wi-Fi arcs at 16 px. The letters DNS with a slash were tried for No Internet and
not used: unreadable at 16 px, and they say "DNS is broken" rather than "not judged".

The drawings are made by `build/New-StateIcons.ps1`, which writes the four `State*.ico`
files at 16, 20, 24, 32 and 48 px and, with `-PreviewPath`, a sheet of every size on a
light and a dark taskbar. Below 32 px the "!" badge sits lower right, keeping the
shackle whole; from 32 px up it sits on the shackle's shoulder, keeping the letters
whole.

Known risks: the Wi-Fi arcs are shown on Ethernet too. The eye means "can be seen", and
in password fields it means "show", so the words beside it stay "not encrypted". The
icons are still to be checked on a real taskbar at 100% and 150% scaling. A five-second
test with three to five people, naming what each 16 px icon means, would show which one
still needs work.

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
| `DnsGuardianStateSecuredBrush` | `SystemFillColorSuccessBrush` #0F7B0F | #6CCB5F | #0E6B5C | #5FD4B8 | `SystemColorWindowTextColorBrush` |
| `DnsGuardianStatePartlySecuredBrush` | `SystemFillColorCautionBrush` #9D5D00 | #FCE100 | #8A5300 | #F2C14E | `SystemColorWindowTextColorBrush` |
| `DnsGuardianStateNotSecuredBrush` | `SystemFillColorCriticalBrush` #C42B1C | #FF99A4 | #B4261A | #FF9E8F | `SystemColorWindowTextColorBrush` |
| `DnsGuardianStateNoInternetBrush` | `TextFillColorSecondaryBrush` | same | #566070 | #A9B1BD | `SystemColorWindowTextColorBrush` |

In direction A the four tokens are aliases of the system brushes. In a contrast theme the
state is carried by the mark's shape and by the words. The B values are proposals and have
not been measured in the running app.

#### Contrast, WCAG 2.2 AA

State words need 4.5:1 against what is behind them; marks and tray icons are graphics
and need 3:1. Every chosen color passes. Ratios are computed from the hex values, not
measured in the running app.

| State | Window, light (on #F3F3F3 and card #FBFBFB) | Window, dark (on #202020 and card #2B2B2B) | Tray icon (on light #F3F3F3 and dark #202020 taskbar) |
|---|---|---|---|
| DNS Secured | #0F7B0F: 4.90, 5.26 | #6CCB5F: 8.03, 6.98 | #148A14: 4.05, 3.63 |
| DNS Partly Secured | #9D5D00: 4.73, 5.07 | #FCE100: 12.34, 10.73 | #B87400: 3.42, 4.30 |
| DNS Not Secured | #C42B1C: 5.10, 5.47 | #FF99A4: 8.03, 6.97 | #D13438: 4.44, 3.30 |
| No Internet | #5C5C5C: 6.03, 6.46 | #CFCFCF: 10.46, 9.09 | #767676: 4.09, 3.59 |

A tray icon is a fixed image and cannot follow the theme, so one set serves both
taskbars, in mid tones. The lowest ratios are red on a dark taskbar and amber on a light
one. To clear 4.5:1 there too, the app would need a light and a dark set and to choose by
taskbar theme. Decided by the owner on 2026-12-07: one set for now. Contrast themes use the colors the person chose.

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
   Family, approved 2026-12-07 after the first drawings (section 3): closed lock for
   Secured, closed lock with a "!" badge for Partly Secured, open lock for Not Secured,
   Wi-Fi arcs with a cross badge for No Internet. The letters are left out below 32 px,
   so the 16 px tray icon is the lock alone. The evidence line carries the same icons,
   except an eye ("not private") for Not Secured: the Fluent `View` glyph (U+E890),
   shown with a `FontIcon`, so it needs no asset and no license notice. The locks and
   the Wi-Fi arcs are drawn by us. Still to do: check them on a real taskbar.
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
