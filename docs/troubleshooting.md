# Troubleshooting Design

Troubleshooting is state-driven and must not require understanding DNS terminology.

Primary conditions:

- DNS Secured
- DNS Not Secured
- No Internet

Detailed diagnostics should explain Windows connectivity state, active adapter, configured resolver, encryption state, VPN/managed signals, last change transaction, and rollback outcome.

Never advise the user that a problem was fixed unless the relevant state was actually re-observed and verified.

## Captive portal guidance

When Windows reports constrained/local-only connectivity after joining guest Wi-Fi, explain that sign-in or acceptance of network terms may be required. Do not label the condition as a DNS attack. If DNS Guardian is configured with a public resolver and the network cannot complete access, offer an explicit safe option to temporarily return the active adapter to automatic/network-provided DNS.

## Network-change diagnostics

Diagnostics should record non-sensitive state transitions needed to explain behavior: Windows connectivity category, previous and new DNS Guardian primary state, reevaluation reason, and whether a user notification was emitted or suppressed. Do not log DNS queries or browsing domains.

## DNS change history

When DNS settings change, diagnostics should show the previous and current DNS configuration, time, adapter, protection-state impact, whether DNS Guardian initiated the change, and attribution confidence if evidence exists. Prefer `Source unknown` over unsupported causal claims.
