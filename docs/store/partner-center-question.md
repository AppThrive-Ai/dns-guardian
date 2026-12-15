# Question for Microsoft Partner Center support (draft)

A draft for the owner to send. Written 2026-12-11; revised 2026-12-12 (one action, not two).

---

**Subject:** Is user-initiated, per-action elevation acceptable in an MSIX app for the Microsoft Store?

We are preparing a desktop app, packaged as MSIX, for the Microsoft Store, and want to
confirm one point before submitting.

**The app.** DNS Guardian shows which DNS service answers the PC's lookups and whether
Windows is set to encrypt them. Everything it shows works without administrator rights.

**What we ask about.** One optional action needs administrator rights, because Windows
reserves it for administrators: changing a network connection's DNS servers, with
`SetInterfaceDnsSettings`, when the person chooses a button such as "Use Quad9".

For it, the app starts a small helper program from its own package with the `runas`
verb, so Windows shows the standard elevation prompt at that moment. The helper performs
the one fixed operation and exits.

**How the package is built.**

- The manifest declares `runFullTrust` and nothing else. It does not declare
  `allowElevation`, `packagedServices` or `localSystemServices`.
- Neither executable's manifest requests elevation (`asInvoker`, or no entry).
- Nothing elevates at launch, at sign-in, on a schedule or in the background. There is no
  service and no driver.
- If the person declines the prompt, the app keeps working and says that nothing was changed.

**Our questions.**

1. Your guidance for preparing a desktop app for packaging says that apps which require
   elevation for any part of their functionality will not be accepted into the Store. Does
   that apply to an app whose core functions run unelevated and which shows a standard
   elevation prompt only when the person chooses an optional action?
2. If it does not apply: is `runFullTrust` alone the right declaration for this pattern,
   or do you expect `allowElevation`? Our understanding is that `allowElevation` is for
   apps that elevate automatically, which this one never does.
3. Is there anything about changing a Windows setting (DNS servers), after explicit
   consent and with a documented function, that certification would object to under
   policies 10.2.7 and 10.2.8?

We can send the package, the list of every privileged operation with its reason, and exact
tester steps.
