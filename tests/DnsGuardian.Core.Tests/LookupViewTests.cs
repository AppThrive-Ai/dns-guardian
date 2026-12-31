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
        Assert.Contains("Windows looks in the hosts file first: example.com is the one name it lists, so Windows answers it from the file.", view.Steps.Select(step => step.Text));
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
        string everything = string.Join(" ", view.Steps.Select(step => step.Text).Concat(view.Notes));
        Assert.DoesNotContain("answer used", everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("firewall stop", everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("leak", everything, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ARuleForSomeNames_IsItsOwnWay_AndGetsAPassOfItsOwn_WithItsOwnName()
    {
        LookupView view = Build(
            [CreateEthernetWithQuad9(allowsFallback: false), Tailscale],
            hostsFile: null,
            LookupViewMoment.Now,
            rules: [new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)]);

        Assert.Equal(2, view.Branches.Count);
        Assert.True(view.Branches[1].IsForSomeNames);
        Assert.Equal([PathStretchMark.InsideVpn], view.Branches[1].Line.Stretches);
        Assert.Equal(["example.com", "ts.net"], view.Passes.Select(pass => pass.Name));
        Assert.Equal([0], view.Passes[0].BranchIndexes);
        Assert.Equal([1], view.Passes[1].BranchIndexes);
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
    public void ARuleForSomeNames_LightsItsSentencesWhenItsOwnPassReachesThem_NotTheExamplesPass()
    {
        LookupView view = Build(
            [CreateEthernetWithQuad9(allowsFallback: false), Tailscale],
            hostsFile: null,
            LookupViewMoment.Now,
            rules: [new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)]);

        LookupViewStep nameRulesForTheExample = view.Steps.Single(step => step.Text == "Windows checks its name rules: none lists example.com.");
        Assert.Equal((-1, 0, 2), (nameRulesForTheExample.BranchIndex, nameRulesForTheExample.PassIndex, nameRulesForTheExample.StopIndex));
        LookupViewStep ruleLists = view.Steps.Single(step => step.Text.StartsWith("A name rule lists ts.net", StringComparison.Ordinal));
        Assert.Equal((-1, 1, 2), (ruleLists.BranchIndex, ruleLists.PassIndex, ruleLists.StopIndex));
        LookupViewStep insideVpn = view.Steps.Single(step => step.Text.StartsWith("Inside " + view.Branches[1].Line.StartLabel, StringComparison.Ordinal));
        Assert.Equal((1, 1), (insideVpn.BranchIndex, insideVpn.PassIndex));
    }

    [Fact]
    public void TwoVpnsWithRulesForSomeNames_EachGetAPassWithOnlyItsOwnName()
    {
        NetworkAdapterDnsConfiguration corporate = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Corp") with { Ipv4InterfaceMetric = 6 };

        LookupView view = Build(
            [CreateEthernetWithQuad9(allowsFallback: false), Tailscale, corporate],
            hostsFile: null,
            LookupViewMoment.Now,
            rules:
            [
                new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId),
                new NameResolutionRule([".corp.example"], [IPAddress.Parse("10.9.0.2")], corporate.AdapterId),
            ]);

        Assert.Equal(["example.com", "ts.net", "corp.example"], view.Passes.Select(pass => pass.Name));
        Assert.All(view.Passes.Skip(1), pass => Assert.Single(pass.BranchIndexes));
        Assert.NotEqual(view.Passes[1].BranchIndexes[0], view.Passes[2].BranchIndexes[0]);
    }

    [Fact]
    public void ARuleForEveryName_IsTheOnlyWayTheExampleTravels_AsHomeSaysItIsAskedInstead()
    {
        NetworkAdapterDnsConfiguration ethernet = CreateEthernetWithQuad9(allowsFallback: false);

        LookupView view = Build([ethernet], hostsFile: null, LookupViewMoment.Now, rules: [new NameResolutionRule(["."], [IPAddress.Parse("203.0.113.53")], ethernet.AdapterId)]);

        LookupViewPass example = view.Passes[0];
        LookupViewBranch way = Assert.Single(example.BranchIndexes.Select(index => view.Branches[index]));
        Assert.Equal([PathStretchMark.ByRule], way.Line.Stretches);
        IReadOnlyList<string> sentences = view.Steps.Select(step => step.Text).ToList();
        Assert.Contains("Windows checks its name rules: one sends every name, example.com included, to 203.0.113.53.", sentences);
        Assert.Contains("Windows asks it instead of your connections' own DNS servers.", sentences);
        Assert.DoesNotContain(sentences, sentence => sentence.Contains("none sends", StringComparison.Ordinal) || sentence.Contains("at the same moment", StringComparison.Ordinal));
    }

    [Fact]
    public void BehindAVpnThatARuleForEveryNameSendsTo_TheExampleTravelsOnlyThroughTheVpn_NotYourConnectionToo()
    {
        NetworkAdapterDnsConfiguration ethernet = CreateEthernetWithQuad9(allowsFallback: false);
        NetworkAdapterDnsConfiguration workVpn = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Work VPN", ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]) with { Ipv4InterfaceMetric = 5, AdapterDescription = "Work VPN" };

        LookupView view = Build([ethernet, workVpn], hostsFile: null, LookupViewMoment.Now, rules: [new NameResolutionRule(["."], [IPAddress.Parse("10.8.0.1")], workVpn.AdapterId)]);

        int onlyWay = Assert.Single(view.Passes[0].BranchIndexes);
        Assert.Equal("Work VPN", view.Branches[onlyWay].Line.StartLabel);
        Assert.Contains("Windows checks its name rules: one sends every name, example.com included, to Work VPN.", view.Steps.Select(step => step.Text));
        Assert.DoesNotContain(view.Steps, step => step.Text.Contains("This PC has none", StringComparison.Ordinal) || step.Text.Contains("at the same moment", StringComparison.Ordinal));
    }

    [Fact]
    public void AfterSecureMyDns_ATetheredPhoneIsLeftAsItIs_BecauseTheChangeOnlyReachesWifiAndEthernet()
    {
        NetworkAdapterDnsConfiguration phone = TestAdapters.Create(
            isOperational: true,
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.MobileBroadband, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false),
            displayName: "Phone",
            ipv4DnsServers: [IPAddress.Parse("192.168.44.1")]) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [IPAddress.Parse("192.168.44.1")] };

        LookupView after = Build([EthernetOnRouter, phone], hostsFile: null, LookupViewMoment.After);

        LookupViewBranch ethernetAfter = after.Branches.Single(branch => branch.Line.StartLabel == "Ethernet 2");
        LookupViewBranch phoneAfter = after.Branches.Single(branch => branch.Line.StartLabel != "Ethernet 2");
        Assert.Equal([PathStretchMark.Encrypted, PathStretchMark.Encrypted], ethernetAfter.Line.Stretches);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], phoneAfter.Line.Stretches);
    }

    [Fact]
    public void WithWindowsDefaultHostsFile_TheHostsFileIsNotAStop_AndNoSentenceCountsItsNames()
    {
        LookupView view = Build([EthernetOnRouter], HostsFileReading.Parse(DefaultWindowsHostsFile), LookupViewMoment.Now);

        Assert.DoesNotContain(view.Lead, stop => stop.Kind == LookupViewLeadKind.HostsFile);
        Assert.DoesNotContain(view.Steps, step => step.Text.Contains("hosts file", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("Not drawn: Windows' cache", view.WhatIsLeftOut, StringComparison.Ordinal);
    }

    [Fact]
    public void AHostsFileWithOneName_SaysOneName_NotOneNames()
    {
        LookupView view = Build([EthernetOnRouter], HostsFileReading.Parse("10.0.0.5 nas.home\n"), LookupViewMoment.Now);

        Assert.Equal("1 name answered from the hosts file.", view.Lead[2].HoverText);
        Assert.Contains("Windows looks in the hosts file first: example.com is not the one name it lists.", view.Steps.Select(step => step.Text));
    }

    [Fact]
    public void WithThreeConnectionsWithDns_TheAnswerRuleNamesThemAll()
    {
        // Guards the wording while the rule.s sentences move into one place.
        NetworkAdapterDnsConfiguration second = EthernetOnRouter with { AdapterId = Guid.NewGuid(), AdapterDisplayName = "Ethernet 3" };

        LookupView view = Build([EthernetOnRouter, second, Tunnel], hostsFile: null, LookupViewMoment.Now);

        Assert.Contains("Windows may send the name to the DNS servers of several connections at the same moment: WireGuard Tunnel and Ethernet 2 and Ethernet 3.", view.Steps.Select(step => step.Text));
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
