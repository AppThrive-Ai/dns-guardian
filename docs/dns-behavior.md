# DNS Behavior

## Three user-facing states

### DNS Secured
Native Windows state reports normal Internet access and DNS Guardian verifies the selected DNS security policy.

### DNS Not Secured
Native Windows state reports normal Internet access, but DNS configuration/encryption does not satisfy policy or cannot be verified sufficiently.

### No Internet
Windows does not report normal Internet access. Detailed diagnostics may distinguish disconnected, local-only, or constrained connectivity.

## Important separation

Internet connectivity, DNS functionality, and DNS security are different concepts.

DNS Guardian lets Windows own connectivity detection. DNS Guardian owns interpretation of DNS configuration and policy verification.

## Provider switching

A provider switch is transactional: baseline, snapshot, apply, observe, verify, commit or rollback.

## Automatic behavior

Observe automatically. Do not automatically rewrite DNS merely because state drift or a network change is detected.

## Captive portals and guest Wi-Fi

Treat Windows constrained/local-only connectivity as `No Internet` in the primary UI. Windows owns captive-portal detection and presentation. DNS Guardian must not continuously enforce a public DNS resolver while the network is constrained.

Some guest-network designs may depend on network-provided DNS behavior during access/authentication. DNS Guardian therefore provides a safe path back to automatic/network DNS when needed. Once Windows reports normal Internet access, a network-change event triggers a debounced DNS-security reevaluation. If DNS is no longer secure, notify once and require explicit user action to reapply the secure profile.

## State-change announcements

Network changes trigger a fresh DNS-security evaluation after debouncing. If protection remains unchanged, update silently. If the effective state changes materially, announce the change without creating a notification storm. In particular, loss of secure DNS while Internet remains available should be surfaced; ordinary loss of Internet should not be misrepresented as a DNS security incident.

## DNS configuration drift

A change from the last observed DNS configuration triggers comparison and protection reevaluation. If Internet remains available but the new state no longer meets the selected secure-DNS policy, transition to `DNS Not Secured` and notify once. Do not automatically restore the previous secure resolver solely because drift occurred.

Where attribution cannot be proven, display `Source unknown` rather than guessing.
