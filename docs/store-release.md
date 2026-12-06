# Microsoft Store Release Requirements

Microsoft Store distribution is a first-class goal.

Milestone 0 must validate:

- WinUI 3 + .NET 11 build;
- MSIX packaging;
- tray-oriented lifecycle;
- startup behavior;
- read-only native connectivity/DNS access;
- elevated helper architecture;
- install/update/uninstall behavior;
- capability declarations;
- restoration behavior;
- Store policy compatibility.

Declare only capabilities that are actually required by the implemented architecture.

## Milestone 0 findings

Validated: WinUI 3 + .NET 11 build, MSIX packaging, tray-oriented lifecycle, opt-in startup
task, unelevated connectivity and DNS reads, install and uninstall.

Capabilities declared: `runFullTrust` only. `allowElevation` is not declared because nothing
auto-elevates; the helper is started on demand with the `runas` verb.

Open items for Store submission:

1. **Elevation.** Microsoft guidance says Store apps that require elevation for any part of
   their functionality are not accepted, while Windows Terminal uses the same on-demand
   pattern from the Store. This must be clarified with Microsoft before submission. Options
   and a recommendation are in `docs/feasibility-report.md`.
2. **Uninstall.** MSIX cannot run code at uninstall, so applied DNS settings persist. The app
   must say so when a profile is applied and keep restoration prominent (Store policy 10.2.7).
3. **Supported methods.** Store policy 10.2.8 requires documented APIs and user consent for
   changing Windows settings. The design uses `SetInterfaceDnsSettings` after an explicit
   user action.
4. **Signing.** Sign our own executables before packing, not only the package.
