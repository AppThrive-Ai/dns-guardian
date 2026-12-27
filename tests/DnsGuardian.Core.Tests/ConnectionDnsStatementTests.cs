using System.Net;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The statement under each connection's DNS servers on Details (lesson C of the Mac app,
/// decision 178): first match wins, a VPN asked first, a rule for every name, then the
/// connection's own setting.
/// </summary>
public sealed class ConnectionDnsStatementTests
{
    private static string StatementFor(
        NetworkAdapterDnsConfiguration[] adapters,
        string connectionName,
        NameResolutionRule[]? rules = null)
    {
        HomeSummary summary = TeachingTestData.Summarize(adapters, rules: rules);
        HomeEvidenceRow row = summary.EvidenceRows.Single(candidate => candidate.ConnectionName == connectionName);
        return ConnectionDnsStatement.Describe(summary, row);
    }

    [Fact]
    public void Quad9SetWithEncryptionRequired_SaysLookupsFailAndTheSignInPageMayNotOpen()
    {
        string statement = StatementFor([TeachingTestData.EthernetWithQuad9], "Ethernet 2");

        Assert.Equal(
            "Windows sends this connection's lookups to Quad9, encrypted. If Quad9 cannot be reached, lookups fail rather than go out unencrypted. "
            + "On Wi-Fi that asks you to sign in, the sign-in page may then not open. Use Windows Defaults lets you sign in.",
            statement);
    }

    [Fact]
    public void Quad9SetForThisWifiNetworkOnly_SaysOtherNetworksSignInPagesStillOpen()
    {
        // Since decision 177 a setting for this network only leaves other networks' sign-in pages alone,
        // so the statement must not warn of them.
        string statement = StatementFor([TeachingTestData.WifiWithQuad9ForThisNetworkOnly], "Wi-Fi");

        Assert.Equal(
            "Windows sends this connection's lookups to Quad9, encrypted. If Quad9 cannot be reached, lookups fail rather than go out unencrypted. "
            + "This is set for this Wi-Fi network only: other Wi-Fi networks use their own DNS, so their sign-in pages still open unless you set encrypted DNS on them too. "
            + "If this network asks you to sign in and its page will not open, Use Windows Defaults lets you sign in.",
            statement);
    }

    [Fact]
    public void Quad9SetForEveryWifiNetwork_StillWarnsThatASignInPageMayNotOpen()
    {
        string statement = StatementFor([TeachingTestData.WifiWithQuad9ForEveryNetwork], "Wi-Fi");

        Assert.EndsWith("On Wi-Fi that asks you to sign in, the sign-in page may then not open. Use Windows Defaults lets you sign in.", statement);
    }

    [Fact]
    public void Quad9SetForEveryNetworkOverIpv4AndThisOneOverIpv6_StillWarnsThatASignInPageMayNotOpen()
    {
        string statement = StatementFor([TeachingTestData.WifiWithQuad9ForEveryNetworkOverIpv4AndThisOneOverIpv6], "Wi-Fi");

        Assert.EndsWith("On Wi-Fi that asks you to sign in, the sign-in page may then not open. Use Windows Defaults lets you sign in.", statement);
    }

    [Fact]
    public void Quad9SetWithPlainDnsAllowedAsAFallback_SaysSoAndNothingAboutTheSignInPage()
    {
        string statement = StatementFor([TeachingTestData.EthernetWithQuad9AndFallback], "Ethernet 2");

        Assert.Equal(
            "Windows sends this connection's lookups to Quad9, encrypted when it can. If that fails, Windows may send them to these servers unencrypted.",
            statement);
    }

    [Fact]
    public void AnotherProviderSetWithEncryptionRequired_NamesThatProviderNotQuad9()
    {
        string statement = StatementFor([TeachingTestData.EthernetWithCloudflare], "Ethernet 2");

        Assert.StartsWith("Windows sends this connection's lookups to Cloudflare, encrypted.", statement, StringComparison.Ordinal);
        Assert.DoesNotContain("Quad9", statement, StringComparison.Ordinal);
        Assert.EndsWith("Use Windows Defaults lets you sign in.", statement, StringComparison.Ordinal);
    }

    [Fact]
    public void ServersSetWithoutEncryption_WhereHomeOffersUseQuad9_SayWhatUseQuad9Does()
    {
        string statement = StatementFor([TeachingTestData.EthernetOnRouter], "Ethernet 2");

        Assert.Equal(
            "Windows sends this connection's lookups to these servers, unencrypted. Secure my DNS sends them to Quad9, encrypted, instead.",
            statement);
    }

    [Theory]
    [InlineData(1u, true, "Windows asks these servers for an encrypted service and uses it only where they offer one. Where they offer none, lookups fail. Secure my DNS sends them to Quad9, encrypted, instead.")]
    [InlineData(3u, true, "Windows asks these servers for an encrypted service and uses it only where they offer one. Where they offer none, Windows may send lookups to them unencrypted. Secure my DNS sends them to Quad9, encrypted, instead.")]
    [InlineData(1u, false, "Windows is set to ask these servers for an encrypted service, but its computer-wide DDR setting is off, so Windows sends no lookups on this connection. Secure my DNS sends them to Quad9, encrypted, instead.")]
    public void ServersSetWithoutEncryption_WhereDdrIsOn_SayWindowsLooksForEncryption_AndKeepTheUseQuad9Offer(uint flags, bool isComputerWideOn, string expected)
    {
        NetworkAdapterDnsConfiguration adapter = TeachingTestData.EthernetOnRouter with
        {
            DesignatedResolverDiscovery = new DesignatedResolverDiscoverySetting(flags),
            IsComputerWideDesignatedResolverDiscoveryOn = isComputerWideOn,
        };

        Assert.Equal(expected, StatementFor([adapter], "Ethernet 2"));
    }

    [Fact]
    public void ServersSetWithoutEncryption_WhereHomeOffersNoUseQuad9_AreOnlyDescribed()
    {
        // Home offers nothing: the statement must not promise a button.
        HomeSummary summary = TeachingTestData.Summarize([TeachingTestData.EthernetOnRouter]);
        HomeEvidenceRow row = summary.EvidenceRows.Single();
        string statement = ConnectionDnsStatement.Describe(summary with { OffersUseQuad9 = false }, row);

        Assert.Equal("Windows sends this connection's lookups to these servers, unencrypted.", statement);
    }

    [Fact]
    public void AVpnAskedFirst_IsNamedBeforeTheConnectionsOwnSetting()
    {
        NetworkAdapterDnsConfiguration[] adapters = [TeachingTestData.EthernetWithQuad9, TeachingTestData.Tunnel];
        HomeSummary summary = TeachingTestData.Summarize(adapters);

        string statement = StatementFor(adapters, "Ethernet 2");

        Assert.Equal(DnsGuardian.Core.Evaluation.DnsProtectionState.DnsViaVpn, summary.StateAtTheTop);
        Assert.StartsWith("Windows prefers ", statement, StringComparison.Ordinal);
        Assert.EndsWith(" over these servers.", statement, StringComparison.Ordinal);
        Assert.DoesNotContain("encrypted", statement, StringComparison.Ordinal);
    }

    [Fact]
    public void ARuleForEveryName_IsNamedBeforeTheConnectionsOwnSetting()
    {
        NameResolutionRule rule = new(["."], [IPAddress.Parse("127.0.0.1")], null);

        string statement = StatementFor([TeachingTestData.EthernetWithQuad9], "Ethernet 2", [rule]);

        Assert.Equal(
            "A rule for every name sends lookups to a program on this PC (127.0.0.1) instead of these servers.",
            statement);
    }

    [Fact]
    public void WhereTheSettingCouldNotBeConfirmed_ThereIsNoStatement()
    {
        NetworkAdapterDnsConfiguration unreadable = TeachingTestData.EthernetOnRouter with { EffectiveIpv4DnsServers = [] };
        HomeSummary summary = TeachingTestData.Summarize([unreadable]);

        Assert.All(summary.EvidenceRows, row => Assert.Equal(string.Empty, ConnectionDnsStatement.Describe(summary, row)));
    }

    [Fact]
    public void AVpnsOwnCard_HasNoStatement()
    {
        NetworkAdapterDnsConfiguration[] adapters = [TeachingTestData.EthernetOnRouter, TeachingTestData.Tunnel];
        HomeSummary summary = TeachingTestData.Summarize(adapters);

        HomeEvidenceRow vpnRow = summary.EvidenceRows.Single(row => row.Group != HomeConnectionGroup.WifiAndEthernet);

        Assert.Equal(string.Empty, ConnectionDnsStatement.Describe(summary, vpnRow));
    }
}
