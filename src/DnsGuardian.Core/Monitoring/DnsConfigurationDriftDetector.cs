using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>The outcome of comparing one observation with what was seen before.</summary>
/// <param name="LastObservedAdapters">The adapters as last seen, to compare the next observation with.</param>
/// <param name="Changes">The changes found, one per adapter whose DNS configuration differs.</param>
/// <param name="HasMovedToAnotherWifiNetwork">
/// True when a Wi-Fi adapter is on a different network than when last seen. Its different
/// reading is then no change: no entry is made for it, and the state it leads to is not
/// compared with the one on the network before.
/// </param>
public sealed record DriftDetectionResult(
    IReadOnlyList<RecordedAdapterDnsConfiguration> LastObservedAdapters,
    IReadOnlyList<DnsConfigurationChangeEvent> Changes,
    bool HasMovedToAnotherWifiNetwork = false);

/// <summary>
/// Finds DNS configuration drift: adapters whose DNS servers or encryption settings differ
/// from what DNS Guardian last saw (PRD section 14B).
/// </summary>
/// <remarks>
/// This only compares and reports. Finding a change never causes one: drift detection does
/// not authorize a repair (AGENTS.md, "DNS drift and attribution rule").
/// </remarks>
public static class DnsConfigurationDriftDetector
{
    /// <summary>The most adapters remembered. Those seen least recently are forgotten first.</summary>
    public const int MaximumRememberedAdapterCount = 32;

    /// <summary>Compares an observation with the adapters as last seen.</summary>
    /// <param name="lastObservedAdapters">The adapters as last seen.</param>
    /// <param name="hasObservedBefore">
    /// False for the very first observation DNS Guardian ever makes on this PC. Nothing is
    /// then reported, because there is nothing to compare with.
    /// </param>
    /// <param name="observation">What Windows reports now.</param>
    /// <param name="wasChangeMadeByDnsGuardian">
    /// True only for the observation made at the end of a change DNS Guardian itself made
    /// at the user's request.
    /// </param>
    public static DriftDetectionResult FindChanges(
        IReadOnlyList<RecordedAdapterDnsConfiguration> lastObservedAdapters,
        bool hasObservedBefore,
        DnsObservation observation,
        bool wasChangeMadeByDnsGuardian)
    {
        ArgumentNullException.ThrowIfNull(lastObservedAdapters);
        ArgumentNullException.ThrowIfNull(observation);

        List<RecordedAdapterDnsConfiguration> rememberedAdapters = [.. lastObservedAdapters];
        List<DnsConfigurationChangeEvent> changes = [];
        bool hasMovedToAnotherWifiNetwork = false;

        foreach (ObservedNetworkAdapter observedAdapter in observation.Adapters)
        {
            // An adapter that is not connected reports no usable DNS configuration. What it
            // had when last connected is kept, so that reconnecting with the same settings
            // is not a change, and reconnecting with different ones is.
            if (!observedAdapter.Configuration.IsOperational || observedAdapter.Assessment.Category == AdapterCategory.Loopback)
            {
                continue;
            }

            RecordedAdapterDnsConfiguration newConfiguration = RecordedAdapterDnsConfiguration.FromObservedAdapter(observedAdapter);
            RecordedAdapterDnsConfiguration? previousConfiguration =
                rememberedAdapters.FirstOrDefault(adapter => adapter.AdapterId == newConfiguration.AdapterId);

            bool isNewAdapterWithDns = previousConfiguration is null && hasObservedBefore && newConfiguration.HasDnsServers;
            bool hasMovedToAnotherNetwork = previousConfiguration is not null && newConfiguration.IsOnAnotherNetworkThan(previousConfiguration);
            hasMovedToAnotherWifiNetwork |= hasMovedToAnotherNetwork;
            bool isChangedAdapter = previousConfiguration is not null
                && !hasMovedToAnotherNetwork
                && !previousConfiguration.HasSameDnsConfigurationAs(newConfiguration);
            if (isNewAdapterWithDns || isChangedAdapter)
            {
                changes.Add(new DnsConfigurationChangeEvent(
                    observation.ObservedAtUtc,
                    previousConfiguration,
                    newConfiguration,
                    observation.Trigger,
                    Attribute(observedAdapter, previousConfiguration, newConfiguration, wasChangeMadeByDnsGuardian)));
            }

            // The adapter moves to the end of the list: the front holds those seen longest ago.
            if (previousConfiguration is not null)
            {
                rememberedAdapters.Remove(previousConfiguration);
            }

            rememberedAdapters.Add(newConfiguration);
        }

        if (rememberedAdapters.Count > MaximumRememberedAdapterCount)
        {
            rememberedAdapters.RemoveRange(0, rememberedAdapters.Count - MaximumRememberedAdapterCount);
        }

        return new DriftDetectionResult(rememberedAdapters, changes, hasMovedToAnotherWifiNetwork);
    }

    /// <summary>
    /// Says who changed the settings only as far as the evidence goes. Nothing here looks at
    /// which programs are running: a program that was running is not thereby the one that
    /// made a change.
    /// </summary>
    private static DnsChangeAttribution Attribute(
        ObservedNetworkAdapter observedAdapter,
        RecordedAdapterDnsConfiguration? previousConfiguration,
        RecordedAdapterDnsConfiguration newConfiguration,
        bool wasChangeMadeByDnsGuardian)
    {
        // DNS Guardian changes only the user's Wi-Fi and Ethernet connections, so its own
        // change explains a difference on those and on nothing else.
        if (wasChangeMadeByDnsGuardian && observedAdapter.Assessment.IsManagementCandidate)
        {
            return DnsChangeAttribution.DnsGuardian;
        }

        bool isIpv4ExplainedByNetwork = IsFamilyUnchangedOrSuppliedByNetwork(
            previousConfiguration?.Ipv4Servers ?? [],
            newConfiguration.Ipv4Servers,
            previousConfiguration?.Ipv4DnsServerSource ?? newConfiguration.Ipv4DnsServerSource,
            newConfiguration.Ipv4DnsServerSource);
        bool isIpv6ExplainedByNetwork = IsFamilyUnchangedOrSuppliedByNetwork(
            previousConfiguration?.Ipv6Servers ?? [],
            newConfiguration.Ipv6Servers,
            previousConfiguration?.Ipv6DnsServerSource ?? newConfiguration.Ipv6DnsServerSource,
            newConfiguration.Ipv6DnsServerSource);

        return isIpv4ExplainedByNetwork && isIpv6ExplainedByNetwork
            ? DnsChangeAttribution.NetworkContext
            : DnsChangeAttribution.Unknown;
    }

    private static bool IsFamilyUnchangedOrSuppliedByNetwork(
        IReadOnlyList<RecordedDnsServer> previousServers,
        IReadOnlyList<RecordedDnsServer> newServers,
        DnsServerSource previousSource,
        DnsServerSource newSource)
    {
        if (RecordedAdapterDnsConfiguration.IsSourceDifferent(previousSource, newSource))
        {
            return false;
        }

        if (previousServers.SequenceEqual(newServers))
        {
            return true;
        }

        // The same addresses with different encryption settings is an edit made on this PC,
        // not something a network supplies.
        bool hasSameAddresses = previousServers.Select(server => server.ServerAddress)
            .SequenceEqual(newServers.Select(server => server.ServerAddress));

        return !hasSameAddresses
            && previousSource == DnsServerSource.AutomaticFromNetwork
            && newSource == DnsServerSource.AutomaticFromNetwork;
    }
}
