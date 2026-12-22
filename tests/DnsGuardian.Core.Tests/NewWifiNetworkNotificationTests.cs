using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// "A new Wi-Fi network reads DNS Not Secured with Use Quad9 and is notified once per
/// network" (the task's ask). Quad9 now applies to one Wi-Fi network at a time, so each
/// network the PC has not been on before is where the person may want it. The
/// notification only informs; the network is told apart by a digest, never by its name.
/// </summary>
public sealed class NewWifiNetworkNotificationTests : IDisposable
{
    private static readonly DateTimeOffset StartTime = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly string CafeNetwork = NetworkNameDigest.TryCompute("Corner Cafe Guest")!;
    private static readonly string OfficeNetwork = NetworkNameDigest.TryCompute("Office-5G")!;
    private static readonly NetworkAdapterHardwareFacts HardwareWifi =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static readonly NetworkAdapterDnsConfiguration WifiOnRouter = TestAdapters.Create(
        isOperational: true,
        HardwareWifi,
        displayName: "Wi-Fi",
        ipv4DnsServers: [IPAddress.Parse("192.168.1.1")]);

    private static readonly NetworkAdapterDnsConfiguration WifiWithQuad9 = TestAdapters.Create(
        isOperational: true,
        HardwareWifi,
        displayName: "Wi-Fi",
        ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
        dnsOverHttpsServerSettings: DnsProfile.Quad9Secure.AllResolvers
            .Select(address => new DnsOverHttpsServerSetting(address, DnsProfile.Quad9Secure.DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false))
            .ToList(),
        ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { AdapterId = WifiOnRouter.AdapterId };

    private readonly string directoryPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.NewWifi." + Guid.NewGuid().ToString("N"));

    public NewWifiNetworkNotificationTests()
    {
        Directory.CreateDirectory(directoryPath);
    }

    public void Dispose()
    {
        Directory.Delete(directoryPath, recursive: true);
    }

    [Fact]
    public void TheFirstLookWithInternet_NotifiesAboutNoNetwork_AndStartsTheList()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;

        DnsMonitoringStep step = Watch(ref state, WifiOnRouter, CafeNetwork);

        Assert.Null(step.Notification);
        Assert.True(state.HasLookedForWifiNetworks);
        Assert.Equal([CafeNetwork], state.SeenWifiNetworkDigests);
        Assert.True(step.ShouldSave);
    }

    [Fact]
    public void AStateKeptBeforeNetworksWereRemembered_NotifiesAboutNoNetwork_AndStartsTheList()
    {
        // A file from an earlier version has seen observations, and no list.
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, networkNameDigest: null);
        state = state with { HasLookedForWifiNetworks = false, SeenWifiNetworkDigests = [] };

        DnsMonitoringStep step = Watch(ref state, WifiOnRouter, CafeNetwork);

        Assert.Null(step.Notification);
        Assert.Equal([CafeNetwork], state.SeenWifiNetworkDigests);
    }

    [Fact]
    public void ANewWifiNetworkWithDnsNotSecured_IsSaidOnce()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);

        ProtectionNotification? onJoining = Watch(ref state, WifiOnRouter, OfficeNetwork).Notification;
        ProtectionNotification? onTheNextReading = Watch(ref state, WifiOnRouter, OfficeNetwork).Notification;

        Assert.NotNull(onJoining);
        Assert.Equal(ProtectionNotificationKind.NewWifiNetworkNotSecured, onJoining.Kind);
        Assert.Equal("DNS Not Secured", onJoining.Title);
        Assert.Equal(
            "You joined a Wi-Fi network DNS Guardian has not seen before, and its DNS is not secured. Secure my DNS would apply to this network only.",
            onJoining.Message);
        Assert.Null(onTheNextReading);
    }

    // The captain's choice on the review of this change: a move between Wi-Fi networks is not
    // a settings change and is not attributed to anyone; each new network is said once.
    [Fact]
    public void MovingFromAQuad9NetworkToANewOne_SaysTheNewNetworkOnce_AndRecordsNoChange()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiWithQuad9, CafeNetwork);

        DnsMonitoringStep onJoiningB = Watch(ref state, WifiOnRouter, OfficeNetwork);
        DnsMonitoringStep backOnA = Watch(ref state, WifiWithQuad9, CafeNetwork);
        DnsMonitoringStep onBAgain = Watch(ref state, WifiOnRouter, OfficeNetwork);

        Assert.Equal(ProtectionNotificationKind.NewWifiNetworkNotSecured, onJoiningB.Notification?.Kind);
        Assert.Empty(onJoiningB.NewChanges);
        Assert.Null(backOnA.Notification);
        Assert.Empty(backOnA.NewChanges);
        Assert.Null(onBAgain.Notification);
        Assert.Empty(onBAgain.NewChanges);
        Assert.Empty(state.RecentChanges);
    }

    [Theory]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess, AdapterInternetAccess.LimitedInternetAccess)]
    [InlineData(WindowsConnectivityLevel.LocalAccess, AdapterInternetAccess.NoInternetAccess)]
    public void AMoveThatPassesThroughAReadingWithoutInternet_IsStillAMove(WindowsConnectivityLevel levelWhileJoining, AdapterInternetAccess accessWhileJoining)
    {
        // Review of this change: a move usually passes through readings without Internet
        // (Windows is still checking, or a sign-in page is open).
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiWithQuad9, CafeNetwork);

        DnsMonitoringStep joiningB = Watch(ref state, WifiOnRouter, OfficeNetwork, levelWhileJoining, accessWhileJoining);
        DnsMonitoringStep onBWithInternet = Watch(ref state, WifiOnRouter, OfficeNetwork);
        DnsMonitoringStep joiningA = Watch(ref state, WifiWithQuad9, CafeNetwork, levelWhileJoining, accessWhileJoining);
        DnsMonitoringStep onAWithInternet = Watch(ref state, WifiWithQuad9, CafeNetwork);

        Assert.Null(joiningB.Notification);
        Assert.Equal(ProtectionNotificationKind.NewWifiNetworkNotSecured, onBWithInternet.Notification?.Kind);
        Assert.Null(joiningA.Notification);
        Assert.Null(onAWithInternet.Notification);
        Assert.Empty(state.RecentChanges);
        Assert.False(state.IsAwaitingFirstReadingAfterMove);
    }

    [Fact]
    public void ASettingChangedOnTheSameNetwork_IsStillSaidAsAChange()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiWithQuad9, CafeNetwork);

        DnsMonitoringStep step = Watch(ref state, WifiOnRouter, CafeNetwork);

        Assert.Equal(ProtectionNotificationKind.DnsNoLongerSecured, step.Notification?.Kind);
        Assert.Single(step.NewChanges);
    }

    [Fact]
    public void AStateKeptBeforeNetworksWereRecorded_ReadsASettingChangeAsOneUntilBothNetworksAreKnown()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiWithQuad9, null);

        DnsMonitoringStep step = Watch(ref state, WifiOnRouter, CafeNetwork);

        Assert.Single(step.NewChanges);
    }

    [Fact]
    public void ANetworkSeenBefore_IsNotSaidAgain_WhenThePersonComesBackToIt()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);
        Watch(ref state, WifiOnRouter, OfficeNetwork);

        Assert.Null(Watch(ref state, WifiOnRouter, CafeNetwork).Notification);
        Assert.Equal([CafeNetwork, OfficeNetwork], state.SeenWifiNetworkDigests);
    }

    [Fact]
    public void ANewWifiNetworkThatIsAlreadySecured_IsRememberedAndNotSaid()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);

        DnsMonitoringStep step = Watch(ref state, WifiWithQuad9, OfficeNetwork);

        // The existing "protection improved" notification may speak; this one does not.
        Assert.NotEqual(ProtectionNotificationKind.NewWifiNetworkNotSecured, step.Notification?.Kind);
        Assert.Contains(OfficeNetwork, state.SeenWifiNetworkDigests);
    }

    [Fact]
    public void WhileWindowsReportsNoInternet_NothingIsSaidAndNothingIsRemembered()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);

        DnsMonitoringStep step = Watch(ref state, WifiOnRouter, OfficeNetwork, WindowsConnectivityLevel.ConstrainedInternetAccess, AdapterInternetAccess.LimitedInternetAccess);

        Assert.Null(step.Notification);
        Assert.Equal([CafeNetwork], state.SeenWifiNetworkDigests);

        // Once Windows reports Internet access the network is new, as it was.
        Assert.NotNull(Watch(ref state, WifiOnRouter, OfficeNetwork).Notification);
    }

    [Fact]
    public void TheResultOfThePersonsOwnChange_IsNotSaid()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);
        DnsObservation observation = Observe(WifiOnRouter, OfficeNetwork, WindowsConnectivityLevel.InternetAccess, AdapterInternetAccess.InternetAccess);

        DnsMonitoringStep step = DnsProtectionWatch.Advance(
            state,
            observation,
            DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn),
            wasChangeMadeByDnsGuardian: false,
            isResultOfUsersOwnChange: true);

        Assert.Null(step.Notification);
        Assert.Contains(OfficeNetwork, step.NewState.SeenWifiNetworkDigests);
    }

    [Fact]
    public void AnEthernetConnection_IsNeverCountedAsAWifiNetwork()
    {
        NetworkAdapterDnsConfiguration ethernet = TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, ipv4DnsServers: [IPAddress.Parse("192.168.1.1")]);
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, ethernet, CafeNetwork);

        Assert.Null(Watch(ref state, ethernet, OfficeNetwork).Notification);
        Assert.Empty(state.SeenWifiNetworkDigests);
    }

    [Fact]
    public void TheListIsBounded_AndForgetsTheOldestNetworkFirst()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);
        for (int networkNumber = 0; networkNumber < DnsMonitoringState.MaximumWifiNetworksRemembered; networkNumber++)
        {
            Watch(ref state, WifiOnRouter, NetworkNameDigest.TryCompute($"Network {networkNumber}"));
        }

        Assert.Equal(DnsMonitoringState.MaximumWifiNetworksRemembered, state.SeenWifiNetworkDigests.Count);
        Assert.DoesNotContain(CafeNetwork, state.SeenWifiNetworkDigests);
        Assert.Equal(NetworkNameDigest.TryCompute($"Network {DnsMonitoringState.MaximumWifiNetworksRemembered - 1}"), state.SeenWifiNetworkDigests[^1]);
    }

    [Fact]
    public void ADigest_IgnoresCaseAndOuterSpaces_AndNeverHoldsTheName()
    {
        string digest = NetworkNameDigest.TryCompute("  corner cafe guest ")!;

        Assert.Equal(NetworkNameDigest.TryCompute("CORNER CAFE GUEST"), digest);
        Assert.NotEqual(NetworkNameDigest.TryCompute("Corner Cafe Guest 2"), digest);
        Assert.True(NetworkNameDigest.IsDigest(digest));
        Assert.DoesNotContain("cafe", digest, StringComparison.OrdinalIgnoreCase);
        Assert.Null(NetworkNameDigest.TryCompute("   "));
        Assert.Null(NetworkNameDigest.TryCompute(null));
    }

    [Fact]
    public void TheListIsKeptBetweenRuns_AsDigestsAlone()
    {
        string filePath = Path.Combine(directoryPath, "monitoring.json");
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);
        Assert.True(new DnsMonitoringStateStore(filePath).TrySave(state));

        DnsMonitoringState loaded = new DnsMonitoringStateStore(filePath).Load();

        Assert.True(loaded.HasLookedForWifiNetworks);
        Assert.Equal([CafeNetwork], loaded.SeenWifiNetworkDigests);
        Assert.DoesNotContain("Cafe", File.ReadAllText(filePath), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AFileWithAnEntryThatIsNotADigest_IsNotUsed()
    {
        string filePath = Path.Combine(directoryPath, "monitoring.json");
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, WifiOnRouter, CafeNetwork);
        state = state with { SeenWifiNetworkDigests = ["Corner Cafe Guest"] };
        Assert.True(new DnsMonitoringStateStore(filePath).TrySave(state));

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(filePath).Load());
    }

    private static DnsObservation Observe(
        NetworkAdapterDnsConfiguration adapter,
        string? networkNameDigest,
        WindowsConnectivityLevel connectivityLevel,
        AdapterInternetAccess adapterInternetAccess)
    {
        return new DnsObservation(
            StartTime,
            ObservationTrigger.DnsConfigurationChangeSignal,
            new WindowsConnectivityState(connectivityLevel, StartTime),
            [new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter), adapterInternetAccess) { NetworkNameDigest = networkNameDigest }],
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    private static DnsMonitoringStep Watch(
        ref DnsMonitoringState state,
        NetworkAdapterDnsConfiguration adapter,
        string? networkNameDigest,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        AdapterInternetAccess adapterInternetAccess = AdapterInternetAccess.InternetAccess)
    {
        DnsObservation observation = Observe(adapter, networkNameDigest, connectivityLevel, adapterInternetAccess);
        DnsMonitoringStep step = DnsProtectionWatch.Advance(
            state,
            observation,
            DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn),
            wasChangeMadeByDnsGuardian: false,
            isResultOfUsersOwnChange: false);
        state = step.NewState;
        return step;
    }
}
