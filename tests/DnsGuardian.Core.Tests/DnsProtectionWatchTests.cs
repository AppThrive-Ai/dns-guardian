using System.Net;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect, across a sequence of observations: one notification per
/// material change and none for repeats of the same state; connectivity loss in between
/// neither notifies nor hides that protection did not come back; a change DNS Guardian
/// made at the user's request is recorded but not announced; and the history stays bounded.
/// The watch only reads observations and returns what to remember and show. Nothing in it
/// can change DNS, so an observed change can never lead to an automatic repair.
/// </summary>
public sealed class DnsProtectionWatchTests
{
    private DnsMonitoringState state = DnsMonitoringState.Empty;
    private DateTimeOffset currentTime = MonitoringTestData.StartTime;

    private DnsMonitoringStep See(
        NetworkAdapterDnsConfiguration adapter,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        bool wasChangeMadeByDnsGuardian = false,
        ObservationTrigger trigger = ObservationTrigger.DnsConfigurationChangeSignal,
        bool? isResultOfUsersOwnChange = null)
    {
        currentTime = currentTime.AddMinutes(1);
        DnsObservation observation = MonitoringTestData.Observe(currentTime, trigger, connectivityLevel, adapter);

        DnsMonitoringStep step = DnsProtectionWatch.Advance(state, observation, MonitoringTestData.Evaluate(observation), wasChangeMadeByDnsGuardian, isResultOfUsersOwnChange ?? wasChangeMadeByDnsGuardian);
        state = step.NewState;
        return step;
    }

    [Fact]
    public void TheFirstObservation_IsRemembered_ButNothingIsAnnouncedOrRecorded()
    {
        DnsMonitoringStep step = See(MonitoringTestData.EthernetWithNetworkDns());

        Assert.Null(step.Notification);
        Assert.Empty(step.NewChanges);
        Assert.True(step.ShouldSave);
        Assert.True(step.NewState.HasObservedBefore);
        Assert.Equal(DnsProtectionState.DnsNotSecured, step.NewState.LastStateWithInternet);
    }

    [Fact]
    public void WhenSecureDnsIsReplacedByNetworkDns_TheUserIsNotifiedOnce_AndTheChangeIsRecorded()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep stepWithTheChange = See(MonitoringTestData.EthernetWithNetworkDns());
        DnsMonitoringStep repeatedObservation = See(MonitoringTestData.EthernetWithNetworkDns());
        DnsMonitoringStep anotherRepeat = See(MonitoringTestData.EthernetWithNetworkDns(), trigger: ObservationTrigger.WindowsNetworkStatusChanged);

        Assert.Equal(ProtectionNotificationKind.DnsNoLongerSecured, stepWithTheChange.Notification?.Kind);
        Assert.Contains("Ethernet", stepWithTheChange.Notification!.Message, StringComparison.Ordinal);
        Assert.Equal(DnsChangeAttribution.Unknown, Assert.Single(stepWithTheChange.NewChanges).Attribution);

        // Further signals that find the same state stay quiet (PRD 14A, notification suppression).
        Assert.Null(repeatedObservation.Notification);
        Assert.Null(anotherRepeat.Notification);
        Assert.False(repeatedObservation.ShouldSave);
        Assert.Single(state.RecentChanges);
    }

    [Fact]
    public void AConnectionSeenForTheFirstTime_IsCalledNew_NotChanged()
    {
        // Seen on the acceptance guest with build 0.1.1110.0: DNS secured on Ethernet,
        // then a second adapter on automatic DNS. Nothing on it had been changed.
        NetworkAdapterDnsConfiguration ethernet = MonitoringTestData.EthernetWithQuad9();
        NetworkAdapterDnsConfiguration secondEthernet = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet 2",
            ipv4DnsServers: [IPAddress.Parse("192.168.1.1")]);
        See(ethernet);

        DnsMonitoringStep step = SeeAll(ethernet, secondEthernet);

        Assert.Equal(ProtectionNotificationKind.DnsNoLongerSecured, step.Notification?.Kind);
        Assert.Equal("DNS Not Secured", step.Notification!.Title);
        Assert.Equal("Ethernet 2 is a new connection. DNS was secured before.", step.Notification.Message);
        Assert.Null(Assert.Single(step.NewChanges).PreviousConfiguration);
    }

    [Fact]
    public void AVpnSeenForTheFirstTime_IsNotNamedAsTheCauseOfAChangeOfState()
    {
        // The tunnel does not count towards the state, so it cannot be what changed it.
        NetworkAdapterDnsConfiguration tunnel = TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "Work VPN",
            ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]);
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep step = SeeAll(MonitoringTestData.EthernetWithNetworkDns(), tunnel);

        Assert.Equal("The DNS settings of Ethernet were switched to automatic on this PC, outside DNS Guardian. DNS was secured before.", step.Notification?.Message);
        Assert.Equal(2, step.NewChanges.Count);
    }

    private DnsMonitoringStep SeeAll(params NetworkAdapterDnsConfiguration[] adapters)
    {
        currentTime = currentTime.AddMinutes(1);
        DnsObservation observation = MonitoringTestData.Observe(currentTime, ObservationTrigger.WindowsNetworkStatusChanged, WindowsConnectivityLevel.InternetAccess, adapters);

        DnsMonitoringStep step = DnsProtectionWatch.Advance(state, observation, MonitoringTestData.Evaluate(observation), wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);
        state = step.NewState;
        return step;
    }

    [Fact]
    public void LosingAndRegainingInternetAccess_WithProtectionIntact_IsNotAnnounced()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep withoutInternet = See(MonitoringTestData.EthernetWithQuad9(), WindowsConnectivityLevel.None);
        DnsMonitoringStep withInternetAgain = See(MonitoringTestData.EthernetWithQuad9());

        Assert.Null(withoutInternet.Notification);
        Assert.Equal(DnsProtectionState.DnsSecured, withoutInternet.NewState.LastStateWithInternet);
        Assert.Null(withInternetAgain.Notification);
    }

    [Fact]
    public void AfterASignInNetwork_WhenProtectionHasNotReturned_TheUserIsNotifiedOnce()
    {
        // The hotel Wi-Fi sequence of PRD section 6A: secured, then limited access with the
        // network's DNS, then Internet access with DNS still not secured.
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep limitedAccess = See(MonitoringTestData.EthernetWithNetworkDns("10.20.0.1"), WindowsConnectivityLevel.ConstrainedInternetAccess);
        DnsMonitoringStep internetAccess = See(MonitoringTestData.EthernetWithNetworkDns("10.20.0.1"));
        DnsMonitoringStep later = See(MonitoringTestData.EthernetWithNetworkDns("10.20.0.1"));

        Assert.Null(limitedAccess.Notification);
        Assert.Single(limitedAccess.NewChanges);
        Assert.Equal(ProtectionNotificationKind.DnsNoLongerSecured, internetAccess.Notification?.Kind);
        Assert.Null(later.Notification);
    }

    [Fact]
    public void WhenProtectionComesBack_ABriefNotificationSaysSo()
    {
        See(MonitoringTestData.EthernetWithNetworkDns());

        DnsMonitoringStep step = See(MonitoringTestData.EthernetWithQuad9());

        Assert.Equal(ProtectionNotificationKind.ProtectionImproved, step.Notification?.Kind);
    }

    [Fact]
    public void AChangeDnsGuardianMadeAtTheUsersRequest_IsRecordedAsItsOwn_AndNotAnnounced()
    {
        See(MonitoringTestData.EthernetWithNetworkDns());

        DnsMonitoringStep ownChange = See(MonitoringTestData.EthernetWithQuad9(), wasChangeMadeByDnsGuardian: true);
        DnsMonitoringStep nextObservation = See(MonitoringTestData.EthernetWithQuad9());

        Assert.Null(ownChange.Notification);
        Assert.Equal(DnsChangeAttribution.DnsGuardian, Assert.Single(ownChange.NewChanges).Attribution);
        Assert.Equal(DnsProtectionState.DnsSecured, ownChange.NewState.LastStateWithInternet);

        // The new state was taken as the one to compare with, so it is not announced later either.
        Assert.Null(nextObservation.Notification);
    }

    [Fact]
    public void WhenTheUserTurnsProtectionOffThroughDnsGuardian_NoAlarmIsRaised()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep ownChange = See(MonitoringTestData.EthernetWithNetworkDns(), wasChangeMadeByDnsGuardian: true);

        Assert.Null(ownChange.Notification);
        Assert.Equal(DnsProtectionState.DnsNotSecured, ownChange.NewState.LastStateWithInternet);
    }

    [Fact]
    public void WhenAnotherEncryptedProviderReplacesTheUsersOne_TheUserIsToldEvenThoughDnsIsStillSecured()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep step = See(MonitoringTestData.EthernetWithEncryptedServers([IPAddress.Parse("203.0.113.5")], "https://dns.example/dns-query"));

        Assert.Equal(DnsProtectionState.DnsSecured, step.NewState.LastStateWithInternet);
        Assert.Equal(ProtectionNotificationKind.DnsProviderChanged, step.Notification?.Kind);
        Assert.Contains("203.0.113.5", step.Notification!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AProviderReplacedWhileThereWasNoInternetAccess_IsAnnouncedWhenInternetAccessReturns()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        NetworkAdapterDnsConfiguration otherProvider = MonitoringTestData.EthernetWithEncryptedServers([IPAddress.Parse("203.0.113.5")], "https://dns.example/dns-query");
        DnsMonitoringStep withoutInternet = See(otherProvider, WindowsConnectivityLevel.ConstrainedInternetAccess);
        DnsMonitoringStep withInternetAgain = See(otherProvider);
        DnsMonitoringStep later = See(otherProvider);

        Assert.Null(withoutInternet.Notification);
        Assert.Single(withoutInternet.NewChanges);
        Assert.Equal(ProtectionNotificationKind.DnsProviderChanged, withInternetAgain.Notification?.Kind);
        Assert.Null(later.Notification);
    }

    [Fact]
    public void WhenTheUsersOwnChangeIsFirstSeenWithoutInternetAccess_ItsResultIsStillNotAnnouncedLater()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        // The app keeps saying "result of the user's own change" until Internet access is back.
        DnsMonitoringStep withoutInternet = See(
            MonitoringTestData.EthernetWithNetworkDns(), WindowsConnectivityLevel.None, wasChangeMadeByDnsGuardian: true, isResultOfUsersOwnChange: true);
        DnsMonitoringStep withInternetAgain = See(MonitoringTestData.EthernetWithNetworkDns(), isResultOfUsersOwnChange: true);
        DnsMonitoringStep later = See(MonitoringTestData.EthernetWithNetworkDns());

        Assert.Equal(DnsChangeAttribution.DnsGuardian, Assert.Single(withoutInternet.NewChanges).Attribution);
        Assert.Null(withInternetAgain.Notification);
        Assert.Null(later.Notification);
    }

    [Fact]
    public void AnotherIpAddressOfTheSameProvider_IsNotAnnouncedAsAProviderChange()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep step = See(MonitoringTestData.EthernetWithEncryptedServers([IPAddress.Parse("9.9.9.9")], "https://dns.quad9.net/dns-query"));

        Assert.Single(step.NewChanges);
        Assert.Null(step.Notification);
    }

    [Fact]
    public void NetworkDnsThatChangesWhileRoaming_IsRecorded_ButNotAnnounced()
    {
        See(MonitoringTestData.EthernetWithNetworkDns("192.168.1.1"));

        DnsMonitoringStep step = See(MonitoringTestData.EthernetWithNetworkDns("172.16.0.1"), trigger: ObservationTrigger.WindowsNetworkStatusChanged);

        Assert.Null(step.Notification);
        Assert.Equal(DnsChangeAttribution.NetworkContext, Assert.Single(step.NewChanges).Attribution);
    }

    [Fact]
    public void AChangeMadeWhileDnsGuardianWasNotRunning_IsNoticedAtTheNextStart()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        // The remembered state is all that survives a restart.
        string directoryPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Watch." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directoryPath);
        try
        {
            DnsMonitoringStateStore store = new(Path.Combine(directoryPath, "monitoring.json"));
            Assert.True(store.TrySave(state));
            state = store.Load();
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }

        DnsMonitoringStep atNextStart = See(MonitoringTestData.EthernetWithNetworkDns(), trigger: ObservationTrigger.Startup);

        Assert.Equal(ProtectionNotificationKind.DnsNoLongerSecured, atNextStart.Notification?.Kind);
        Assert.Equal(ObservationTrigger.Startup, Assert.Single(atNextStart.NewChanges).Trigger);
    }

    [Fact]
    public void TheHistoryKeepsOnlyTheMostRecentChanges()
    {
        See(MonitoringTestData.EthernetWithNetworkDns("10.0.0.1"));

        for (int changeNumber = 0; changeNumber < DnsMonitoringState.MaximumChangeCount + 5; changeNumber++)
        {
            See(MonitoringTestData.EthernetWithNetworkDns(changeNumber % 2 == 0 ? "10.0.0.2" : "10.0.0.1"));
        }

        Assert.Equal(DnsMonitoringState.MaximumChangeCount, state.RecentChanges.Count);
        Assert.Equal(currentTime, state.RecentChanges[^1].ObservedAtUtc);
        Assert.True(state.RecentChanges[0].ObservedAtUtc < state.RecentChanges[^1].ObservedAtUtc);
    }

    [Fact]
    public void AnObservationThatFindsNothingNew_DoesNotNeedSaving()
    {
        See(MonitoringTestData.EthernetWithQuad9());

        DnsMonitoringStep step = See(MonitoringTestData.EthernetWithQuad9());

        Assert.False(step.ShouldSave);
        Assert.Empty(step.NewChanges);
    }
}
