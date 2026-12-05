# Privacy Requirements

DNS Guardian is local-first and privacy-preserving by architecture.

V1 must have:

- no account;
- no advertising;
- no application telemetry by default;
- no DNS query collection;
- no browsing-history collection;
- no domain logging;
- no third-party analytics SDK;
- no AppThrive cloud dependency for normal operation;
- no AppThrive connectivity endpoint.

Connectivity status is obtained from native Windows connectivity facilities rather than replicated through a project-run probe service.

Diagnostic logs may contain application/configuration events required for troubleshooting but must not contain a user's DNS query history.

## DNS configuration history

DNS Guardian may keep a bounded local history of DNS configuration changes for transparency and troubleshooting. This history contains configuration metadata such as adapter identity, resolver addresses, encryption state, timestamp, reevaluation trigger, and attribution confidence when available.

It must not contain DNS queries, domains visited, URLs, or browsing history. Configuration history remains local unless a future explicit export action is designed.
