using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.Tests;

/// <summary>Builds the observations the monitoring tests share: one Ethernet connection in a few well-known setups.</summary>
internal static class MonitoringTestData
{
    internal static readonly Guid EthernetAdapterId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    internal static readonly DateTimeOffset StartTime = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Ethernet set manually to Quad9 with DNS over HTTPS.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithQuad9(bool allowsFallbackToPlaintext = false, string? dnsOverHttpsTemplate = null)
    {
        return EthernetWithEncryptedServers(
            DnsProfile.Quad9Secure.Ipv4Resolvers,
            dnsOverHttpsTemplate ?? DnsProfile.Quad9Secure.DnsOverHttpsTemplate,
            allowsFallbackToPlaintext);
    }

    /// <summary>Ethernet set manually to the given servers with DNS over HTTPS.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithEncryptedServers(
        IReadOnlyList<IPAddress> serverAddresses,
        string dnsOverHttpsTemplate,
        bool allowsFallbackToPlaintext = false)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: serverAddresses,
            dnsOverHttpsServerSettings: serverAddresses
                .Select(serverAddress => new DnsOverHttpsServerSetting(serverAddress, dnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, allowsFallbackToPlaintext))
                .ToList(),
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { AdapterId = EthernetAdapterId };
    }

    /// <summary>Ethernet taking an unencrypted DNS server from the network.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithNetworkDns(string serverAddress = "192.168.1.1")
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [IPAddress.Parse(serverAddress)]) with { AdapterId = EthernetAdapterId };
    }

    internal static DnsObservation Observe(
        DateTimeOffset observedAtUtc,
        ObservationTrigger trigger,
        WindowsConnectivityLevel connectivityLevel,
        params NetworkAdapterDnsConfiguration[] adapters)
    {
        return new DnsObservation(
            observedAtUtc,
            trigger,
            new WindowsConnectivityState(connectivityLevel, observedAtUtc),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    /// <summary>An observation with Internet access, made because Windows signalled a DNS change.</summary>
    internal static DnsObservation ObserveOnline(params NetworkAdapterDnsConfiguration[] adapters)
    {
        return Observe(StartTime, ObservationTrigger.DnsConfigurationChangeSignal, WindowsConnectivityLevel.InternetAccess, adapters);
    }

    internal static DnsProtectionEvaluation Evaluate(DnsObservation observation)
    {
        return DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
    }
}
