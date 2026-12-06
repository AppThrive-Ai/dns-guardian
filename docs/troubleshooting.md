# Troubleshooting Design

Troubleshooting is state-driven and must not require understanding DNS terminology.

Primary conditions:

- DNS Secured
- DNS Partly Secured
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

## If the Internet stops working after a DNS change

DNS Guardian puts your previous settings back by itself when Windows stops reporting
Internet access after a change. If browsing still does not work, try these in order:

1. In DNS Guardian, open `Change DNS` and choose `Restore previous settings`.
2. If that does not help, choose `Use automatic DNS`. Your connections then take their DNS
   servers from the network, as a new PC does.
3. Without DNS Guardian: Windows Settings > Network & internet > your connection (Wi-Fi or
   Ethernet) > DNS server assignment > Edit > Automatic (DHCP) > Save.
4. Last resort, for administrators, in an elevated terminal (replace `Wi-Fi` with the name
   of your connection):

       netsh interface ip set dns name="Wi-Fi" source=dhcp
       netsh interface ipv6 set dnsservers name="Wi-Fi" source=dhcp

DNS settings applied through DNS Guardian are ordinary Windows settings. Uninstalling the
app does not remove them; use step 2 or 3 first if you want them gone.

## "This build of the helper will refuse to change DNS settings"

Shown by `Check administrator helper`, or as the technical detail of a change that could not
be made. The part of DNS Guardian that changes settings only does so when it was built the
protected way (compiled to native code) and is running from the installed app's folder. The
message says which of the two is missing. The usual cause is a package built on a PC
without the C++ build tools. Install the package built by CI instead.
