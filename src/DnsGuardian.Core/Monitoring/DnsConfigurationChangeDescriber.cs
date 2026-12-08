using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>
/// One entry of the History page in parts, so the page can show the settings before and
/// after on lines of their own (owner decision 88).
/// </summary>
/// <param name="ConnectionName">The connection whose settings changed, as Windows names it.</param>
/// <param name="SettingsBefore">The words after "From:".</param>
/// <param name="SettingsAfter">The words after "To:".</param>
public sealed record DnsChangeListEntry(string ConnectionName, string SettingsBefore, string SettingsAfter);

/// <summary>Turns an entry of the change history into plain-language text.</summary>
/// <remarks>
/// Wording rules: the text reports configuration, and says who made a change only as far as
/// DNS Guardian knows. It never names or hints at a program.
/// </remarks>
public static class DnsConfigurationChangeDescriber
{
    /// <summary>Describes what changed, without the time.</summary>
    public static string DescribeChange(DnsConfigurationChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return $"{DescribeWhatChanged(change)} {DescribeAttribution(change.Attribution)}";
    }

    /// <summary>Describes the settings before and after, without saying who made the change.</summary>
    public static string DescribeWhatChanged(DnsConfigurationChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);

        string adapterName = change.NewConfiguration.AdapterDisplayName;
        return change.PreviousConfiguration is null
            ? $"{adapterName}: a connection DNS Guardian had not seen before is using {DescribeConfiguration(change.NewConfiguration)}."
            : $"{adapterName}: DNS changed from {DescribeConfiguration(change.PreviousConfiguration)} to {DescribeConfiguration(change.NewConfiguration)}.";
    }

    /// <summary>
    /// The settings before and after a change, each on its own, for the History page. The
    /// settings are worded as in <see cref="DescribeWhatChanged"/>.
    /// </summary>
    public static DnsChangeListEntry DescribeForList(DnsConfigurationChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return new DnsChangeListEntry(
            change.NewConfiguration.AdapterDisplayName,
            change.PreviousConfiguration is null
                ? "a connection DNS Guardian had not seen before"
                : DescribeConfiguration(change.PreviousConfiguration),
            DescribeConfiguration(change.NewConfiguration));
    }

    /// <summary>
    /// Says what is known about who made a change, for one entry of the History page. The
    /// page says once, under the list, why most origins are unknown, so an entry does not
    /// repeat it.
    /// </summary>
    public static string DescribeAttributionInList(DnsChangeAttribution attribution)
    {
        return attribution == DnsChangeAttribution.Unknown
            ? "What made this change is not known."
            : DescribeAttribution(attribution);
    }

    /// <summary>Says what is known about who made a change.</summary>
    public static string DescribeAttribution(DnsChangeAttribution attribution)
    {
        return attribution switch
        {
            DnsChangeAttribution.DnsGuardian =>
                "Changed by DNS Guardian, at your request.",
            DnsChangeAttribution.NetworkContext =>
                "The network supplied different DNS servers, as happens when you join another network.",
            _ =>
                "What made this change is not known. Windows does not tell apps which program changes DNS settings.",
        };
    }

    private static string DescribeConfiguration(RecordedAdapterDnsConfiguration configuration)
    {
        List<RecordedDnsServer> servers = [.. configuration.Ipv4Servers, .. configuration.Ipv6Servers];
        if (servers.Count == 0)
        {
            return "no DNS servers";
        }

        string serverList = string.Join(", ", servers.Select(DescribeServer));

        // The source is given only when it is the same for every server listed.
        List<DnsServerSource> sources = [];
        if (configuration.Ipv4Servers.Count > 0)
        {
            sources.Add(configuration.Ipv4DnsServerSource);
        }

        if (configuration.Ipv6Servers.Count > 0)
        {
            sources.Add(configuration.Ipv6DnsServerSource);
        }

        string source = sources.Distinct().ToList() switch
        {
            [DnsServerSource.ManuallyConfigured] => ", set manually on this PC",
            [DnsServerSource.AutomaticFromNetwork] => ", provided by the network",
            _ => string.Empty,
        };

        return serverList + source;
    }

    private static string DescribeServer(RecordedDnsServer server)
    {
        string encryption = DnsObservationDescriber.DescribeEncryption(server.EncryptionConfiguration);
        return server.DnsOverHttpsTemplate is null
            ? $"{server.ServerAddress} ({encryption})"
            : $"{server.ServerAddress} ({encryption}, {server.DnsOverHttpsTemplate})";
    }
}
