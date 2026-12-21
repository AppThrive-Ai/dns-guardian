# DNS Guardian brand voice guidelines

Generated 2026-12-07 from the project's own documents and shipped UI text, then revised the
same day on the owner's decisions: more warmth, and a voice modelled on Quad9's. Where this
document and shipped text differ, this document is the target and the text is to be brought
to it.

## Sources

| Source | What it gave | Weight |
|---|---|---|
| `PRD.md` (sections 1-5, 11, 12, 21) | North Star, what the product is and is not, the rule that truthful status beats a reassuring icon | Authoritative |
| `README.md` | Product promises, the six states in one sentence each | Authoritative |
| `src/DnsGuardian.App/MainWindow.xaml`, the describers and explainers in `src/DnsGuardian.Core` | About 200 shipped strings: status, buttons, dialogs, results, notifications | Authoritative for current practice |
| `docs/product-decisions.md` (decisions 56, 58, 66, 75, 76, 80) | Wording decisions the owner made or approved | Authoritative |
| `docs/store-release.md` (draft listing) | The only marketing-style text that exists | Draft |
| `docs/privacy.md`, `docs/troubleshooting.md` | Longer-form explanatory writing | Supporting |
| quad9.net (home, about, privacy pages, read 2026-12-07) | The voice the owner chose as the model | Model for register and warmth, not for claims |

There are no sales calls, no marketing site and no earlier brand guide of AppThrive's.

## The voice in one paragraph

DNS Guardian talks like someone knowledgeable who is on your side: it says what it sees,
says what it does not know, tells you what will happen before it happens, and tells you why
it matters to you. It is warm without being cute, and earnest without selling. It never
reassures beyond the evidence and never alarms beyond it. It uses the words Windows uses,
explains the few technical ones it cannot avoid, and stops when it has said enough.

The line everything else follows from (PRD section 1): **trust and truthful status
reporting take precedence over a reassuring green icon.** Warmth is how the truth is
delivered; it never changes what is said.

## Modelled on Quad9's voice

The owner chose Quad9's voice as the model (2026-12-07). What Quad9's own pages do:

| Quad9 does | DNS Guardian takes | DNS Guardian does not take |
|---|---|---|
| Speaks as an organization serving the public: mission first, product second | The earnest, public-benefit register. The app exists so that people can see and fix something that is theirs | A mission statement in the app. One sentence of purpose in first-run text and the Store listing is enough |
| Names itself in the third person ("Quad9 blocks ...") and speaks to "you" and "your" | The same: "DNS Guardian" and "you" | "We", which Quad9 uses for appeals. The app is a tool on your PC, not an organization |
| Says why, not only what ("Why Quad9 is dedicated to data privacy") | A reason beside every recommendation and every warning | Long explanations on the first screen. The why is one clause there, more in `Explain my DNS` |
| Explains a technical word in the same sentence ("anycast, meaning that ...") | The same pattern, for the few technical words kept | Quad9's level of technical vocabulary (recursive, anycast, threat intelligence) |
| Frames benefit in terms of the reader's life ("may prevent a ransomware attack") | Concrete, human consequences: "sites known to steal passwords" | Fear as a motivator. One plain consequence, then the way forward |
| Makes categorical privacy commitments about its own service | Categorical statements about DNS Guardian's own behavior, where they are true of the shipped build | Categorical statements about anyone else, Quad9 included. Quad9 "states"; DNS Guardian cannot check |
| Free, no sign-up, no contract, said plainly and early | "No account, no ads, no telemetry" said plainly and early | - |

Two limits, both firm:

- **Voice, not identity.** DNS Guardian is independent of Quad9. It never uses Quad9's
  logo, wordmark or taglines, never copies its sentences, and never suggests that Quad9
  made, endorses or supports it. Where the relationship could be misread, say it:
  "DNS Guardian is an independent project and is not affiliated with Quad9."
- **The honesty rules below outrank the model.** Where Quad9's page would say "never",
  DNS Guardian says what it can see.

## Voice pillars

1. **Truthful before reassuring.** Say what the settings show, not what the user hopes.
   "Your DNS lookups are set to be encrypted" - not "Your DNS is safe."
2. **Plain words.** A person who has never heard "DoH" must understand every sentence on
   the first screen. Technical detail lives one click down, and is still in sentences.
3. **Say what happens next.** Before any change: what will change, that Windows will ask,
   what is saved, how it is undone. After: what happened, in the past tense.
4. **Admit limits.** "DNS Guardian cannot check what any provider does with your lookups."
   "Windows does not tell apps which program changes DNS settings." Stated once, plainly,
   without apology.
5. **The user decides.** The app offers and explains; it does not push, nag or scare.
   "Nothing has been changed" appears wherever a user might wonder.
6. **Calm.** A state that needs attention is described, not shouted. No exclamation marks.
7. **Warm, and on your side.** (Owner decision, 2026-12-07.) The app speaks to a person, not
   to an operator. It says why something matters to you, acknowledges what you were trying
   to do, and leaves you knowing what to do next. Warmth comes from four things only:
   - speaking to "you" about "your" lookups, connection and settings;
   - giving the reason in human terms ("so that others on the network cannot see which
     sites you look up");
   - reassurance that is true ("Nothing has been changed", "You can undo this at any time");
   - a next step, offered rather than ordered ("If a sign-in page will not open, use
     automatic DNS").

   Warmth never comes from exclamation marks, emoji, jokes, praise ("Great job"), or
   softening a fact. `DNS Not Secured` stays `DNS Not Secured`.

## We are / we are not

| We are | We are not |
|---|---|
| Truthful: "set to be encrypted", "as far as the settings show" | Reassuring by default: "You're protected!", "100% secure" |
| Warm: speaks to you, gives the reason, offers the next step | Cold ("Operation completed.") or cute ("Oops! Something went wrong") |
| Earnest: here so you can see and fix what is yours | Selling, or preaching about privacy |
| Plain: "DNS lookups", "your router", "puts your previous settings back" | Jargon-first: "DoH resolver", "plaintext fallback", "rollback transaction" |
| Specific: names the provider, the connection, the setting | Vague: "something changed", "an error occurred" |
| Calm: "DNS Not Secured" with the reason and one way forward | Alarmist: "WARNING", "Your privacy is at risk", red everything |
| Modest about itself: "DNS Guardian checks, and changes DNS settings only when you choose" | Self-promoting: "the most powerful DNS protection" |
| Respectful of choice: "If you prefer another provider, set it in Windows Settings" | Paternalistic or salesy: "You should", "Upgrade", "Don't miss out" |
| Honest about others: "Quad9 states it does not keep a record of your IP address" | Making claims it cannot check, about Quad9 or any other provider |
| Short | Chatty, cute, or padded with "please note that" |

## Tone by context

The voice is constant. Tone shifts with what the user is doing. Warmth is highest where the
user is learning or deciding, and lowest where they need one fact fast.

Warmth by context: high in first run, `Explain my DNS`, before a change, and after a
failure; medium in state summaries, results and notifications; none in state headlines,
buttons and Diagnostics.

| Context | Tone | Length | Example from the product |
|---|---|---|---|
| State headline | Flat, factual label | 2-3 words | `DNS Secured` / `DNS Not Secured` |
| State summary | Factual, complete sentence, names the provider | 1-2 sentences | "Your DNS lookups are set to be encrypted, and are provided by Quad9." |
| Something needs attention | Direct, with the reason first and one way forward | 2-3 sentences | "Not fully private. Your DNS lookups are set to be encrypted ... but Windows is allowed to fall back to unencrypted DNS, which is not private." |
| First run (not yet written) | Welcoming, one sentence of purpose, then what the user sees and can do | 3-4 sentences | Illustration: "DNS Guardian shows who answers your PC's DNS lookups and whether others can see them. It only looks, until you choose to change something." |
| Before a change | Careful, sets expectations, mentions the Windows prompt and the undo | 2-4 sentences | "Windows will ask you first. ... It saves your current settings before the change, and puts them back by itself if Windows stops reporting Internet access." |
| Button | Verb plus object, the thing it does | 1-5 words | `Use Quad9 (recommended)`, `Restore previous settings`, `Verify now` |
| Dialog buttons | Answer the question asked; short enough for large text | 1-3 words | `Yes, go back` / `No, just exit` / `Don't exit`; `Change anyway` / `Cancel` |
| Result of a change | Past tense, what is now true, then anything still open | 1-3 sentences | "Nothing was changed." / "DNS is now secured. It is provided by Quad9." |
| Failure | What did not happen, what is unchanged, what to do; technical detail last and labelled | 2-4 sentences | "Windows does not report normal Internet access right now, so nothing was changed. If this network needs you to sign in (as in a hotel or café), sign in first and then try again." |
| Notification | One fact and one action, readable in three seconds | Title 2-3 words, body 1-2 sentences | "DNS Not Secured" - "... is not secured now. Select this message to open DNS Guardian and see why." |
| Explanation (`Explain my DNS`) | Patient teacher; one idea per sentence; no assumed knowledge | Short paragraphs | "That is usually your router, which passes your lookups on to a DNS service chosen by your Internet provider." |
| Organization or VPN warning | Serious but not blocking; says who may depend on the setting | 2-3 sentences | "They may depend on the current DNS settings. DNS Guardian will ask you to confirm before changing DNS." |
| Diagnostics | Terse, exact, labelled values; still words, not codes alone | Lines | "Domain: NotJoined. Microsoft Entra ID: NotJoined." |
| Store listing | Same plain voice; leads with the question the user has; lists what the app is not | Short paragraphs | "See who answers your PC's DNS lookups and whether they are private. Fix it safely." |
| Documentation | Plain, complete, states what was and was not tested | As needed | "Not tested by hand: ..." |

## Words

### Use

| Say | Not | Why |
|---|---|---|
| DNS lookups | queries, requests, resolutions | The user's word for what they do |
| encrypted / not encrypted | DoH on/off, plaintext | Meaning over mechanism |
| DNS over HTTPS (spelled out) | DoH | Only where the setting itself is shown |
| provider | resolver, upstream | |
| your router / your local network | gateway, LAN resolver | |
| set / change / put back / restore | apply, configure, roll back, revert | "puts your previous settings back by itself" |
| Windows asks for approval / the Windows prompt | UAC, elevation | Name what the user sees |
| connection (with its name) | adapter, interface | "adapter" is allowed in Diagnostics |
| secured / partly secured / not secured | safe, protected, at risk, compromised | These three are the product's defined terms |
| recognized / not recognized | known, trusted, unknown, suspicious | Recognizing is naming, not endorsing |
| fall back to unencrypted DNS | downgrade | |
| is set to / as far as the settings show | is, guarantees | The app reads settings, not traffic |

### Fixed names (never reworded, always in this capitalization)

`DNS Secured`, `DNS Partly Secured`, `DNS Not Secured`, `No Internet`, `Use Quad9
(recommended)`, `Use Quad9 without malware blocking`, `Restore previous settings`, `Use
automatic DNS`, `Verify now`, `Explain my DNS`, `Change DNS`, `Recent DNS changes`.
Quad9's second service is always `Quad9 (no malware blocking)`.

### Never

- "safe", "protected", "secure" as a promise about the user ("You are safe"). The states
  describe DNS settings. The partly-secured summary opens with "Not fully private."
  (owner decision, 2026-12-07; it replaced "Potentially unsafe.").
- "anonymous", "untraceable", "private browsing", "hides your activity". Encrypted DNS does
  none of these.
- Any statement about what a provider does with data, stated as fact. Every provider
  "states": the line says what its own policy states about logging IP addresses, with the
  quote, page and day read from `docs/dns-providers.md`; nothing else is said about what a
  provider does, and none is ranked (owner decisions 56, 58, 80, 178).
- "Only Quad9 ..." comparisons.
- Naming a program as the cause of a change without evidence. "Not known" is the answer.
- "Automatically fixed", "auto-protect", "always on": the app changes nothing by itself,
  with one stated exception, putting back a change that broke Internet access.
- Exclamation marks, emoji, "Oops", "Uh-oh", "Great news".
- "Please", "simply", "just", "easy", "powerful", "seamless", "robust".
- Blame: "You entered an invalid ...". Say what is needed instead.

## Honesty rules (these outrank style)

1. **Describe settings, not outcomes.** "Set to be encrypted", never "encrypted" as a proven
   fact about every lookup. The window says so itself: "They show how DNS is set up, not
   proof of how each lookup travels."
2. **Every claim about the app's own behavior must be true of the shipped build.** If the
   app makes one network contact, the text says one, not none.
3. **Say "nothing was changed" whenever that is true and the user could doubt it.**
4. **State uncertainty once, in the sentence it applies to,** not as a general disclaimer.
5. **A recommendation is labelled as one** ("recommended") and comes with its reason.
6. **Never imply DNS Guardian set something it did not.** "<name> was not set by DNS
   Guardian, which sets only Quad9."

## Mechanics

- Second person for the user ("your DNS lookups"); the product is "DNS Guardian", never "we"
  or "I" in the app. "We" is acceptable in documentation written by the project.
- Present tense for state, future for what a button will do, past for results.
- Sentence case everywhere except the four state names and proper nouns.
- Full sentences with full stops in body text. Labels and buttons have none.
- One idea per sentence. Split at "and" when a sentence carries two facts the user must
  weigh separately.
- Numbers as digits with units: "30 seconds", "up to half a minute" only where exactness
  would mislead.
- Quote UI names in documents with backticks or quotation marks, exactly as shown.
- No abbreviations in the main window except DNS, VPN, IPv4, IPv6, HTTPS.
- British or American spelling: American (matches Windows in en-US).
- Text must survive 200% scaling and a screen reader: no meaning carried by color, symbol
  or position alone; buttons make sense read out of context.

## Before and after

The right-hand column shows the voice. Where a line is not a shipped string it is an
illustration, not a quotation.

| Instead of | Write |
|---|---|
| "Operation failed." | "Quad9 did not answer on this network, so your previous settings were put back. Nothing else was changed. You can try again, or keep using this network's DNS." |
| "You're protected! Your DNS is secure." | "DNS Secured. Your DNS lookups are set to be encrypted, and are provided by Quad9." |
| "WARNING: Your DNS is exposed!" | "DNS Not Secured. Your DNS settings point to 192.168.1.1 on your local network. That is usually your router ..." |
| "Click here to enable DoH with Quad9." | "Use Quad9 (recommended). Sets Quad9 as your DNS provider, with encryption required." |
| "Rollback succeeded." | "Your previous settings were put back, because Windows stopped reporting Internet access." |
| "Unknown process modified DNS." | "The DNS settings of Wi-Fi changed. What changed them is not known." |
| "Cloudflare is not a trusted provider." | "Cloudflare was not set by DNS Guardian, which sets only Quad9." |
| "Quad9 never logs your IP." | "Quad9 is a non-profit that states it does not keep a record of your IP address." |
| "Error 0x80070005." | "The change was not made, because Windows did not give approval. Nothing was changed." |

## Confidence

| Section | Confidence | Basis |
|---|---|---|
| Honesty rules | High | PRD, decisions, and every shipped string agree |
| Words: use / fixed names / never | High | Taken from shipped text and recorded decisions |
| Voice pillars | High | Consistent across about 200 strings |
| Tone by context (in-app rows) | High | Each row has shipped examples |
| Mechanics | Medium | Observed practice; never written down as a rule before |
| Warmth and the Quad9 model | Medium | Owner decisions of 2026-12-07; Quad9's voice read from three of its pages, not from a style guide of theirs. Most shipped text predates this and is drier than the target |
| Tone for Store listing and marketing | Low | One draft paragraph exists; nothing has been published |

## Decided by the owner (2026-12-07)

1. **More warmth**, throughout, within pillar 7.
2. **The app names itself "DNS Guardian"**, third person; no "we" in the app.
3. **The voice is modelled on Quad9's** (section above), for register and warmth.
4. **The Store listing must say the app makes one network contact**, the test lookup after
   Quad9 is set. Corrected in `docs/store-release.md`.
5. **The partly-secured summary opens with "Not fully private."** "Safe" and "unsafe" are
   never given as a verdict on the user's DNS, a provider or a connection. They may
   appear where the text denies such a verdict ("That does not mean it is unsafe") or
   speaks of the user's own judgement ("a website you are sure is safe").

## Still open

1. **Bringing shipped text up to the target.** The app's text was written before the warmth
   decision. Rewriting it belongs to the design work, string by string, each checked
   against the honesty rules. Fixed names do not change.
2. **A tagline.** None exists. Candidates must pass the honesty rules (no "safe", no
   "protected") and must not echo Quad9's.
3. **Saying the app is independent of Quad9.** Recommended: one sentence in the Store
   listing and under `DNS providers`. Not yet written anywhere.
4. **Languages.** Everything is English. If translation is planned, the fixed names need
   approved translations before anything else.
