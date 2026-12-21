using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: secure DNS is never applied unless Windows reports normal
/// Internet access (the captive portal rule); a change is kept only after Windows was
/// watched long enough and still reports Internet access, and is rolled back otherwise;
/// only the approved profile is ever sent to the elevated helper; and an uncertain or
/// failed outcome is never described to the user as success.
/// </summary>
public sealed class DnsChangeCoordinatorTests
{
    // Written as plain numbers on purpose: shortening the watch is a safety decision, and
    // these tests should fail when someone makes it.
    private const int SecondsWatchedBeforeAChangeMayBeKept = 8;
    private const int SecondsWatchedBeforeAChangeIsRolledBack = 30;

    private const string HelperResponseDetail = "Detail text from the helper.";
    private const string LaunchDetail = "Detail text from the launch.";

    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 6, 10, 30, 15, TimeSpan.Zero);
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");

    private static readonly NetworkAdapterHardwareFacts HardwareWifi =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static readonly NetworkAdapterHardwareFacts VpnTunnel =
        new(AdapterInterfaceKind.Tunnel, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);

    /// <summary>Every wait the coordinator asked for. Each completes at once, so "seconds waited" is the number of entries.</summary>
    private readonly List<TimeSpan> requestedWaits = [];

    public static TheoryData<WindowsConnectivityLevel> EveryLevelOtherThanInternetAccess =>
        new(Enum.GetValues<WindowsConnectivityLevel>().Where(level => level != WindowsConnectivityLevel.InternetAccess));

    /// <summary>The three changes a user can ask for, so that a rule can be checked for each of them.</summary>
    private static IReadOnlyList<(string OperationName, Func<DnsChangeCoordinator, Task<DnsChangeResult>> RunAsync)> EveryChangeOperation { get; } =
    [
        ("apply Quad9", coordinator => coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure)),
        ("use automatic DNS", coordinator => coordinator.UseAutomaticDnsAsync()),
        ("restore previous settings", coordinator => coordinator.RestorePreviousSettingsAsync()),
    ];

    private int SecondsWaited => requestedWaits.Count;

    private Task WaitWithoutDelayAsync(TimeSpan duration)
    {
        requestedWaits.Add(duration);
        return Task.CompletedTask;
    }

    private DnsChangeCoordinator CreateCoordinator(
        ScriptedElevatedHelperClient elevatedHelperClient,
        ScriptedWindowsConnectivityMonitor windowsConnectivityMonitor)
    {
        elevatedHelperClient.ReadSecondsWaited = () => SecondsWaited;
        return new DnsChangeCoordinator(elevatedHelperClient, windowsConnectivityMonitor, WaitWithoutDelayAsync);
    }

    private static ScriptedWindowsConnectivityMonitor CreateMonitorAlwaysReporting(WindowsConnectivityLevel connectivityLevel)
    {
        return new ScriptedWindowsConnectivityMonitor(() => connectivityLevel);
    }

    /// <summary>
    /// A monitor whose answer depends on how many seconds the coordinator has waited since
    /// the change. Second 0 is before the change.
    /// </summary>
    private ScriptedWindowsConnectivityMonitor CreateMonitorReportingBySecondsWaited(Func<int, WindowsConnectivityLevel> chooseLevelForSecondsWaited)
    {
        return new ScriptedWindowsConnectivityMonitor(() => chooseLevelForSecondsWaited(SecondsWaited));
    }

    private void AssertEveryWaitWasOneObservationInterval()
    {
        Assert.All(requestedWaits, requestedWait => Assert.Equal(TimeSpan.FromSeconds(1), requestedWait));
    }

    // ---- ApplyProfileAsync: preconditions --------------------------------------------

    [Fact]
    public async Task ApplyingQuad9_NamesTheProfileByIdentifierOnly()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.ApplyApprovedDnsProfile, helperClient.ReceivedRequests[0].Operation);
        Assert.Equal("quad9-secure", helperClient.ReceivedRequests[0].ProfileId);
    }

    [Fact]
    public async Task ApplyingAProfileDnsGuardianDoesNotSet_IsNotStarted_AndTheHelperIsNeverRun()
    {
        // Owner decision 80: DNS Guardian sets Quad9 only. A profile with any other
        // identifier, whatever servers it holds, never reaches the elevated helper.
        DnsProfile otherProfile = DnsProfile.Quad9Secure with
        {
            ProfileId = "home-provider",
            DisplayName = "Home provider",
            Ipv4Resolvers = [IPAddress.Parse("203.0.113.53")],
            Ipv6Resolvers = [],
            DnsOverHttpsTemplate = "https://dns.home-provider.example/dns-query",
        };
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(otherProfile);

        Assert.Equal(DnsChangeOutcome.NotStarted, result.Outcome);
        Assert.Equal(DnsChangeResult.NothingWasChangedTitle, result.Title);
        Assert.Empty(helperClient.ReceivedRequests);
    }

    [Theory]
    [MemberData(nameof(EveryLevelOtherThanInternetAccess))]
    public async Task ApplyingQuad9_WhenWindowsDoesNotReportInternetAccess_IsNotStarted_AndTheHelperIsNeverRun(
        WindowsConnectivityLevel connectivityLevel)
    {
        // The captive portal rule: on a network that still needs a sign-in, encrypted DNS
        // to Quad9 would stop the sign-in page from appearing.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(connectivityLevel));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.NotStarted, result.Outcome);
        Assert.Empty(helperClient.ReceivedRequests);
        Assert.Empty(requestedWaits);
        Assert.Equal(DnsChangeResult.NothingWasChangedTitle, result.Title);
    }

    [Fact]
    public async Task ApplyingWithoutAProfile_IsRefused()
    {
        DnsChangeCoordinator coordinator = CreateCoordinator(
            ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision(),
            CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        await Assert.ThrowsAsync<ArgumentNullException>(() => coordinator.ApplyProfileAsync(null!));
    }

    // ---- ApplyProfileAsync: the request ----------------------------------------------

    [Fact]
    public async Task ApplyingQuad9_WithInternetAccess_SendsOneRequestNamingTheQuad9Profile()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        ElevatedHelperRequest request = Assert.Single(helperClient.ReceivedRequests);
        Assert.Equal(ElevatedHelperOperation.ApplyApprovedDnsProfile, request.Operation);
        Assert.Equal("quad9-secure", request.ProfileId);
        Assert.Equal(ElevatedHelperProtocolConstants.CurrentProtocolVersion, request.ProtocolVersion);
        Assert.NotEqual(Guid.Empty, request.RequestId);
        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(request));
        Assert.True(helperClient.WasGivenADecisionCallback);
    }

    [Fact]
    public async Task EachChange_UsesANewRequestIdentifier()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.NoChangeNeeded);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);
        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(2, helperClient.ReceivedRequests.Count);
        Assert.NotEqual(helperClient.ReceivedRequests[0].RequestId, helperClient.ReceivedRequests[1].RequestId);
    }

    // ---- Watching connectivity after a change ----------------------------------------

    [Fact]
    public async Task WhenWindowsKeepsReportingInternetAccess_TheChangeIsKept_ButOnlyAfterTheMinimumWatchTime()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(SecondsWatchedBeforeAChangeMayBeKept, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Equal(SecondsWatchedBeforeAChangeMayBeKept, SecondsWaited);
        AssertEveryWaitWasOneObservationInterval();
        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
        Assert.Contains("Quad9", result.Title, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWatchTimes_AreTheOnesTheseTestsCountIn()
    {
        Assert.Equal(TimeSpan.FromSeconds(SecondsWatchedBeforeAChangeMayBeKept), DnsChangeCoordinator.MinimumObservationTime);
        Assert.Equal(TimeSpan.FromSeconds(SecondsWatchedBeforeAChangeIsRolledBack), DnsChangeCoordinator.MaximumObservationTime);
        Assert.Equal(TimeSpan.FromSeconds(1), DnsChangeCoordinator.ObservationInterval);
    }

    [Fact]
    public void TheLongestWatch_EndsBeforeTheHelperStopsWaitingForADecision()
    {
        // If the app could still be watching when the helper gives up, a "keep" decision
        // could arrive after the helper already put the previous settings back.
        Assert.True(DnsChangeCoordinator.MaximumObservationTime < ElevatedHelperProtocolConstants.AppDecisionDeadline);
        Assert.True(ElevatedHelperProtocolConstants.AppDecisionDeadline < ElevatedHelperProtocolConstants.HelperDecisionTimeout);
    }

    [Theory]
    [MemberData(nameof(EveryLevelOtherThanInternetAccess))]
    public async Task WhenInternetAccessIsLostAndNeverReturns_TheChangeIsRolledBack_AfterExactlyTheMaximumWatchTime(
        WindowsConnectivityLevel levelAfterTheChange)
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(
            secondsWaited => secondsWaited == 0 ? WindowsConnectivityLevel.InternetAccess : levelAfterTheChange);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.RollBackAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(SecondsWatchedBeforeAChangeIsRolledBack, helperClient.SecondsWaitedWhenDecisionWasMade);
        AssertEveryWaitWasOneObservationInterval();
        Assert.Equal(DnsChangeOutcome.RolledBack, result.Outcome);
        Assert.Contains("previous settings were put back", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(20)]
    // The last moment that still counts.
    [InlineData(30)]
    public async Task WhenInternetAccessIsLostForAWhileAndReturnsBeforeTheMaximum_TheChangeIsKept(int secondWhenInternetAccessReturns)
    {
        // Windows can report "no Internet" for a few seconds after any DNS change while it
        // checks the connection again. That alone must not undo a working change.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(secondsWaited =>
            secondsWaited == 0 || secondsWaited >= secondWhenInternetAccessReturns
                ? WindowsConnectivityLevel.InternetAccess
                : WindowsConnectivityLevel.None);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(secondWhenInternetAccessReturns, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
    }

    [Fact]
    public async Task WhenInternetAccessReturnsBeforeTheMinimumWatchTime_TheChangeIsKeptOnlyOnceTheMinimumIsReached()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(secondsWaited =>
            secondsWaited is 1 or 2 ? WindowsConnectivityLevel.None : WindowsConnectivityLevel.InternetAccess);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(SecondsWatchedBeforeAChangeMayBeKept, helperClient.SecondsWaitedWhenDecisionWasMade);
    }

    [Fact]
    public async Task WhenInternetAccessIsReportedOnlyInTheFirstSeconds_TheChangeIsRolledBack()
    {
        // Windows takes a moment to notice that DNS stopped working, so what it reports
        // in the first seconds after a change is never a reason to keep the change.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(secondsWaited =>
            secondsWaited < SecondsWatchedBeforeAChangeMayBeKept ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.None);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.RollBackAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(SecondsWatchedBeforeAChangeIsRolledBack, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Equal(DnsChangeOutcome.RolledBack, result.Outcome);
    }

    [Fact]
    public async Task WhenTheNetworkTurnsOutToNeedASignIn_TheChangeIsRolledBack()
    {
        // "Constrained" is what Windows reports behind a sign-in page. It is not Internet access.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(secondsWaited =>
            secondsWaited == 0 ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.ConstrainedInternetAccess);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.RollBackAppliedChange, Assert.Single(helperClient.RecordedDecisions));
    }

    [Fact]
    public async Task WhenTheHelperCannotConfirmTheRollBack_TheResultSaysSoPlainly()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision(
            outcomeAfterRollBack: ElevatedHelperOutcome.RollbackFailed);
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(
            secondsWaited => secondsWaited == 0 ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.None);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.RollbackFailed, result.Outcome);
        Assert.Contains("could not confirm", result.Message, StringComparison.Ordinal);
        Assert.Contains("Automatic", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenNoChangeWasNeeded_NothingIsWatched()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.NoChangeNeeded);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.NoChangeNeeded, result.Outcome);
        Assert.Empty(requestedWaits);
        Assert.Empty(helperClient.RecordedDecisions);
    }

    // ---- UseAutomaticDnsAsync --------------------------------------------------------

    [Theory]
    [MemberData(nameof(EveryLevelOtherThanInternetAccess))]
    public async Task UsingAutomaticDns_WithoutInternetAccessBeforehand_RunsTheHelper_AndKeepsTheChangeWithoutWatching(
        WindowsConnectivityLevel connectivityLevel)
    {
        // This is the way out when a sign-in page cannot be reached. There is no working
        // connection to lose, and a roll back would put the user back where they were stuck.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(connectivityLevel));

        DnsChangeResult result = await coordinator.UseAutomaticDnsAsync();

        ElevatedHelperRequest request = Assert.Single(helperClient.ReceivedRequests);
        Assert.Equal(ElevatedHelperOperation.UseAutomaticDns, request.Operation);
        Assert.Null(request.ProfileId);
        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(request));
        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Empty(requestedWaits);
        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
    }

    [Fact]
    public async Task UsingAutomaticDns_WithInternetAccessThatStays_KeepsTheChangeAfterTheMinimumWatchTime()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.UseAutomaticDnsAsync();

        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(SecondsWatchedBeforeAChangeMayBeKept, helperClient.SecondsWaitedWhenDecisionWasMade);
        AssertEveryWaitWasOneObservationInterval();
        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
        // Automatic DNS is not a secure state, and the message must not suggest it is.
        Assert.Contains("not encrypted", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsingAutomaticDns_WithInternetAccessThatIsThenLost_RollsTheChangeBackAfterTheMaximumWatchTime()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(
            secondsWaited => secondsWaited == 0 ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.LocalAccess);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        DnsChangeResult result = await coordinator.UseAutomaticDnsAsync();

        Assert.Equal(ElevatedHelperOperation.RollBackAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(SecondsWatchedBeforeAChangeIsRolledBack, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Equal(DnsChangeOutcome.RolledBack, result.Outcome);
    }

    [Fact]
    public async Task UsingAutomaticDns_WithInternetAccessThatReturnsInTime_KeepsTheChange()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(secondsWaited =>
            secondsWaited is 0 or >= 15 ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.None);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, monitor);

        await coordinator.UseAutomaticDnsAsync();

        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(15, helperClient.SecondsWaitedWhenDecisionWasMade);
    }

    // ---- RestorePreviousSettingsAsync ------------------------------------------------

    [Theory]
    [InlineData(WindowsConnectivityLevel.None)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess)]
    [InlineData(WindowsConnectivityLevel.InternetAccess)]
    public async Task RestoringPreviousSettings_SendsTheRestoreRequestWithoutAProfile_AndWithoutADecisionCallback(
        WindowsConnectivityLevel connectivityLevel)
    {
        // Restoring is itself the undo, so there is no second step to decide, and it must
        // be possible whatever Windows reports about the connection.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.Succeeded);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(connectivityLevel));

        DnsChangeResult result = await coordinator.RestorePreviousSettingsAsync();

        ElevatedHelperRequest request = Assert.Single(helperClient.ReceivedRequests);
        Assert.Equal(ElevatedHelperOperation.RestorePreviousDnsSettings, request.Operation);
        Assert.Null(request.ProfileId);
        Assert.Equal(ElevatedHelperProtocolConstants.CurrentProtocolVersion, request.ProtocolVersion);
        Assert.NotEqual(Guid.Empty, request.RequestId);
        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(request));
        Assert.False(helperClient.WasGivenADecisionCallback);
        Assert.Empty(requestedWaits);
        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
    }

    [Fact]
    public async Task RestoringPreviousSettings_WhenThereAreNone_SaysNothingWasChanged()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.NoChangeNeeded);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.RestorePreviousSettingsAsync();

        Assert.Equal(DnsChangeOutcome.NoChangeNeeded, result.Outcome);
        Assert.Equal(DnsChangeResult.NothingWasChangedTitle, result.Title);
    }

    // ---- From what the helper did to what the user is told ---------------------------

    [Theory]
    [InlineData(ElevatedHelperLaunchStatus.ElevationDeclinedByUser, DnsChangeOutcome.ElevationDeclined)]
    [InlineData(ElevatedHelperLaunchStatus.HelperExecutableMissing, DnsChangeOutcome.Failed)]
    [InlineData(ElevatedHelperLaunchStatus.HelperFailedToStart, DnsChangeOutcome.Failed)]
    // The helper may have changed settings before it went silent, so this is not a plain failure.
    [InlineData(ElevatedHelperLaunchStatus.HelperDidNotRespond, DnsChangeOutcome.OutcomeUnknown)]
    [InlineData(ElevatedHelperLaunchStatus.UnexpectedPeerRejected, DnsChangeOutcome.OutcomeUnknown)]
    public async Task EachWayALaunchCanEndWithoutAResponse_IsReportedAsItsOwnOutcome(
        ElevatedHelperLaunchStatus launchStatus,
        DnsChangeOutcome expectedOutcome)
    {
        foreach ((string operationName, Func<DnsChangeCoordinator, Task<DnsChangeResult>> runAsync) in EveryChangeOperation)
        {
            ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(launchStatus);
            DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

            DnsChangeResult result = await runAsync(coordinator);

            Assert.True(expectedOutcome == result.Outcome, $"'{operationName}' ended as {result.Outcome}, expected {expectedOutcome}.");
        }
    }

    [Fact]
    public async Task EveryLaunchStatus_IsCoveredByTheMappingTests()
    {
        // When a launch status is added, the test above must say what the user is told.
        ElevatedHelperLaunchStatus[] expectedStatuses =
        [
            ElevatedHelperLaunchStatus.HelperResponded,
            ElevatedHelperLaunchStatus.ElevationDeclinedByUser,
            ElevatedHelperLaunchStatus.HelperExecutableMissing,
            ElevatedHelperLaunchStatus.HelperFailedToStart,
            ElevatedHelperLaunchStatus.HelperDidNotRespond,
            ElevatedHelperLaunchStatus.UnexpectedPeerRejected,
        ];
        Assert.Equal(expectedStatuses, Enum.GetValues<ElevatedHelperLaunchStatus>());

        // A status this version does not know is treated as "not known", never as success.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse((ElevatedHelperLaunchStatus)9999);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.RestorePreviousSettingsAsync();

        Assert.Equal(DnsChangeOutcome.OutcomeUnknown, result.Outcome);
    }

    [Fact]
    public async Task ElevationDeclined_SaysNothingWasChanged()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(ElevatedHelperLaunchStatus.ElevationDeclinedByUser);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.ElevationDeclined, result.Outcome);
        Assert.Equal(DnsChangeResult.NothingWasChangedTitle, result.Title);
        Assert.Empty(requestedWaits);
    }

    [Theory]
    [InlineData(ElevatedHelperLaunchStatus.HelperExecutableMissing)]
    [InlineData(ElevatedHelperLaunchStatus.HelperFailedToStart)]
    [InlineData(ElevatedHelperLaunchStatus.HelperDidNotRespond)]
    [InlineData(ElevatedHelperLaunchStatus.UnexpectedPeerRejected)]
    public async Task LaunchThatWentWrong_CarriesTheLaunchDetailForDiagnosis(ElevatedHelperLaunchStatus launchStatus)
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(launchStatus);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.UseAutomaticDnsAsync();

        Assert.Equal(LaunchDetail, result.TechnicalDetail);
    }

    [Fact]
    public async Task LaunchReportedAsRespondedButWithoutAResponse_IsOutcomeUnknown()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(ElevatedHelperLaunchStatus.HelperResponded);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.RestorePreviousSettingsAsync();

        Assert.Equal(DnsChangeOutcome.OutcomeUnknown, result.Outcome);
    }

    [Theory]
    [InlineData(ElevatedHelperOutcome.Succeeded, DnsChangeOutcome.Completed)]
    [InlineData(ElevatedHelperOutcome.NoChangeNeeded, DnsChangeOutcome.NoChangeNeeded)]
    [InlineData(ElevatedHelperOutcome.RolledBack, DnsChangeOutcome.RolledBack)]
    [InlineData(ElevatedHelperOutcome.RollbackFailed, DnsChangeOutcome.RollbackFailed)]
    [InlineData(ElevatedHelperOutcome.Failed, DnsChangeOutcome.Failed)]
    [InlineData(ElevatedHelperOutcome.RejectedInvalidRequest, DnsChangeOutcome.Failed)]
    [InlineData(ElevatedHelperOutcome.RejectedNotElevated, DnsChangeOutcome.Failed)]
    [InlineData(ElevatedHelperOutcome.RejectedUnsafeHelper, DnsChangeOutcome.Failed)]
    [InlineData(ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork, DnsChangeOutcome.Failed)]
    // "Awaiting decision" as the last word means the exchange stopped half way.
    [InlineData(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, DnsChangeOutcome.OutcomeUnknown)]
    [InlineData(ElevatedHelperOutcome.Unknown, DnsChangeOutcome.OutcomeUnknown)]
    [InlineData((ElevatedHelperOutcome)9999, DnsChangeOutcome.OutcomeUnknown)]
    public async Task EachFinalAnswerOfTheHelper_IsReportedAsItsOwnOutcome(ElevatedHelperOutcome helperOutcome, DnsChangeOutcome expectedOutcome)
    {
        foreach ((string operationName, Func<DnsChangeCoordinator, Task<DnsChangeResult>> runAsync) in EveryChangeOperation)
        {
            ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.AnsweringOnce(helperOutcome);
            DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

            DnsChangeResult result = await runAsync(coordinator);

            Assert.True(expectedOutcome == result.Outcome, $"'{operationName}' ended as {result.Outcome}, expected {expectedOutcome}.");
            Assert.Equal(HelperResponseDetail, result.TechnicalDetail);
            Assert.False(string.IsNullOrWhiteSpace(result.Message), $"'{operationName}' gave no message.");
        }
    }

    [Fact]
    public async Task ARestoreThatWaitsForTheOtherNetwork_SaysOnlyWhatIsKnown()
    {
        // Review of this change: the saved entry may come from any change on that network,
        // and the helper's count of what it put back is not known to the app.
        DnsChangeCoordinator coordinator = CreateCoordinator(
            ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork),
            CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.RestorePreviousSettingsAsync();

        Assert.Equal(
            "The saved setting belongs to a different Wi-Fi network than the one you are connected to now, so this network was not changed. Connect to that network and choose Restore previous settings again.",
            result.Message);
    }

    [Fact]
    public async Task ARestoreThatWaitsForANamedNetwork_NamesIt()
    {
        // The captain's choice on the review: name the network, looked up in Windows' saved ones.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork, waitingForNetworkName: "Home 5G");
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.RestorePreviousSettingsAsync();

        Assert.Equal(
            "The saved setting belongs to the Wi-Fi network \u201cHome 5G\u201d, not the one you are connected to now, so this network was not changed. Connect to \u201cHome 5G\u201d and choose Restore previous settings again.",
            result.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Line one\nline two")]
    [InlineData("A name that is much too long to be a Wi-Fi network name, so it is not shown at all, ever")]
    public void ANameThatIsEmptyLongOrHoldsControlCharacters_IsNotShown(string waitingForNetworkName)
    {
        Assert.Contains("that network", DnsChangeCoordinator.DescribeRestoreWaitingForTheOtherNetwork(waitingForNetworkName), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryHelperOutcome_IsCoveredByTheMappingTest()
    {
        // When an outcome is added, the test above must say what the user is told.
        ElevatedHelperOutcome[] expectedOutcomes =
        [
            ElevatedHelperOutcome.Unknown,
            ElevatedHelperOutcome.Succeeded,
            ElevatedHelperOutcome.RejectedInvalidRequest,
            ElevatedHelperOutcome.RejectedNotElevated,
            ElevatedHelperOutcome.Failed,
            ElevatedHelperOutcome.ChangeAppliedAwaitingDecision,
            ElevatedHelperOutcome.NoChangeNeeded,
            ElevatedHelperOutcome.RolledBack,
            ElevatedHelperOutcome.RollbackFailed,
            ElevatedHelperOutcome.RejectedUnsafeHelper,
            ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork,
        ];

        Assert.Equal(expectedOutcomes, Enum.GetValues<ElevatedHelperOutcome>());
    }

    [Fact]
    public async Task TheSuccessMessage_IsNeverGivenForAnythingButSuccess()
    {
        // The product must never turn uncertainty or failure into success. Every way a
        // change can end other than "Succeeded" is tried for each of the three changes.
        foreach ((string operationName, Func<DnsChangeCoordinator, Task<DnsChangeResult>> runAsync) in EveryChangeOperation)
        {
            DnsChangeResult successResult = await runAsync(CreateCoordinator(
                ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.Succeeded),
                CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess)));
            Assert.Equal(DnsChangeOutcome.Completed, successResult.Outcome);

            List<(string Description, ScriptedElevatedHelperClient HelperClient)> endingsOtherThanSuccess = [];
            foreach (ElevatedHelperOutcome helperOutcome in Enum.GetValues<ElevatedHelperOutcome>().Append((ElevatedHelperOutcome)9999))
            {
                if (helperOutcome == ElevatedHelperOutcome.Succeeded)
                {
                    continue;
                }

                endingsOtherThanSuccess.Add(($"only answer {helperOutcome}", ScriptedElevatedHelperClient.AnsweringOnce(helperOutcome)));
                endingsOtherThanSuccess.Add((
                    $"answer {helperOutcome} after the decision",
                    ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision(outcomeAfterKeep: helperOutcome, outcomeAfterRollBack: helperOutcome)));
            }

            foreach (ElevatedHelperLaunchStatus launchStatus in Enum.GetValues<ElevatedHelperLaunchStatus>().Append((ElevatedHelperLaunchStatus)9999))
            {
                endingsOtherThanSuccess.Add(($"launch ended as {launchStatus}", ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(launchStatus)));
            }

            foreach ((string description, ScriptedElevatedHelperClient helperClient) in endingsOtherThanSuccess)
            {
                DnsChangeResult result = await runAsync(CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess)));

                Assert.True(result.Outcome != DnsChangeOutcome.Completed, $"'{operationName}', {description}: reported as Completed.");
                Assert.True(result.Title != successResult.Title, $"'{operationName}', {description}: the success title was shown.");
            }
        }
    }

    [Fact]
    public async Task WhenTheOutcomeIsNotKnown_TheUserIsToldHowToGetBackToAWorkingState()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(ElevatedHelperLaunchStatus.HelperDidNotRespond);
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.OutcomeUnknown, result.Outcome);
        Assert.Contains("could not confirm", result.Title, StringComparison.Ordinal);
        Assert.Contains("Restore previous settings", result.Message, StringComparison.Ordinal);
        Assert.Contains("Use Windows Defaults", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Coordinator_WithoutItsCollaborators_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => new DnsChangeCoordinator(null!, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess)));
        Assert.Throws<ArgumentNullException>(() => new DnsChangeCoordinator(ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.Succeeded), null!));
    }

    // ---- The result card: titles, severities, and what Windows reports afterwards ------

    [Fact]
    public async Task AChangeThatIsKept_IsInformational_NeverShownAsASuccessMark()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeResultSeverity.Informational, result.Severity);
        Assert.Equal("Quad9 is set on your Wi-Fi and Ethernet connections", result.Title);
        Assert.Equal("Internet access works. Your previous settings are saved. This Windows setting stays if DNS Guardian is closed or removed.", result.Message);
    }

    [Fact]
    public async Task AChangeThatIsUndone_IsAWarning_AndNamesTheProvider()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(
            secondsWaited => secondsWaited == 0 ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.None);

        DnsChangeResult result = await CreateCoordinator(helperClient, monitor).ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeResultSeverity.Warning, result.Severity);
        Assert.Equal("The change was undone", result.Title);
        Assert.Equal("Windows stopped reporting Internet access after Quad9 was set, so your previous settings were put back.", result.Message);
    }

    [Fact]
    public async Task OnlyAResultThatLeavesTheSettingsUnknown_IsAnError()
    {
        ScriptedElevatedHelperClient rollBackNotConfirmed = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision(
            outcomeAfterRollBack: ElevatedHelperOutcome.RollbackFailed);
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(
            secondsWaited => secondsWaited == 0 ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.None);

        DnsChangeResult rollBackResult = await CreateCoordinator(rollBackNotConfirmed, monitor).ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeResultSeverity.Error, rollBackResult.Severity);
        Assert.Equal("Your previous settings may not be back", rollBackResult.Title);
        Assert.Equal(DnsChangeResultSeverity.Error, DnsChangeResult.CreateOutcomeUnknown(null).Severity);
        Assert.Equal("DNS Guardian could not confirm what happened", DnsChangeResult.CreateOutcomeUnknown(null).Title);
    }

    [Fact]
    public async Task TheAppIsTold_WhenTheChangeIsAppliedAndTheWatchBegins()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        DnsChangeCoordinator coordinator = CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess));
        int timesToldForProfile = 0;
        int timesToldForAutomaticDns = 0;

        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure, () => timesToldForProfile++);
        await coordinator.UseAutomaticDnsAsync(() => timesToldForAutomaticDns++);

        Assert.Equal(1, timesToldForProfile);
        Assert.Equal(1, timesToldForAutomaticDns);
    }

    [Fact]
    public async Task TheAppIsNotToldOfAWatch_WhenNothingWasApplied()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(ElevatedHelperLaunchStatus.ElevationDeclinedByUser);
        int timesTold = 0;

        DnsChangeResult result = await CreateCoordinator(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess))
            .ApplyProfileAsync(DnsProfile.Quad9Secure, () => timesTold++);

        Assert.Equal(0, timesTold);
        Assert.Equal("You declined the Windows prompt.", result.Message);
    }

    [Fact]
    public void AfterAChangeWindowsShows_TheResultNamesTheConnections()
    {
        DnsChangeResult resultFromCoordinator = new(DnsChangeOutcome.Completed, DnsChangeResultSeverity.Informational, "Quad9 is set on your Wi-Fi and Ethernet connections", "Kept.", null);
        DnsObservation observation = CreateObservation(
            CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi),
            CreateAdapterSetToQuad9("Ethernet", TestAdapters.HardwareEthernet));

        DnsChangeResult result = DnsChangeResultDescriber.DescribeProfileAfterChange(resultFromCoordinator, DnsProfile.Quad9Secure, observation);

        Assert.Equal("Quad9 is set on Wi-Fi and Ethernet", result.Title);
        Assert.Equal(DnsChangeResultSeverity.Informational, result.Severity);
        Assert.Equal("Kept.", result.Message);
    }

    [Fact]
    public void AfterAChangeWindowsDoesNotShow_TheResultIsAWarningThatSaysSo()
    {
        DnsChangeResult resultFromCoordinator = new(DnsChangeOutcome.Completed, DnsChangeResultSeverity.Informational, "Quad9 is set on your Wi-Fi and Ethernet connections", "Kept.", null);
        NetworkAdapterDnsConfiguration adapterStillOnRouter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [RouterAddress]);

        DnsChangeResult result = DnsChangeResultDescriber.DescribeProfileAfterChange(resultFromCoordinator, DnsProfile.Quad9Secure, CreateObservation(adapterStillOnRouter));

        Assert.Equal(DnsChangeResultSeverity.Warning, result.Severity);
        Assert.Equal("The change was made, but could not be confirmed", result.Title);
        Assert.Equal("Windows does not report Quad9 with encryption on Ethernet. The state on Home is what Windows reports now.", result.Message);
        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
    }

    [Fact]
    public void WhenTheProviderWasAlreadySet_AndWindowsShowsIt_TheResultIsKeptAsItIs()
    {
        DnsChangeResult alreadySet = new(DnsChangeOutcome.NoChangeNeeded, DnsChangeResultSeverity.Informational, DnsChangeResult.NothingWasChangedTitle, "Your Wi-Fi and Ethernet connections were already set to Quad9.", null);

        Assert.Same(
            alreadySet,
            DnsChangeResultDescriber.DescribeProfileAfterChange(alreadySet, DnsProfile.Quad9Secure, CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi))));
    }

    [Fact]
    public void WhenTheProviderWasAlreadySet_ButWindowsDoesNotShowIt_TheResultIsAWarningThatSaysSo()
    {
        DnsChangeResult alreadySet = new(DnsChangeOutcome.NoChangeNeeded, DnsChangeResultSeverity.Informational, DnsChangeResult.NothingWasChangedTitle, "Your Wi-Fi and Ethernet connections were already set to Quad9.", null);
        NetworkAdapterDnsConfiguration adapterStillOnRouter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [RouterAddress]);

        DnsChangeResult result = DnsChangeResultDescriber.DescribeProfileAfterChange(alreadySet, DnsProfile.Quad9Secure, CreateObservation(adapterStillOnRouter));

        Assert.Equal(DnsChangeResultSeverity.Warning, result.Severity);
        Assert.Equal("Nothing was changed, but Quad9 could not be confirmed", result.Title);
        Assert.Equal("Windows does not report Quad9 with encryption on Ethernet. The state on Home is what Windows reports now.", result.Message);
        Assert.Equal(DnsChangeOutcome.NoChangeNeeded, result.Outcome);
    }

    [Fact]
    public void AResultThatChangedNothing_IsNotCheckedAgainstWindows()
    {
        DnsChangeResult declined = new(DnsChangeOutcome.ElevationDeclined, DnsChangeResultSeverity.Informational, DnsChangeResult.NothingWasChangedTitle, "You declined the Windows prompt.", null);

        Assert.Same(declined, DnsChangeResultDescriber.DescribeProfileAfterChange(declined, DnsProfile.Quad9Secure, CreateObservation()));
    }

    [Fact]
    public void WithoutAConnectionToName_TheWordsFallBackToAllManagedConnections()
    {
        Assert.Equal("your Wi-Fi and Ethernet connections", DnsChangeResultDescriber.DescribeConnections(CreateObservation()));
        Assert.Equal("Checking that the Internet still works", DnsChangeResultDescriber.CheckingInternetStillWorks.Title);
        Assert.Equal("Less than a minute. If it stops, your previous settings are put back.", DnsChangeResultDescriber.CheckingInternetStillWorks.Message);
    }

    // ---- FindProfileVerificationProblem ----------------------------------------------

    [Fact]
    public void WhenEveryConnectionUsesOnlyQuad9WithRequiredEncryption_NoProblemIsFound()
    {
        DnsObservation observation = CreateObservation(
            CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi),
            CreateAdapterSetToQuad9("Ethernet", TestAdapters.HardwareEthernet));

        Assert.Null(DnsChangeCoordinator.FindProfileVerificationProblem(observation, DnsProfile.Quad9Secure));
    }

    [Fact]
    public void WhenAConnectionUsesOnlyTheIpv4Quad9ServersWithRequiredEncryption_NoProblemIsFound()
    {
        IReadOnlyList<IPAddress> quad9Ipv4Servers = DnsProfile.Quad9Secure.Ipv4Resolvers;
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: quad9Ipv4Servers,
            dnsOverHttpsServerSettings: CreateQuad9DnsOverHttpsSettings(quad9Ipv4Servers, allowsFallbackToPlaintext: false),
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        Assert.Null(DnsChangeCoordinator.FindProfileVerificationProblem(CreateObservation(adapter), DnsProfile.Quad9Secure));
    }

    [Fact]
    public void WhenOneConnectionIsStillOnTheRouterAddress_TheProblemNamesThatConnection()
    {
        NetworkAdapterDnsConfiguration adapterStillOnRouter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Office Ethernet",
            ipv4DnsServers: [RouterAddress]);
        DnsObservation observation = CreateObservation(CreateAdapterSetToQuad9("Home Wi-Fi", HardwareWifi), adapterStillOnRouter);

        string? problem = DnsChangeCoordinator.FindProfileVerificationProblem(observation, DnsProfile.Quad9Secure);

        Assert.NotNull(problem);
        Assert.Contains("on Office Ethernet.", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("Home Wi-Fi", problem, StringComparison.Ordinal);
        Assert.Contains("Quad9", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenAConnectionHasARouterAddressNextToTheQuad9Servers_AProblemIsFound()
    {
        // One server outside the profile is enough: Windows may send lookups to it.
        List<IPAddress> ipv4Servers = [.. DnsProfile.Quad9Secure.Ipv4Resolvers, RouterAddress];
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            HardwareWifi,
            displayName: "Wi-Fi",
            ipv4DnsServers: ipv4Servers,
            dnsOverHttpsServerSettings: CreateQuad9DnsOverHttpsSettings(ipv4Servers, allowsFallbackToPlaintext: false));

        Assert.NotNull(DnsChangeCoordinator.FindProfileVerificationProblem(CreateObservation(adapter), DnsProfile.Quad9Secure));
    }

    [Fact]
    public void WhenTheQuad9ServersAllowFallbackToUnencryptedDns_AProblemIsFound()
    {
        // The right servers are not enough: with fallback allowed, lookups may leave unencrypted.
        DnsObservation observation = CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi, allowsFallbackToPlaintext: true));

        string? problem = DnsChangeCoordinator.FindProfileVerificationProblem(observation, DnsProfile.Quad9Secure);

        Assert.NotNull(problem);
        Assert.Contains("on Wi-Fi.", problem, StringComparison.Ordinal);
        Assert.Contains("encryption", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenTheQuad9ServersHaveNoEncryptionSettingAtAll_AProblemIsFound()
    {
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            HardwareWifi,
            displayName: "Wi-Fi",
            ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
            ipv6DnsServers: DnsProfile.Quad9Secure.Ipv6Resolvers);

        Assert.NotNull(DnsChangeCoordinator.FindProfileVerificationProblem(CreateObservation(adapter), DnsProfile.Quad9Secure));
    }

    [Fact]
    public void WhenOnlyOneQuad9ServerAllowsFallback_AProblemIsFound()
    {
        List<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings =
        [
            .. CreateQuad9DnsOverHttpsSettings(DnsProfile.Quad9Secure.Ipv4Resolvers, allowsFallbackToPlaintext: false),
            .. CreateQuad9DnsOverHttpsSettings(DnsProfile.Quad9Secure.Ipv6Resolvers, allowsFallbackToPlaintext: true),
        ];
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            HardwareWifi,
            displayName: "Wi-Fi",
            ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
            ipv6DnsServers: DnsProfile.Quad9Secure.Ipv6Resolvers,
            dnsOverHttpsServerSettings: dnsOverHttpsServerSettings);

        Assert.NotNull(DnsChangeCoordinator.FindProfileVerificationProblem(CreateObservation(adapter), DnsProfile.Quad9Secure));
    }

    [Fact]
    public void WhenAConnectionReportsNoDnsServers_AProblemIsFound()
    {
        NetworkAdapterDnsConfiguration adapterWithoutServers = TestAdapters.Create(isOperational: true, HardwareWifi, displayName: "Wi-Fi");

        Assert.NotNull(DnsChangeCoordinator.FindProfileVerificationProblem(CreateObservation(adapterWithoutServers), DnsProfile.Quad9Secure));
    }

    [Fact]
    public void WhenThereIsNoActiveWifiOrEthernetConnection_AProblemIsFound()
    {
        // Nothing to check is not the same as checked and fine.
        NetworkAdapterDnsConfiguration disconnectedAdapter = TestAdapters.Create(
            isOperational: false,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
            dnsOverHttpsServerSettings: CreateQuad9DnsOverHttpsSettings(DnsProfile.Quad9Secure.Ipv4Resolvers, allowsFallbackToPlaintext: false));

        string? problemWithDisconnectedAdapter = DnsChangeCoordinator.FindProfileVerificationProblem(CreateObservation(disconnectedAdapter), DnsProfile.Quad9Secure);
        string? problemWithNoAdapters = DnsChangeCoordinator.FindProfileVerificationProblem(CreateObservation(), DnsProfile.Quad9Secure);

        Assert.NotNull(problemWithDisconnectedAdapter);
        Assert.Contains("no active Wi-Fi or Ethernet connection", problemWithDisconnectedAdapter, StringComparison.Ordinal);
        Assert.NotNull(problemWithNoAdapters);
        Assert.Contains("no active Wi-Fi or Ethernet connection", problemWithNoAdapters, StringComparison.Ordinal);
    }

    [Fact]
    public void AVpnAdapterWithOtherDnsServers_DoesNotCauseAProblem()
    {
        // DNS Guardian leaves VPN adapters alone, so what a VPN uses says nothing about
        // whether the change to the user's own connections worked.
        NetworkAdapterDnsConfiguration vpnAdapter = TestAdapters.Create(
            isOperational: true,
            VpnTunnel,
            displayName: "Work VPN",
            ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]);
        NetworkAdapterDnsConfiguration virtualAdapter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "vEthernet (WSL)",
            ipv4DnsServers: [IPAddress.Parse("172.20.0.1")]);
        DnsObservation observation = CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi), vpnAdapter, virtualAdapter);

        Assert.Null(DnsChangeCoordinator.FindProfileVerificationProblem(observation, DnsProfile.Quad9Secure));
    }

    [Fact]
    public void FindProfileVerificationProblem_WithoutAnObservationOrAProfile_IsRefused()
    {
        DnsObservation observation = CreateObservation();

        Assert.Throws<ArgumentNullException>(() => DnsChangeCoordinator.FindProfileVerificationProblem(null!, DnsProfile.Quad9Secure));
        Assert.Throws<ArgumentNullException>(() => DnsChangeCoordinator.FindProfileVerificationProblem(observation, null!));
    }

    private static List<DnsOverHttpsServerSetting> CreateQuad9DnsOverHttpsSettings(IEnumerable<IPAddress> serverAddresses, bool allowsFallbackToPlaintext)
    {
        return serverAddresses
            .Select(serverAddress => new DnsOverHttpsServerSetting(
                serverAddress,
                DnsProfile.Quad9Secure.DnsOverHttpsTemplate,
                UsesWindowsKnownServerTemplate: false,
                allowsFallbackToPlaintext))
            .ToList();
    }

    // ---- DnsChangeOffers: nothing is offered that would change nothing ----------------

    [Fact]
    public void AProfileIsInUse_OnlyWhenEveryConnectionHasExactlyItsServersWithEncryptionRequired()
    {
        DnsObservation everywhere = CreateObservation(
            CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi),
            CreateAdapterSetToQuad9("Ethernet", TestAdapters.HardwareEthernet));

        Assert.True(DnsChangeOffers.IsProfileInUse(everywhere, DnsProfile.Quad9Secure));
        Assert.False(DnsChangeOffers.IsProfileInUse(everywhere, DnsProfile.Quad9WithoutMalwareBlocking));
        Assert.False(DnsChangeOffers.IsAutomaticDnsInUse(everywhere));
    }

    [Fact]
    public void AProfileIsNotInUse_WithFallback_OnOneConnectionOnly_WithSomeOfItsServers_OrWithNoConnection()
    {
        NetworkAdapterDnsConfiguration adapterOnRouter = TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [RouterAddress]);
        NetworkAdapterDnsConfiguration adapterWithIpv4ServersOnly = TestAdapters.Create(
            isOperational: true,
            HardwareWifi,
            "Wi-Fi",
            ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
            dnsOverHttpsServerSettings: CreateQuad9DnsOverHttpsSettings(DnsProfile.Quad9Secure.Ipv4Resolvers, allowsFallbackToPlaintext: false),
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        Assert.False(DnsChangeOffers.IsProfileInUse(CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi, allowsFallbackToPlaintext: true)), DnsProfile.Quad9Secure));
        Assert.False(DnsChangeOffers.IsProfileInUse(CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi), adapterOnRouter), DnsProfile.Quad9Secure));

        // The helper would still add the IPv6 servers, so the button stays.
        Assert.False(DnsChangeOffers.IsProfileInUse(CreateObservation(adapterWithIpv4ServersOnly), DnsProfile.Quad9Secure));
        Assert.False(DnsChangeOffers.IsProfileInUse(CreateObservation(), DnsProfile.Quad9Secure));

        // Nor when Windows reports an IPv6 side for the connection: the servers are missing there.
        NetworkAdapterDnsConfiguration withBothFamilies = adapterWithIpv4ServersOnly with { Ipv4InterfaceMetric = 25, Ipv6InterfaceMetric = 25 };
        Assert.False(DnsChangeOffers.IsProfileInUse(CreateObservation(withBothFamilies), DnsProfile.Quad9Secure));

        // And Home's card and the page say the same as the button. Seen on build
        // 0.1.1147.0 with only Quad9's IPv4 servers typed in Windows Settings, on a
        // network that gives no IPv6 DNS server: the row read "In use" with no button.
        foreach (NetworkAdapterDnsConfiguration connection in (NetworkAdapterDnsConfiguration[])[withBothFamilies, adapterWithIpv4ServersOnly])
        {
            Assert.Equal(
                new DnsSettingInUse(DnsSettingKind.ProviderSetInWindows, "Quad9, set in Windows"),
                DnsSettingDescriber.Describe(CreateObservation(connection), DnsGuardian.Core.Evaluation.DnsProvider.BuiltIn));
        }
    }

    [Fact]
    public void AProfileIsInUse_OnAConnectionWithIpv6SwitchedOff_WithItsIpv4ServersOnly()
    {
        // Seen on build 0.1.1145.0 on a PC whose Ethernet has IPv6 switched off: after
        // Use Quad9 the page still offered Use Quad9, and Home said "Quad9, set in Windows".
        NetworkAdapterDnsConfiguration ethernetWithoutIpv6 = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            "Ethernet 2",
            ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
            dnsOverHttpsServerSettings: CreateQuad9DnsOverHttpsSettings(DnsProfile.Quad9Secure.Ipv4Resolvers, allowsFallbackToPlaintext: false),
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25, Ipv6InterfaceMetric = null };
        DnsObservation observation = CreateObservation(ethernetWithoutIpv6);

        Assert.True(DnsChangeOffers.IsProfileInUse(observation, DnsProfile.Quad9Secure));
        Assert.False(DnsChangeOffers.IsProfileInUse(observation, DnsProfile.Quad9WithoutMalwareBlocking));
        Assert.Equal("Quad9", DnsSettingDescriber.Describe(observation, DnsGuardian.Core.Evaluation.DnsProvider.BuiltIn).Name);
    }

    [Fact]
    public void AutomaticDnsIsInUse_OnlyWhenNoConnectionHasServersSetByHandOrEncryptionSettings()
    {
        NetworkAdapterDnsConfiguration adapterOnRouter = TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [RouterAddress]);
        NetworkAdapterDnsConfiguration adapterOnRouterWithLeftOverEncryptionSettings = TestAdapters.Create(
            isOperational: true,
            HardwareWifi,
            "Wi-Fi",
            ipv4DnsServers: [RouterAddress],
            dnsOverHttpsServerSettings: CreateQuad9DnsOverHttpsSettings(DnsProfile.Quad9Secure.Ipv4Resolvers, allowsFallbackToPlaintext: false));

        Assert.True(DnsChangeOffers.IsAutomaticDnsInUse(CreateObservation(adapterOnRouter)));
        Assert.False(DnsChangeOffers.IsAutomaticDnsInUse(CreateObservation(adapterOnRouter, CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi))));

        // The helper would still remove these settings, so the button stays.
        Assert.False(DnsChangeOffers.IsAutomaticDnsInUse(CreateObservation(adapterOnRouterWithLeftOverEncryptionSettings)));
        Assert.False(DnsChangeOffers.IsAutomaticDnsInUse(CreateObservation()));
    }

    [Fact]
    public void RestoreIsOffered_ExactlyWhileTheAppsNoteOfAKeptChangeStands()
    {
        DnsObservation afterChange = CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi));

        // A fresh PC, a declined prompt, a failure, a change that was put back: no note, no offer.
        Assert.False(DnsChangeOffers.ShouldOfferRestore(null));
        Assert.Null(KeptDnsChange.AfterOwnChange(null, DnsChangeOutcome.ElevationDeclined, wasRestore: false, afterChange));
        Assert.Null(KeptDnsChange.AfterOwnChange(null, DnsChangeOutcome.Failed, wasRestore: false, afterChange));
        Assert.Null(KeptDnsChange.AfterOwnChange(null, DnsChangeOutcome.RolledBack, wasRestore: false, afterChange));
        Assert.Null(KeptDnsChange.AfterOwnChange(null, DnsChangeOutcome.NoChangeNeeded, wasRestore: false, afterChange));

        // A change that was made and kept: a note that names the connections changed.
        KeptDnsChange? keptChange = KeptDnsChange.AfterOwnChange(null, DnsChangeOutcome.Completed, wasRestore: false, afterChange);
        Assert.NotNull(keptChange);
        Assert.Equal([afterChange.Adapters[0].Configuration.AdapterId], keptChange.AdapterIds);
        Assert.True(DnsChangeOffers.ShouldOfferRestore(keptChange));

        // A later change that was declined or put back leaves the kept one restorable.
        Assert.Same(keptChange, KeptDnsChange.AfterOwnChange(keptChange, DnsChangeOutcome.ElevationDeclined, wasRestore: false, afterChange));
        Assert.Same(keptChange, KeptDnsChange.AfterOwnChange(keptChange, DnsChangeOutcome.RolledBack, wasRestore: false, afterChange));

        // A restore uses it up, and so does the helper's answer that there was nothing to restore.
        Assert.Null(KeptDnsChange.AfterOwnChange(keptChange, DnsChangeOutcome.Completed, wasRestore: true, afterChange));
        Assert.Null(KeptDnsChange.AfterOwnChange(keptChange, DnsChangeOutcome.NoChangeNeeded, wasRestore: true, afterChange));
        Assert.Same(keptChange, KeptDnsChange.AfterOwnChange(keptChange, DnsChangeOutcome.ElevationDeclined, wasRestore: true, afterChange));
    }

    [Fact]
    public void TheNoteIsDropped_OnlyWhenSomethingElseChangesAConnectionDnsGuardianChanged()
    {
        DnsObservation observation = CreateObservation(
            CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi),
            CreateAdapterSetToQuad9("Phone", TestAdapters.HardwareEthernet));
        RecordedAdapterDnsConfiguration wifi = RecordedAdapterDnsConfiguration.FromObservedAdapter(observation.Adapters[0]);
        RecordedAdapterDnsConfiguration otherAdapter = RecordedAdapterDnsConfiguration.FromObservedAdapter(observation.Adapters[1]);
        KeptDnsChange keptChange = new(ObservationTime, [wifi.AdapterId]);

        DnsConfigurationChangeEvent Change(RecordedAdapterDnsConfiguration? before, RecordedAdapterDnsConfiguration after, DnsChangeAttribution attribution)
        {
            return new DnsConfigurationChangeEvent(ObservationTime, before, after, ObservationTrigger.DnsConfigurationChangeSignal, attribution);
        }

        // Someone set other servers on Wi-Fi in Windows Settings: the saved settings are
        // from before DNS Guardian's change, not from before theirs.
        RecordedAdapterDnsConfiguration wifiSetToSomethingElse = wifi with
        {
            Ipv4Servers = [new RecordedDnsServer("1.1.1.1", DnsServerEncryptionConfiguration.NotConfigured, null)],
            Ipv6Servers = [],
        };
        Assert.Null(KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifi, wifiSetToSomethingElse, DnsChangeAttribution.Unknown)]));
        Assert.Null(KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifiSetToSomethingElse, wifi, DnsChangeAttribution.Unknown)]));

        // The same servers with the encryption no longer required is not the choice any more.
        RecordedAdapterDnsConfiguration wifiWithFallback = wifi with
        {
            Ipv4Servers = wifi.Ipv4Servers.Select(server => server with { EncryptionConfiguration = DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback }).ToList(),
        };
        Assert.Null(KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifi, wifiWithFallback, DnsChangeAttribution.Unknown)]));

        // Issue 34: Use Quad9 with IPv6 switched off for the connection, then IPv6
        // switched on in Windows. Windows now lists Quad9's IPv6 servers, which the helper
        // had stored. The connection holds the same choice as before, so the way back stays.
        RecordedAdapterDnsConfiguration wifiWithoutIpv6 = wifi with { Ipv6Servers = [] };
        Assert.Same(DnsProfile.Quad9Secure, DnsSettingDescriber.FindChoiceItHolds(wifiWithoutIpv6));
        Assert.Same(DnsProfile.Quad9Secure, DnsSettingDescriber.FindChoiceItHolds(wifi));
        Assert.Same(keptChange, KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifiWithoutIpv6, wifi, DnsChangeAttribution.Unknown)]));
        Assert.Same(keptChange, KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifi, wifiWithoutIpv6, DnsChangeAttribution.Unknown)]));

        // Not the same choice: Quad9's servers reached through another DNS over HTTPS
        // address, some of a family's servers only, or the other choice's servers.
        RecordedAdapterDnsConfiguration wifiThroughAnotherAddress = wifi with
        {
            Ipv4Servers = wifi.Ipv4Servers.Select(server => server with { DnsOverHttpsTemplate = "https://dns.example/dns-query" }).ToList(),
        };
        Assert.Null(DnsSettingDescriber.FindChoiceItHolds(wifiThroughAnotherAddress));
        Assert.Null(DnsSettingDescriber.FindChoiceItHolds(wifi with { Ipv6Servers = wifi.Ipv6Servers.Take(1).ToList() }));
        Assert.Null(DnsSettingDescriber.FindChoiceItHolds(wifi with { Ipv4Servers = [], Ipv6Servers = [] }));
        Assert.Null(KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifi, wifiThroughAnotherAddress, DnsChangeAttribution.Unknown)]));

        // A change on another adapter, a new adapter (a VPN, a tethered phone), a network
        // supplying other servers, and DNS Guardian's own changes do not hide the row.
        Assert.Same(keptChange, KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(otherAdapter, otherAdapter, DnsChangeAttribution.Unknown)]));
        Assert.Same(keptChange, KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(null, otherAdapter, DnsChangeAttribution.Unknown)]));
        Assert.Same(keptChange, KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifi, wifi, DnsChangeAttribution.NetworkContext)]));
        Assert.Same(keptChange, KeptDnsChange.AfterChangesWereNoticed(keptChange, [Change(wifi, wifi, DnsChangeAttribution.DnsGuardian)]));
        Assert.Same(keptChange, KeptDnsChange.AfterChangesWereNoticed(keptChange, []));
        Assert.Null(KeptDnsChange.AfterChangesWereNoticed(null, [Change(wifi, wifi, DnsChangeAttribution.DnsGuardian)]));
    }

    [Fact]
    public void AfterAnUpgrade_TheNoteStartsFromTheHistory_WhenItsNewestEntriesAreDnsGuardiansOwn()
    {
        Assert.Null(KeptDnsChange.StartFromHistory([]));
        Assert.Null(KeptDnsChange.StartFromHistory([CreateChangeEvent(DnsChangeAttribution.DnsGuardian), CreateChangeEvent(DnsChangeAttribution.Unknown)]));

        DnsConfigurationChangeEvent ownChange = CreateChangeEvent(DnsChangeAttribution.DnsGuardian);
        KeptDnsChange? started = KeptDnsChange.StartFromHistory([CreateChangeEvent(DnsChangeAttribution.Unknown), ownChange]);

        Assert.NotNull(started);
        Assert.Equal([ownChange.NewConfiguration.AdapterId], started.AdapterIds);
    }

    [Fact]
    public void AChangeThatWasPutBack_GetsOneEntryInTheHistory_InTheResultCardsWords()
    {
        DnsObservation afterPutBack = CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi));

        DnsMonitoringState state = DnsMonitoringState.Empty.WithChangeThatWasPutBack(afterPutBack);

        DnsConfigurationChangeEvent entry = Assert.Single(state.RecentChanges);
        Assert.Equal(DnsChangeAttribution.DnsGuardianPutBack, entry.Attribution);

        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(entry, DnsGuardian.Core.Evaluation.DnsProvider.BuiltIn, isOrganizationLikely: false);
        Assert.Equal("The change was undone", row.Headline);
        Assert.Equal("Wi-Fi · put back by DNS Guardian", row.ConnectionAndOrigin);
        Assert.Null(row.AddressesBefore);
        Assert.StartsWith("The change was undone, Wi-Fi, put back by DNS Guardian. To ", row.SpokenSentence, StringComparison.Ordinal);

        Assert.EndsWith(
            ", Wi-Fi, made by DNS Guardian and put back.",
            DnsGuardian.Core.Home.HomeDescriber.DescribeLastChange(entry, ObservationTime, System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal);

        // The connection went away, as with a cable pulled, which is often why the change
        // was put back: the entry names it from before the change.
        DnsObservation beforeChange = CreateObservation(TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [RouterAddress]));
        DnsConfigurationChangeEvent entryWithoutConnection = Assert.Single(
            DnsMonitoringState.Empty.WithChangeThatWasPutBack(CreateObservation(), beforeChange).RecentChanges);
        Assert.Equal(DnsChangeAttribution.DnsGuardianPutBack, entryWithoutConnection.Attribution);
        Assert.Equal("Ethernet", entryWithoutConnection.NewConfiguration.AdapterDisplayName);
        Assert.Equal(CreateObservation().ObservedAtUtc, entryWithoutConnection.ObservedAtUtc);

        // With no connection to name, before or after, there is nothing to record.
        Assert.Empty(DnsMonitoringState.Empty.WithChangeThatWasPutBack(CreateObservation()).RecentChanges);
        Assert.Empty(DnsMonitoringState.Empty.WithChangeThatWasPutBack(CreateObservation(), CreateObservation()).RecentChanges);
    }

    // ---- A change the app was ended during (acceptance run on 0.1.1155.0, step ac8) ------
    // The app notes a change that has been applied and waits for its check. A note found
    // at a start means the app was ended during that check. The rules these tests
    // protect: the note only ever leads to what History says and to the offer of the
    // previous settings, never to a change; a change that is not in place is called
    // "not kept", not "put back", because the app did not see the helper put it back;
    // and a change that is in place (Windows ended the helper too, as at a sign-out) is
    // recorded as DNS Guardian's own, at its own time, never as one made outside it.

    private static readonly NetworkAdapterDnsConfiguration WifiOnAutomaticDns = TestAdapters.Create(
        isOperational: true,
        HardwareWifi,
        displayName: "Wi-Fi",
        ipv4DnsServers: [RouterAddress]);

    [Fact]
    public void AfterTheAppWasEndedDuringACheck_UseQuad9ThatIsNotInPlace_IsFoundAsNotKept()
    {
        DnsChangeAwaitingItsCheck note = new(ObservationTime.AddMinutes(-5), DnsProfile.Quad9Secure.ProfileId);

        Assert.Equal(UncheckedChangeFinding.NotInPlace, note.Find(CreateObservation(WifiOnAutomaticDns)));
    }

    [Fact]
    public void AfterTheAppWasEndedDuringACheck_AChoiceThatIsInPlace_IsFoundInPlace()
    {
        // The helper did not put it back: Windows ended it too, as at a sign-out
        // (acceptance run on build 0.1.1158.0, step af3).
        DnsChangeAwaitingItsCheck quad9Note = new(ObservationTime.AddMinutes(-5), DnsProfile.Quad9Secure.ProfileId);
        Assert.Equal(UncheckedChangeFinding.InPlace, quad9Note.Find(CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi))));

        DnsChangeAwaitingItsCheck automaticDnsNote = new(ObservationTime.AddMinutes(-5), ProfileId: null);
        Assert.Equal(UncheckedChangeFinding.InPlace, automaticDnsNote.Find(CreateObservation(WifiOnAutomaticDns)));
    }

    [Fact]
    public void AChangeFoundInPlaceAfterASignOut_IsRecordedAsDnsGuardiansOwn_AtItsOwnTime_WithoutANotification()
    {
        // Before the change: automatic DNS, seen and remembered.
        NetworkAdapterDnsConfiguration wifiSetToQuad9 = CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi) with { AdapterId = WifiOnAutomaticDns.AdapterId };
        DnsObservation beforeChange = CreateObservation(WifiOnAutomaticDns);
        DnsMonitoringState remembered = DnsProtectionWatch.Advance(
            DnsMonitoringState.Empty, beforeChange, MonitoringTestData.Evaluate(beforeChange), wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false).NewState;

        // The next start finds Quad9 in place and the note of the change.
        DnsObservation atNextStart = CreateObservation(wifiSetToQuad9);
        DnsChangeAwaitingItsCheck note = new(ObservationTime.AddMinutes(-2), DnsProfile.Quad9Secure.ProfileId);
        Assert.Equal(UncheckedChangeFinding.InPlace, note.Find(atNextStart));

        // The reading is treated as the one at the end of DNS Guardian's own change.
        DnsMonitoringStep step = DnsProtectionWatch.Advance(
            remembered, atNextStart, MonitoringTestData.Evaluate(atNextStart), wasChangeMadeByDnsGuardian: true, isResultOfUsersOwnChange: true);
        Assert.Null(step.Notification);
        DnsConfigurationChangeEvent newChange = Assert.Single(step.NewChanges);
        Assert.Equal(DnsChangeAttribution.DnsGuardian, newChange.Attribution);

        DnsMonitoringState redated = step.NewState.WithOwnChangesDatedAt(step.NewChanges, note.TimeForHistory(atNextStart));
        DnsConfigurationChangeEvent entry = redated.RecentChanges[^1];
        Assert.Equal(ObservationTime.AddMinutes(-2), entry.ObservedAtUtc);
        Assert.Equal(DnsChangeAttribution.DnsGuardian, entry.Attribution);
        Assert.Equal("by DNS Guardian, at your request", DnsConfigurationChangeDescriber.DescribeHowItCameAbout(entry));
        Assert.Equal(step.NewState.RecentChanges.Count, redated.RecentChanges.Count);

        // The helper saved the settings from before the change, so the way back is offered.
        KeptDnsChange? keptChange = KeptDnsChange.AfterChangeFoundInPlace(current: null, atNextStart, note.TimeForHistory(atNextStart));
        Assert.NotNull(keptChange);
        Assert.Equal(ObservationTime.AddMinutes(-2), keptChange.MadeAtUtc);
        Assert.Equal([wifiSetToQuad9.AdapterId], keptChange.AdapterIds);
        Assert.True(DnsChangeOffers.ShouldOfferRestore(keptChange));
    }

    [Fact]
    public void OnlyTheEntriesOfThisReadingThatAreDnsGuardiansOwn_GetTheTimeOfTheChange()
    {
        DnsConfigurationChangeEvent earlierOwnChange = CreateChangeEvent(DnsChangeAttribution.DnsGuardian);
        DnsConfigurationChangeEvent newOwnChange = CreateChangeEvent(DnsChangeAttribution.DnsGuardian);
        DnsConfigurationChangeEvent newChangeByOthers = CreateChangeEvent(DnsChangeAttribution.Unknown);
        DnsMonitoringState state = DnsMonitoringState.Empty with { RecentChanges = [earlierOwnChange, newOwnChange, newChangeByOthers] };

        DnsMonitoringState redated = state.WithOwnChangesDatedAt([newOwnChange, newChangeByOthers], ObservationTime.AddHours(-1));

        Assert.Equal(earlierOwnChange.ObservedAtUtc, redated.RecentChanges[0].ObservedAtUtc);
        Assert.Equal(ObservationTime.AddHours(-1), redated.RecentChanges[1].ObservedAtUtc);
        Assert.Equal(newChangeByOthers.ObservedAtUtc, redated.RecentChanges[2].ObservedAtUtc);
    }

    [Fact]
    public void AfterTheAppWasEndedDuringACheck_UseAutomaticDnsThatIsNotInPlace_IsFoundAsNotKept()
    {
        DnsChangeAwaitingItsCheck note = new(ObservationTime.AddMinutes(-5), ProfileId: null);

        Assert.Equal(UncheckedChangeFinding.NotInPlace, note.Find(CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi))));
    }

    [Fact]
    public void AfterTheAppWasEndedDuringACheck_NothingIsSaidUntilAConnectionIsRead()
    {
        // At a sign-in the first reading can come before the network is up.
        DnsChangeAwaitingItsCheck note = new(ObservationTime.AddMinutes(-5), DnsProfile.Quad9Secure.ProfileId);

        Assert.Equal(UncheckedChangeFinding.NotYetKnown, note.Find(CreateObservation()));
    }

    [Fact]
    public void ANoteThatNamesAChoiceThisBuildDoesNotKnow_SaysNothing()
    {
        // The file is the user's own and any program can edit it.
        DnsChangeAwaitingItsCheck note = new(ObservationTime.AddMinutes(-5), "some-other-provider");

        Assert.Equal(UncheckedChangeFinding.ChoiceNotKnown, note.Find(CreateObservation(WifiOnAutomaticDns)));
    }

    [Fact]
    public void AChangeThatWasNotKept_GetsOneEntryInTheHistory_ThatDoesNotSayItWasPutBack()
    {
        DnsObservation atNextStart = CreateObservation(WifiOnAutomaticDns);
        DnsChangeAwaitingItsCheck note = new(ObservationTime.AddMinutes(-5), DnsProfile.Quad9Secure.ProfileId);

        DnsMonitoringState state = DnsMonitoringState.Empty.WithChangeThatWasNotKept(atNextStart, note.TimeForHistory(atNextStart));

        DnsConfigurationChangeEvent entry = Assert.Single(state.RecentChanges);
        Assert.Equal(DnsChangeAttribution.DnsGuardianNotKept, entry.Attribution);
        Assert.Equal(ObservationTime.AddMinutes(-5), entry.ObservedAtUtc);
        Assert.Equal(entry.NewConfiguration, entry.PreviousConfiguration);

        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(entry, DnsGuardian.Core.Evaluation.DnsProvider.BuiltIn, isOrganizationLikely: false);
        Assert.Equal("The change was not kept", row.Headline);
        Assert.Equal("Wi-Fi · not kept, DNS Guardian was ended before its check", row.ConnectionAndOrigin);
        Assert.Null(row.AddressesBefore);
        Assert.DoesNotContain("put back by", row.SpokenSentence, StringComparison.Ordinal);

        // The opened row says what happened, and a screen reader hears it with the row.
        Assert.Equal(DnsConfigurationChangeDescriber.DescribeAttribution(entry.Attribution), row.WhatHappened);
        Assert.StartsWith("The change was not kept, Wi-Fi, not kept, DNS Guardian was ended before its check. To ", row.SpokenSentence, StringComparison.Ordinal);
        Assert.EndsWith(" The change is not in place: these are the settings found when DNS Guardian next started.", row.SpokenSentence, StringComparison.Ordinal);

        Assert.Equal(
            "DNS Guardian made a change at your request and was ended before it could check that the Internet still works. The change is not in place: these are the settings found when DNS Guardian next started.",
            DnsConfigurationChangeDescriber.DescribeAttribution(entry.Attribution));

        Assert.EndsWith(
            ", Wi-Fi, made by DNS Guardian and not kept.",
            DnsGuardian.Core.Home.HomeDescriber.DescribeLastChange(entry, ObservationTime, System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
        Assert.EndsWith(
            ", not kept by DNS Guardian",
            DnsGuardian.Core.Home.HomeDescriber.DescribeLastChangeOnHome(entry, ObservationTime, System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal);

        // With no connection to name there is nothing to record.
        Assert.Empty(DnsMonitoringState.Empty.WithChangeThatWasNotKept(CreateObservation(), ObservationTime).RecentChanges);
    }

    [Fact]
    public void TheTimeOfAChangeThatWasNotKept_IsNeverLaterThanTheReadingThatFoundIt()
    {
        DnsObservation atNextStart = CreateObservation(WifiOnAutomaticDns);

        Assert.Equal(ObservationTime.AddHours(-2), new DnsChangeAwaitingItsCheck(ObservationTime.AddHours(-2), null).TimeForHistory(atNextStart));
        Assert.Equal(ObservationTime, new DnsChangeAwaitingItsCheck(ObservationTime.AddHours(2), null).TimeForHistory(atNextStart));
    }

    private static DnsConfigurationChangeEvent CreateChangeEvent(DnsChangeAttribution attribution)
    {
        RecordedAdapterDnsConfiguration configuration = RecordedAdapterDnsConfiguration.FromObservedAdapter(
            CreateObservation(CreateAdapterSetToQuad9("Wi-Fi", HardwareWifi)).Adapters[0]);
        return new DnsConfigurationChangeEvent(ObservationTime, null, configuration, ObservationTrigger.DnsConfigurationChangeSignal, attribution);
    }

    private static NetworkAdapterDnsConfiguration CreateAdapterSetToQuad9(
        string displayName,
        NetworkAdapterHardwareFacts hardwareFacts,
        bool allowsFallbackToPlaintext = false)
    {
        return TestAdapters.Create(
            isOperational: true,
            hardwareFacts,
            displayName,
            ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
            ipv6DnsServers: DnsProfile.Quad9Secure.Ipv6Resolvers,
            dnsOverHttpsServerSettings: CreateQuad9DnsOverHttpsSettings(DnsProfile.Quad9Secure.AllResolvers, allowsFallbackToPlaintext),
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured,
            ipv6DnsServerSource: DnsServerSource.ManuallyConfigured);
    }

    /// <summary>An observation of the given adapters, each assessed by the product's own adapter policy.</summary>
    private static DnsObservation CreateObservation(params NetworkAdapterDnsConfiguration[] adapterConfigurations)
    {
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapterConfigurations
                .Select(adapterConfiguration => new ObservedNetworkAdapter(adapterConfiguration, AdapterPolicy.Assess(adapterConfiguration)))
                .ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    /// <summary>
    /// Stands in for Windows: reports the connectivity level a test scripted. It never
    /// raises the change event, because the coordinator must not depend on it.
    /// </summary>
    // ---- The test lookup after a provider is set (issue 12) ------------------------------
    // Windows can report Internet access for minutes while no DNS server answers. A
    // provider is therefore kept only when Windows also gets an answer to one lookup of
    // the provider's own name. Nothing else is ever looked up, and never at another time.

    private DnsChangeCoordinator CreateCoordinatorWithAnswerCheck(
        ScriptedElevatedHelperClient elevatedHelperClient,
        ScriptedWindowsConnectivityMonitor windowsConnectivityMonitor,
        ScriptedDnsAnswerCheck dnsAnswerCheck)
    {
        elevatedHelperClient.ReadSecondsWaited = () => SecondsWaited;
        return new DnsChangeCoordinator(elevatedHelperClient, windowsConnectivityMonitor, WaitWithoutDelayAsync, dnsAnswerCheck);
    }

    [Fact]
    public async Task WhenTheTestLookupIsAnswered_TheProviderIsKept_AndOnlyItsOwnNameWasLookedUp()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess), answerCheck);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
        Assert.Contains("is set on", result.Title, StringComparison.Ordinal);

        (string hostName, TimeSpan timeLimit) = Assert.Single(answerCheck.Lookups);
        Assert.Equal("dns.quad9.net", hostName);
        Assert.Equal(DnsChangeCoordinator.MaximumAnswerCheckTime, timeLimit);
    }

    // ---- The shorter watch before the test lookup (owner decisions 127 and 132) ------------
    // Where the lookup follows, the watch before it is one second, not eight: the
    // lookup is what shows that the provider answers. Where no lookup follows (Use
    // automatic DNS, or no way to look up), the watch stays at eight seconds, because
    // then it is all there is.

    private const int SecondsWatchedBeforeTheTestLookup = 1;

    [Fact]
    public void TheWatchBeforeTheTestLookup_IsOneSecond_AndShorterThanTheWatchWithoutOne()
    {
        Assert.Equal(TimeSpan.FromSeconds(SecondsWatchedBeforeTheTestLookup), DnsChangeCoordinator.MinimumObservationTimeBeforeALookup);
        Assert.True(DnsChangeCoordinator.MinimumObservationTimeBeforeALookup < DnsChangeCoordinator.MinimumObservationTime);
    }

    [Fact]
    public async Task WithATestLookup_TheProviderIsKeptAfterOneSecondOfWatching_AndTheLookup()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess), answerCheck);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
        Assert.Equal(ElevatedHelperOperation.KeepAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(SecondsWatchedBeforeTheTestLookup, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Single(answerCheck.Lookups);
        AssertEveryWaitWasOneObservationInterval();
    }

    [Fact]
    public async Task WithATestLookup_InternetAccessOnlyBeforeTheWatchHasEnded_IsNeverEnough()
    {
        // Internet access reported only until the watch has lasted its one second, and
        // gone from then on: nothing is kept and nothing is looked up on the strength of
        // what was reported before.
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(secondsWaited =>
            secondsWaited < SecondsWatchedBeforeTheTestLookup ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.None);
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, monitor, answerCheck);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.RolledBack, result.Outcome);
        Assert.Equal(SecondsWatchedBeforeAChangeIsRolledBack, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Empty(answerCheck.Lookups);
    }

    [Fact]
    public async Task WithATestLookup_WhenInternetAccessComesBackLater_TheLookupIsMadeThen()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(secondsWaited =>
            secondsWaited is 0 or >= 6 ? WindowsConnectivityLevel.InternetAccess : WindowsConnectivityLevel.None);
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, monitor, answerCheck);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
        Assert.Equal(6, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Single(answerCheck.Lookups);
    }

    [Fact]
    public async Task UseAutomaticDns_IsStillWatchedForEightSeconds_BecauseNoLookupFollows()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess), answerCheck);

        DnsChangeResult result = await coordinator.UseAutomaticDnsAsync();

        Assert.Equal(DnsChangeOutcome.Completed, result.Outcome);
        Assert.Equal(SecondsWatchedBeforeAChangeMayBeKept, helperClient.SecondsWaitedWhenDecisionWasMade);
        Assert.Empty(answerCheck.Lookups);
    }

    [Fact]
    public async Task WhenTheTestLookupIsNotAnswered_TheChangeIsRolledBack_EvenThoughWindowsReportsInternetAccess()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: false);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess), answerCheck);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(ElevatedHelperOperation.RollBackAppliedChange, Assert.Single(helperClient.RecordedDecisions));
        Assert.Equal(DnsChangeOutcome.RolledBack, result.Outcome);
        Assert.Contains("A test lookup through Quad9 got no answer", result.Message, StringComparison.Ordinal);
        Assert.Contains("previous settings were put back", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("stopped reporting Internet access", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenTheTestLookupIsNotAnswered_AndPuttingSettingsBackFails_TheUserIsToldThat_NotThatItWorked()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision(
            outcomeAfterRollBack: ElevatedHelperOutcome.RollbackFailed);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(
            helperClient,
            CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess),
            new ScriptedDnsAnswerCheck(getsAnAnswer: false));

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.RollbackFailed, result.Outcome);
    }

    [Theory]
    [MemberData(nameof(EveryLevelOtherThanInternetAccess))]
    public async Task WhenWindowsStopsReportingInternetAccess_NothingIsLookedUp(WindowsConnectivityLevel levelAfterTheChange)
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(
            secondsWaited => secondsWaited == 0 ? WindowsConnectivityLevel.InternetAccess : levelAfterTheChange);
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, monitor, answerCheck);

        DnsChangeResult result = await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Equal(DnsChangeOutcome.RolledBack, result.Outcome);
        Assert.Contains("stopped reporting Internet access", result.Message, StringComparison.Ordinal);
        Assert.Empty(answerCheck.Lookups);
    }

    [Fact]
    public async Task WhenInternetAccessReturnsOnlyAtTheEndOfTheWatch_TheLookupGetsOnlyTheTimeLeftBeforeTheHelperGivesUp()
    {
        ScriptedElevatedHelperClient helperClient = ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision();
        ScriptedWindowsConnectivityMonitor monitor = CreateMonitorReportingBySecondsWaited(
            secondsWaited => secondsWaited is 0 or >= SecondsWatchedBeforeAChangeIsRolledBack
                ? WindowsConnectivityLevel.InternetAccess
                : WindowsConnectivityLevel.None);
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);
        DnsChangeCoordinator coordinator = CreateCoordinatorWithAnswerCheck(helperClient, monitor, answerCheck);

        await coordinator.ApplyProfileAsync(DnsProfile.Quad9Secure);

        TimeSpan timeLimit = Assert.Single(answerCheck.Lookups).TimeLimit;
        Assert.Equal(DnsChangeCoordinator.LatestDecisionTime - DnsChangeCoordinator.MaximumObservationTime, timeLimit);
        Assert.True(timeLimit > TimeSpan.Zero);
        Assert.True(DnsChangeCoordinator.MaximumObservationTime + timeLimit < ElevatedHelperProtocolConstants.AppDecisionDeadline);
    }

    [Fact]
    public async Task UseAutomaticDnsAndRestore_NeverLookAnythingUp()
    {
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: false);

        DnsChangeResult automaticResult = await CreateCoordinatorWithAnswerCheck(
            ScriptedElevatedHelperClient.ApplyingTheChangeThenAskingForADecision(),
            CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess),
            answerCheck).UseAutomaticDnsAsync();
        DnsChangeResult restoreResult = await CreateCoordinatorWithAnswerCheck(
            ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.Succeeded),
            CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess),
            answerCheck).RestorePreviousSettingsAsync();

        Assert.Equal(DnsChangeOutcome.Completed, automaticResult.Outcome);
        Assert.Equal(DnsChangeOutcome.Completed, restoreResult.Outcome);
        Assert.Empty(answerCheck.Lookups);
    }

    [Fact]
    public async Task WhenNoChangeWasNeededOrThePromptWasDeclined_NothingIsLookedUp()
    {
        ScriptedDnsAnswerCheck answerCheck = new(getsAnAnswer: true);

        await CreateCoordinatorWithAnswerCheck(
            ScriptedElevatedHelperClient.AnsweringOnce(ElevatedHelperOutcome.NoChangeNeeded),
            CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess),
            answerCheck).ApplyProfileAsync(DnsProfile.Quad9Secure);
        await CreateCoordinatorWithAnswerCheck(
            ScriptedElevatedHelperClient.EndingTheLaunchWithoutAResponse(ElevatedHelperLaunchStatus.ElevationDeclinedByUser),
            CreateMonitorAlwaysReporting(WindowsConnectivityLevel.InternetAccess),
            answerCheck).ApplyProfileAsync(DnsProfile.Quad9Secure);

        Assert.Empty(answerCheck.Lookups);
    }

    private sealed class ScriptedDnsAnswerCheck(bool getsAnAnswer) : IDnsAnswerCheck
    {
        public List<(string HostName, TimeSpan TimeLimit)> Lookups { get; } = [];

        public Task<bool> DoesALookupGetAnAnswerAsync(string hostName, TimeSpan timeLimit)
        {
            Lookups.Add((hostName, timeLimit));
            return Task.FromResult(getsAnAnswer);
        }
    }

    private sealed class ScriptedWindowsConnectivityMonitor(Func<WindowsConnectivityLevel> readScriptedLevel) : IWindowsConnectivityMonitor
    {
        public event EventHandler? WindowsNetworkStatusChanged
        {
            add { }
            remove { }
        }

        public WindowsConnectivityState ReadCurrentConnectivityState()
        {
            return new WindowsConnectivityState(readScriptedLevel(), ObservationTime);
        }
    }

    /// <summary>
    /// Stands in for the elevated helper and its launch. It records what it was asked and
    /// follows the same exchange as the real one: one answer, or "awaiting decision"
    /// followed by the answer to the decision.
    /// </summary>
    private sealed class ScriptedElevatedHelperClient : IElevatedHelperClient
    {
        private readonly ElevatedHelperLaunchStatus launchStatus;
        private readonly bool includesResponse;
        private readonly ElevatedHelperOutcome firstOutcome;
        private readonly bool asksForDecision;
        private readonly ElevatedHelperOutcome outcomeAfterKeep;
        private readonly ElevatedHelperOutcome outcomeAfterRollBack;

        private ScriptedElevatedHelperClient(
            ElevatedHelperLaunchStatus launchStatus,
            bool includesResponse,
            ElevatedHelperOutcome firstOutcome,
            bool asksForDecision,
            ElevatedHelperOutcome outcomeAfterKeep,
            ElevatedHelperOutcome outcomeAfterRollBack)
        {
            this.launchStatus = launchStatus;
            this.includesResponse = includesResponse;
            this.firstOutcome = firstOutcome;
            this.asksForDecision = asksForDecision;
            this.outcomeAfterKeep = outcomeAfterKeep;
            this.outcomeAfterRollBack = outcomeAfterRollBack;
        }

        public List<ElevatedHelperRequest> ReceivedRequests { get; } = [];

        /// <summary>The saved network name the scripted helper puts in its answer, when set.</summary>
        public string? WaitingForNetworkName { get; init; }

        public bool WasGivenADecisionCallback { get; private set; }

        public List<ElevatedHelperOperation> RecordedDecisions { get; } = [];

        /// <summary>How many waits the coordinator had asked for when it returned its decision.</summary>
        public int? SecondsWaitedWhenDecisionWasMade { get; private set; }

        /// <summary>Set by the test class so the client can note when a decision arrived.</summary>
        public Func<int>? ReadSecondsWaited { get; set; }

        /// <summary>The helper gives one answer and the exchange ends, whatever the answer is.</summary>
        public static ScriptedElevatedHelperClient AnsweringOnce(ElevatedHelperOutcome onlyOutcome, string? waitingForNetworkName = null)
        {
            return new ScriptedElevatedHelperClient(
                ElevatedHelperLaunchStatus.HelperResponded,
                includesResponse: true,
                onlyOutcome,
                asksForDecision: false,
                ElevatedHelperOutcome.Unknown,
                ElevatedHelperOutcome.Unknown)
            {
                WaitingForNetworkName = waitingForNetworkName,
            };
        }

        /// <summary>
        /// The helper changes the settings, answers "awaiting decision", asks the app to
        /// decide, and then answers the decision.
        /// </summary>
        public static ScriptedElevatedHelperClient ApplyingTheChangeThenAskingForADecision(
            ElevatedHelperOutcome outcomeAfterKeep = ElevatedHelperOutcome.Succeeded,
            ElevatedHelperOutcome outcomeAfterRollBack = ElevatedHelperOutcome.RolledBack)
        {
            return new ScriptedElevatedHelperClient(
                ElevatedHelperLaunchStatus.HelperResponded,
                includesResponse: true,
                ElevatedHelperOutcome.ChangeAppliedAwaitingDecision,
                asksForDecision: true,
                outcomeAfterKeep,
                outcomeAfterRollBack);
        }

        /// <summary>The launch ends with the given status and no response from the helper.</summary>
        public static ScriptedElevatedHelperClient EndingTheLaunchWithoutAResponse(ElevatedHelperLaunchStatus launchStatus)
        {
            return new ScriptedElevatedHelperClient(
                launchStatus,
                includesResponse: false,
                ElevatedHelperOutcome.Unknown,
                asksForDecision: false,
                ElevatedHelperOutcome.Unknown,
                ElevatedHelperOutcome.Unknown);
        }

        public async Task<ElevatedHelperLaunchResult> RunAsync(
            ElevatedHelperRequest request,
            Func<Task<ElevatedHelperOperation>>? decideWhetherToKeepAsync)
        {
            ReceivedRequests.Add(request);
            WasGivenADecisionCallback = decideWhetherToKeepAsync is not null;

            if (!includesResponse)
            {
                return new ElevatedHelperLaunchResult(launchStatus, Response: null, LaunchDetail);
            }

            if (!asksForDecision)
            {
                return CreateLaunchResult(request, firstOutcome);
            }

            // As the interface documents: without a callback an applied change is rolled back.
            ElevatedHelperOperation decision = ElevatedHelperOperation.RollBackAppliedChange;
            if (decideWhetherToKeepAsync is not null)
            {
                decision = await decideWhetherToKeepAsync();
                RecordedDecisions.Add(decision);
                SecondsWaitedWhenDecisionWasMade = ReadSecondsWaited?.Invoke();
            }

            ElevatedHelperOutcome outcomeAfterDecision = decision == ElevatedHelperOperation.KeepAppliedChange
                ? outcomeAfterKeep
                : outcomeAfterRollBack;
            return CreateLaunchResult(request, outcomeAfterDecision);
        }

        private ElevatedHelperLaunchResult CreateLaunchResult(ElevatedHelperRequest request, ElevatedHelperOutcome outcome)
        {
            ElevatedHelperResponse response = new(request.RequestId, outcome, IsHelperProcessElevated: true, HelperResponseDetail, WaitingForNetworkName);
            return new ElevatedHelperLaunchResult(launchStatus, response, LaunchDetail);
        }
    }
}
