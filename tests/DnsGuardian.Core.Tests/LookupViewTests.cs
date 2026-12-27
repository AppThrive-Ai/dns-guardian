using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.HostsFile;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The animated lookup view's model (owner, 2026-12-27, DNG-140 and its preview): it is
/// built from what Home already reads, with Home's marks on every leg, an example that is
/// labelled as one, and only what was measured on Windows 11 (DNG-141).
/// </summary>
public sealed class LookupViewTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 10, 11, 17, 0, TimeSpan.Zero);
    private static readonly IPAddress Quad9Address = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.10.1");

    private static readonly NetworkAdapterDnsConfiguration EthernetOnRouter = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [RouterAddress]) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };

    private static readonly NetworkAdapterDnsConfiguration Tunnel = TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Quad9",
        ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]) with { Ipv4InterfaceMetric = 5, AdapterDescription = "WireGuard Tunnel" };

    private static readonly NetworkAdapterDnsConfiguration Tailscale =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale") with { Ipv4InterfaceMetric = 5 };

    // The default hosts file Windows installs: every line is a comment, so no name is active.
    private const string DefaultWindowsHostsFile = "# Copyright (c) 1993-2009 Microsoft Corp.\r\n#\r\n#\t127.0.0.1       localhost\r\n#\t::1             localhost\r\n";

    [Fact]
    public void TheDefaultHostsFileHasNoActiveName_AndEntriesCountOnceEachWithoutCase()
    {
        Assert.Equal(0, HostsFileReading.Parse(DefaultWindowsHostsFile).NameCount);

        HostsFileReading reading = HostsFileReading.Parse("127.0.0.1 localhost # the PC\r\n10.0.0.5\tNas.Home  nas\r\n0.0.0.0 ads.example.net\r\n10.0.0.5 NAS\r\nnot-an-address example.org\r\n192.168.1.1\r\n");

        Assert.Equal(["localhost", "nas.home", "nas", "ads.example.net"], reading.Names);
        Assert.True(reading.Answers("NAS.home."));
        Assert.False(reading.Answers("example.org"));
    }

    [Fact]
    public void OnAnOrdinaryHomeNetwork_TheRouteHasEveryStopOnThisPc_AndOneWayToTheRouter()
    {
        LookupView view = Build([EthernetOnRouter], hostsFile: null, LookupViewMoment.Now);

        Assert.Equal(["An app", "Windows", "Name rules"], view.Lead.Select(stop => stop.Label));
        LookupViewBranch branch = Assert.Single(view.Branches);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], branch.Line.Stretches);
        Assert.Equal(
            [
                "An app asks Windows for example.com.",
                "Windows checks its name rules. This PC has none.",
                "Ethernet 2 is the only connection with DNS servers, so the name goes out through Ethernet 2.",
                "Readable as far as your router: anyone on this network can record the name.",
                "Beyond your router, where it goes is not known.",
            ],
            view.Steps.Select(step => step.Text));
        Assert.Equal("example.com is an example, not a name you looked up.", view.Caption);
        Assert.Equal("Not drawn: the hosts file, Windows' cache, add-on name providers, firewall filters, and browsers that use their own DNS.", view.WhatIsLeftOut);
    }

    [Fact]
    public void WithTheHostsFileRead_ItIsAStopAtWindows_WithItsCount_AndTheLeftOutLineDropsIt()
    {
        HostsFileReading hosts = HostsFileReading.Parse("127.0.0.1 localhost\n10.0.0.5 nas.home\n");

        LookupView view = Build([EthernetOnRouter], hosts, LookupViewMoment.Now);

        Assert.Equal(["An app", "Windows", "Hosts file", "Name rules"], view.Lead.Select(stop => stop.Label));
        Assert.Equal("2 names answered from the hosts file.", view.Lead[2].HoverText);
        Assert.Contains("Windows looks in the hosts file first: example.com is not among its 2 names.", view.Steps.Select(step => step.Text));
        Assert.Equal("Not drawn: Windows' cache, add-on name providers, firewall filters, and browsers that use their own DNS.", view.WhatIsLeftOut);
    }

    [Fact]
    public void WhenTheHostsFileAnswersTheExample_ItNeverReachesAConnection()
    {
        LookupView view = Build([EthernetOnRouter], HostsFileReading.Parse("10.0.0.5 example.com\n"), LookupViewMoment.Now);

        LookupViewPass pass = Assert.Single(view.Passes);
        Assert.Equal("example.com", pass.Name);
        Assert.Empty(pass.BranchIndexes);
        Assert.Contains("Windows looks in the hosts file first: example.com is one of its 1 names, so Windows answers it from the file.", view.Steps.Select(step => step.Text));
    }

    [Fact]
    public void WithQuad9OnThisPcAndFallbackAllowed_TheMarkIsPartlySecured_AndTheStepSaysWindowsGivesNoNotice()
    {
        LookupView view = Build([CreateEthernetWithQuad9(allowsFallback: true)], hostsFile: null, LookupViewMoment.Now);

        Assert.Equal([PathStretchMark.EncryptedWithFallback, PathStretchMark.EncryptedWithFallback], view.Branches[0].Line.Stretches);
        Assert.Contains("Encrypted from this PC, unless Windows falls back to unencrypted DNS. Windows gives no notice when it does.", view.Steps.Select(step => step.Text));
        Assert.Contains("Quad9 reads the name to answer it, as every DNS service must.", view.Steps.Select(step => step.Text));
    }

    [Fact]
    public void BesideAWireGuardTunnel_NothingIsClaimedBeyondIt_AndTheAnswerRuleIsStatedNotWhoAnswered()
    {
        LookupView view = Build([CreateEthernetWithQuad9(allowsFallback: false), Tunnel], hostsFile: null, LookupViewMoment.Now);

        Assert.Equal(["WireGuard Tunnel", "Ethernet 2"], view.Branches.Select(branch => branch.Line.StartLabel));
        Assert.Contains("Inside WireGuard Tunnel, which DNS Guardian cannot see into.", view.Steps.Select(step => step.Text));
        Assert.Contains("Windows may send the name to the DNS servers of WireGuard Tunnel and Ethernet 2 at the same moment, and uses the preferred connection's answer if it has one.", view.Steps.Select(step => step.Text));
        string everything = view.SpokenDescription;
        Assert.DoesNotContain("answer used", everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("firewall stop", everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("leak", everything, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ARuleForSomeNames_IsItsOwnWay_AndTheExamplePlaysTwice_TheRuleNameFirst()
    {
        LookupView view = Build(
            [CreateEthernetWithQuad9(allowsFallback: false), Tailscale],
            hostsFile: null,
            LookupViewMoment.Now,
            rules: [new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)]);

        Assert.Equal(2, view.Branches.Count);
        Assert.True(view.Branches[1].IsForSomeNames);
        Assert.Equal([PathStretchMark.InsideVpn], view.Branches[1].Line.Stretches);
        Assert.Equal(["ts.net", "example.com"], view.Passes.Select(pass => pass.Name));
        Assert.Equal([1], view.Passes[0].BranchIndexes);
        Assert.Equal([0], view.Passes[1].BranchIndexes);
        Assert.Contains("A name rule lists ts.net, so Windows sends names under it to the rule's DNS server.", view.Steps.Select(step => step.Text));
        Assert.Contains("Windows checks its name rules: none lists example.com.", view.Steps.Select(step => step.Text));
    }

    [Fact]
    public void AfterSecureMyDns_AConnectionOnTheRouterBecomesEncryptedToQuad9_AndAVpnIsLeftAlone()
    {
        NetworkAdapterDnsConfiguration[] adapters = [EthernetOnRouter, Tunnel];

        LookupView now = Build(adapters, hostsFile: null, LookupViewMoment.Now);
        LookupView after = Build(adapters, hostsFile: null, LookupViewMoment.After);

        LookupViewBranch ownAfter = after.Branches.Single(branch => branch.Line.StartLabel == "Ethernet 2");
        Assert.Equal([PathStretchMark.Encrypted, PathStretchMark.Encrypted], ownAfter.Line.Stretches);
        Assert.Equal("Quad9", ownAfter.Line.Stops[^1].Label);
        Assert.Equal(PathEndMark.Encrypted, ownAfter.Line.EndMark);
        LookupPathLine vpnNow = now.Branches.Single(branch => branch.Line.StartLabel == "WireGuard Tunnel").Line;
        LookupPathLine vpnAfter = after.Branches.Single(branch => branch.Line.StartLabel == "WireGuard Tunnel").Line;
        Assert.Equal(vpnNow.Stretches, vpnAfter.Stretches);
        Assert.Equal(vpnNow.Stops[^1].Label, vpnAfter.Stops[^1].Label);
        Assert.Equal(LookupViewDescriber.AfterWhatItIs, after.Notes[0]);
        Assert.Equal(LookupViewDescriber.AfterAsksFirst, after.Notes[1]);
        Assert.True(after.CanOfferSecureMyDns);
    }

    [Fact]
    public void AfterSecureMyDns_WhereQuad9IsAlreadyEncrypted_NothingChanges_AndTheViewSaysSo()
    {
        LookupView view = Build([CreateEthernetWithQuad9(allowsFallback: false)], hostsFile: null, LookupViewMoment.After);

        Assert.Equal(LookupViewDescriber.AfterChangesNothing, view.Notes[1]);
        Assert.False(view.CanOfferSecureMyDns);
    }

    [Fact]
    public void QuadNineBlockingIsStatedOnlyAsMeasured_WhenTwoOwnConnectionsAreAsked_AndOneEndsAtQuadNine()
    {
        NetworkAdapterDnsConfiguration wifi = EthernetOnRouter with { AdapterDisplayName = "Wi-Fi", AdapterId = Guid.NewGuid() };

        LookupView view = Build([CreateEthernetWithQuad9(allowsFallback: false), wifi], hostsFile: null, LookupViewMoment.Now);

        Assert.Contains(LookupViewDescriber.QuadNineBlockingNeedsEveryConnection, view.Notes);
        Assert.DoesNotContain(LookupViewDescriber.QuadNineBlockingNeedsEveryConnection, Build([CreateEthernetWithQuad9(allowsFallback: false)], null, LookupViewMoment.Now).Notes);
    }

    [Fact]
    public void WithoutInternetAccessAndNoConnection_ThereIsNothingToDraw()
    {
        LookupView view = Build([], hostsFile: null, LookupViewMoment.Now, connectivityLevel: WindowsConnectivityLevel.None);

        Assert.True(view.IsEmpty);
    }

    [Fact]
    public void TheSpokenDescription_SaysTheTitleCaptionStepsAndWhatIsLeftOut_InThatOrder()
    {
        LookupView view = Build([EthernetOnRouter], hostsFile: null, LookupViewMoment.Now);

        Assert.StartsWith("How a lookup travels. example.com is an example, not a name you looked up. An app asks Windows for example.com.", view.SpokenDescription, StringComparison.Ordinal);
        Assert.EndsWith("browsers that use their own DNS.", view.SpokenDescription, StringComparison.Ordinal);
    }

    private static NetworkAdapterDnsConfiguration CreateEthernetWithQuad9(bool allowsFallback)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet 2",
            ipv4DnsServers: [Quad9Address],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9Address, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: allowsFallback)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };
    }

    private static LookupView Build(
        NetworkAdapterDnsConfiguration[] adapters,
        HostsFileReading? hostsFile,
        LookupViewMoment moment,
        NameResolutionRule[]? rules = null,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules ?? [],
        };
        HomeSummary summary = HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely: false);
        LookupPathStrip strip = LookupPathDescriber.Describe(summary, testReport: null, "11:17 AM", isTestPending: false);
        return LookupViewDescriber.Describe(summary, strip, "11:17 AM", hostsFile, moment);
    }
}
