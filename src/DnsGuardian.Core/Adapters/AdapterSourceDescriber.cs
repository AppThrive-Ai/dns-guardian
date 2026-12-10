namespace DnsGuardian.Core.Adapters;

/// <summary>
/// What Windows itself reports about where a VPN or virtual network adapter comes from.
/// Every field is null when Windows gave nothing for it.
/// </summary>
/// <remarks>
/// <para>
/// Evidence only (AGENTS.md, "DNS drift and attribution rule"): each field is something a
/// supported Windows mechanism reports about this adapter. Nothing is inferred from what
/// is running, and no product is guessed from an adapter's name.
/// </para>
/// <para>
/// What is supplied today (validated on 2026-12-10 with a WireGuard tunnel, a Tailscale
/// tunnel and Hyper-V adapters): <see cref="DeviceDescription"/> only, which Windows
/// already reports with every adapter. The Windows VPN connection and the driver's
/// provider are described here and covered by tests, and are not read yet: the first
/// could not be validated without a VPN connection set up in Windows Settings, and the
/// second is reported reliably but says "WireGuard LLC" for every product built on
/// WireGuard's drivers, which would read as if the product came from there.
/// </para>
/// </remarks>
/// <param name="WindowsVpnConnectionName">The name of the VPN connection in Windows Settings that the adapter belongs to.</param>
/// <param name="VpnPlugInAppName">The name of the app Windows names as that connection's plug-in.</param>
/// <param name="DeviceDescription">The adapter's device, as Windows describes it.</param>
/// <param name="DriverProvider">The provider of the device's driver, as Windows holds it.</param>
public sealed record AdapterSourceFacts(
    string? WindowsVpnConnectionName,
    string? VpnPlugInAppName,
    string? DeviceDescription,
    string? DriverProvider);

/// <summary>
/// Says where a VPN or virtual network comes from, in the words of the card's
/// <c>From</c> line, from what Windows reports and nothing else.
/// </summary>
public static class AdapterSourceDescriber
{
    /// <summary>What is said when Windows reports nothing that identifies the adapter's source.</summary>
    public const string NotIdentified = "Not identified";

    // Words that say what kind of company a provider is, not who it is.
    private static readonly string[] CompanyFormWords = ["llc", "inc", "ltd", "corp", "corporation", "gmbh", "co", "company", "limited"];

    /// <summary>Describes the source from the facts Windows reported.</summary>
    public static string Describe(AdapterSourceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        if (!string.IsNullOrWhiteSpace(facts.WindowsVpnConnectionName))
        {
            string connection = $"Windows VPN connection \"{facts.WindowsVpnConnectionName.Trim()}\"";
            return string.IsNullOrWhiteSpace(facts.VpnPlugInAppName)
                ? connection
                : $"{connection}, {facts.VpnPlugInAppName.Trim()}";
        }

        if (!string.IsNullOrWhiteSpace(facts.DeviceDescription))
        {
            string description = facts.DeviceDescription.Trim();
            return DoesProviderAddSomething(description, facts.DriverProvider)
                ? $"{description}, from {facts.DriverProvider!.Trim()}"
                : description;
        }

        return NotIdentified;
    }

    /// <summary>Describes the source of an adapter from what was observed of it.</summary>
    public static string Describe(DnsConfiguration.NetworkAdapterDnsConfiguration adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        return Describe(new AdapterSourceFacts(
            WindowsVpnConnectionName: null,
            VpnPlugInAppName: null,
            adapter.AdapterDescription,
            DriverProvider: null));
    }

    /// <summary>
    /// The provider is named only when none of the words that identify it is already in
    /// the description: "WireGuard Tunnel" needs no "from WireGuard LLC".
    /// </summary>
    private static bool DoesProviderAddSomething(string description, string? driverProvider)
    {
        if (string.IsNullOrWhiteSpace(driverProvider))
        {
            return false;
        }

        List<string> identifyingWords = driverProvider
            .Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !CompanyFormWords.Contains(word, StringComparer.OrdinalIgnoreCase))
            .ToList();

        return identifyingWords.Count > 0
            && !identifyingWords.Any(word => description.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
