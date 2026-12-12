using System.Net.NetworkInformation;

namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>
/// Reads the suffixes Windows appends to a name that did not resolve: the PC's own
/// domain and the suffix of each connection. Read-only; needs no elevation.
/// </summary>
public static class WindowsDnsSearchSuffixes
{
    /// <summary>The suffixes, without duplicates. Empty when none is set or they cannot be read.</summary>
    public static IReadOnlyList<string> Read()
    {
        try
        {
            IEnumerable<string> connectionSuffixes = NetworkInterface.GetAllNetworkInterfaces()
                .Where(networkInterface => networkInterface.OperationalStatus == OperationalStatus.Up)
                .Select(networkInterface => networkInterface.GetIPProperties().DnsSuffix);
            return connectionSuffixes
                .Append(IPGlobalProperties.GetIPGlobalProperties().DomainName)
                .Where(suffix => !string.IsNullOrWhiteSpace(suffix))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
