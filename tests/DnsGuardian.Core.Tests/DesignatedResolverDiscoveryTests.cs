using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// DDR (Windows' discovery of an encrypted DNS service) on a connection on Windows defaults,
/// from the approved plan for DNG-110 piece 3. The rules these tests protect: the saved
/// settings hold the exact DDR value; Details and Technical details say what Windows is set
/// to do and what DNS Guardian cannot confirm; and DDR never changes the state, because
/// Windows documents no reading that shows encryption in use.
/// </summary>
public sealed class DesignatedResolverDiscoveryTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 21, 18, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress Router = IPAddress.Parse("192.168.10.1");
    private static readonly DesignatedResolverDiscoverySetting OnWithFallback = new(3);

    private static NetworkAdapterDnsConfiguration EthernetOnRouter(DesignatedResolverDiscoverySetting? setting) =>
        TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [Router])
        with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [Router], DesignatedResolverDiscovery = setting };

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration adapter) => new(
        ObservationTime,
        ObservationTrigger.WindowsNetworkStatusChanged,
        new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
        [new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))],
        DnsOverHttpsSystemPolicy.NotConfigured);

    // ---- The setting ----

    [Theory]
    [InlineData(0u, false, false, false)]
    [InlineData(1u, true, false, false)]
    [InlineData(3u, true, true, false)]
    [InlineData(5u, true, false, false)]
    [InlineData(0x80u, false, false, true)]
    public void TheFlagsAreReadAsWindowsDocumentsThem(uint flags, bool isOn, bool allowsFallback, bool hasUnrecognized)
    {
        DesignatedResolverDiscoverySetting setting = new(flags);

        Assert.Equal(isOn, setting.IsOn);
        Assert.Equal(allowsFallback, setting.AllowsFallbackToPlaintext);
        Assert.Equal(hasUnrecognized, setting.HasUnrecognizedFlags);
    }

    // ---- What Details and Technical details say ----

    private const string WhatWindowsDoes =
        "Windows is set to ask this network's DNS server for an encrypted service, and to use it only when that service proves it belongs to the server.";

    [Fact]
    public void Details_WithNoFallback_SaysLookupsFailWhereTheServerOffersNoEncryptedService_AndWhatDnsGuardianCannotConfirm()
    {
        string? statement = DesignatedResolverDiscoveryDescriber.DescribeForDetails(DesignatedResolverDiscoverySetting.OnWithoutFallback, hasUnencryptedServer: true);

        Assert.Equal(
            WhatWindowsDoes + " Where the server offers no encrypted service, lookups fail. "
            + "DNS Guardian cannot see whether this worked or whether any lookup was encrypted, so it still counts this connection as not secured.",
            statement);
    }

    [Fact]
    public void Details_NamesAnAllowedFallback_ButNeverCallsItAWayPastSignIn()
    {
        string? statement = DesignatedResolverDiscoveryDescriber.DescribeForDetails(OnWithFallback, hasUnencryptedServer: true);

        Assert.Equal(
            WhatWindowsDoes + " Windows may also fall back to unencrypted DNS when that service does not answer. "
            + "DNS Guardian cannot see whether this worked or whether any lookup was encrypted, so it still counts this connection as not secured.",
            statement);
    }

    [Theory]
    [InlineData(LookupTransport.PlainUdp, "The last test lookup left this PC unencrypted.")]
    [InlineData(LookupTransport.PlainTcp, "The last test lookup left this PC unencrypted.")]
    [InlineData(LookupTransport.DnsOverHttps, "The last test lookup left this PC encrypted, over DNS over HTTPS.")]
    [InlineData(LookupTransport.DnsOverTls, "The last test lookup left this PC encrypted, over DNS over TLS.")]
    public void Details_WhereWindowsReportedHowTheTestLookupLeft_SaysThatAndNotThatItCannotSee(LookupTransport transport, string expectedSentence)
    {
        string? statement = DesignatedResolverDiscoveryDescriber.DescribeForDetails(DesignatedResolverDiscoverySetting.OnWithoutFallback, hasUnencryptedServer: true, transport);

        Assert.Equal(
            WhatWindowsDoes + " Where the server offers no encrypted service, lookups fail. "
            + expectedSentence + " One lookup, not every lookup. DNS Guardian still counts this connection as not secured.",
            statement);
        Assert.DoesNotContain("cannot see whether this worked", statement, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0u, true)]
    [InlineData(1u, false)]
    public void Details_SaysNothing_WhenDdrIsOffUnreportedOrNotWhatAppliesToTheServers(uint? flags, bool hasUnencryptedServer)
    {
        DesignatedResolverDiscoverySetting? setting = flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null;

        Assert.Null(DesignatedResolverDiscoveryDescriber.DescribeForDetails(setting, hasUnencryptedServer, LookupTransport.DnsOverHttps));
    }

    [Theory]
    [InlineData(null, null, "Not reported by this version of Windows.")]
    [InlineData(null, true, "Not reported by this version of Windows.")]
    [InlineData(0u, null, "Off.")]
    [InlineData(0u, false, "Off. Windows' computer-wide DDR setting is off.")]
    [InlineData(0u, true, "Off. Windows' computer-wide DDR setting is on.")]
    [InlineData(1u, null, "On, no fallback to unencrypted DNS. This is Windows' setting. DNS Guardian cannot see whether discovery worked.")]
    [InlineData(1u, true, "On, no fallback to unencrypted DNS. Windows' computer-wide DDR setting is on. This is Windows' setting. DNS Guardian cannot see whether discovery worked.")]
    [InlineData(1u, false, "On, no fallback to unencrypted DNS. Windows' computer-wide DDR setting is off. With the computer-wide setting off, Windows sent no lookups in a measurement: 0 of 4 resolved. This is Windows' setting. DNS Guardian cannot see whether discovery worked.")]
    [InlineData(3u, false, "On, fallback to unencrypted DNS allowed. Windows' computer-wide DDR setting is off. This is Windows' setting. DNS Guardian cannot see whether discovery worked.")]
    public void TechnicalDetails_SaysTheSettingAsReported_AndTheComputerWideSetting(uint? flags, bool? isComputerWideOn, string expected)
    {
        DesignatedResolverDiscoverySetting? setting = flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null;

        Assert.Equal(expected, DesignatedResolverDiscoveryDescriber.DescribeForTechnicalDetails(setting, isComputerWideOn));
    }

    [Fact]
    public void TheConnectionCardOnDetails_HasTheLine_OnlyWhereDdrIsOnForAnUnencryptedServer()
    {
        DnsObservation withDdr = Observe(EthernetOnRouter(DesignatedResolverDiscoverySetting.OnWithoutFallback));
        DnsObservation withoutDdr = Observe(EthernetOnRouter(DesignatedResolverDiscoverySetting.Off));

        HomeEvidenceRow rowWithDdr = Assert.Single(HomeDescriber.Describe(withDdr, DnsProtectionEvaluator.Evaluate(withDdr, DnsProvider.BuiltIn), isOrganizationLikely: false).EvidenceRows);
        HomeEvidenceRow rowWithoutDdr = Assert.Single(HomeDescriber.Describe(withoutDdr, DnsProtectionEvaluator.Evaluate(withoutDdr, DnsProvider.BuiltIn), isOrganizationLikely: false).EvidenceRows);

        Assert.Single(rowWithDdr.DescribeFacts(), fact => fact.Label == DesignatedResolverDiscoveryDescriber.DetailsLabel);
        Assert.DoesNotContain(rowWithoutDdr.DescribeFacts(), fact => fact.Label == DesignatedResolverDiscoveryDescriber.DetailsLabel);
    }

    [Fact]
    public void TheLineOnTheConnectionCard_IsAfterEncryption_AndFollowsHowTheTestLookupLeft()
    {
        DnsObservation observation = Observe(EthernetOnRouter(DesignatedResolverDiscoverySetting.OnWithoutFallback));
        HomeEvidenceRow row = Assert.Single(HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely: false).EvidenceRows);

        List<HomeConnectionFact> facts = [.. row.DescribeFacts(LookupTransport.PlainUdp)];

        int encryption = facts.FindIndex(fact => fact.Label == "Encryption");
        Assert.Equal(DesignatedResolverDiscoveryDescriber.DetailsLabel, facts[encryption + 1].Label);
        Assert.Contains("The last test lookup left this PC unencrypted.", facts[encryption + 1].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void TechnicalDetails_ListsTheDdrRowOfAnActiveConnection_WithTheComputerWideSetting()
    {
        DnsObservation observation = Observe(EthernetOnRouter(DesignatedResolverDiscoverySetting.OnWithoutFallback) with { IsComputerWideDesignatedResolverDiscoveryOn = false });

        AdapterFacts adapter = Assert.Single(DnsObservationDescriber.DescribeAdapterFacts(observation));

        AdapterFact fact = Assert.Single(adapter.Facts, candidate => candidate.Label == "DDR");
        Assert.StartsWith("On, no fallback to unencrypted DNS. Windows' computer-wide DDR setting is off.", fact.Value, StringComparison.Ordinal);
        Assert.Contains("DDR: On, no fallback", DnsObservationDescriber.DescribeAllAdapters(observation), StringComparison.Ordinal);
    }

    // ---- The state ----

    [Theory]
    [InlineData(null)]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    public void TheStateIsDnsNotSecured_WhateverTheDdrSetting(uint? flags)
    {
        DesignatedResolverDiscoverySetting? setting = flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null;

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(Observe(EthernetOnRouter(setting)), DnsProvider.BuiltIn);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
    }
}
