using System.IO.Pipes;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Profiles;
using DnsGuardian.ElevatedHelper;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The helper's whole exchange for a DNS change, over a real named pipe inside the test
/// process: apply, then keep or roll back, and what happens when no proper decision arrives.
/// </summary>
/// <remarks>
/// SAFETY: the helper's DNS-changing code is given a <see cref="FakePrivilegedDnsEnvironment"/>.
/// No elevation prompt is shown and no real adapter or file is touched.
/// </remarks>
public sealed class ElevatedHelperSessionDnsChangeTests : IDisposable
{
    private static readonly HelperSafetyFacts SafeElevatedHelper = new(IsProcessElevated: true, IsCompiledAheadOfTime: true, IsRunningFromProtectedFolder: true);

    /// <summary>
    /// Far longer than any exchange in these tests takes, and shorter than the helper's
    /// 60-second wait for a decision. A helper that wrongly keeps waiting fails the test
    /// instead of stalling the run.
    /// </summary>
    private static readonly TimeSpan HelperEndTimeout = TimeSpan.FromSeconds(20);

    private readonly FakePrivilegedDnsEnvironment environment = new();
    private readonly Guid wifiAdapterId;
    private readonly NamedPipeServerStream appSidePipe;
    private readonly string pipeName;

    public ElevatedHelperSessionDnsChangeTests()
    {
        wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", OriginalSettings);
        pipeName = ElevatedHelperProtocolConstants.PipeNamePrefix + Guid.NewGuid().ToString("N");
        appSidePipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
    }

    public void Dispose()
    {
        appSidePipe.Dispose();
    }

    private static CancellationToken TestCancellationToken => TestContext.Current.CancellationToken;

    private static AdapterDnsSettings OriginalSettings => DnsChangeTestData.ManualEncryptedSettings;

    private static ElevatedHelperRequest CreateRequest(ElevatedHelperOperation operation)
    {
        return new ElevatedHelperRequest(
            ElevatedHelperProtocolConstants.CurrentProtocolVersion,
            Guid.NewGuid(),
            operation,
            ProfileId: operation == ElevatedHelperOperation.ApplyApprovedDnsProfile ? DnsProfile.Quad9Secure.ProfileId : null);
    }

    /// <summary>Starts the helper's session and waits until it has connected to the test's pipe.</summary>
    private async Task<Task<ElevatedHelperExitCode>> StartHelperAsync(HelperSafetyFacts safetyFacts)
    {
        // The test process plays the app, so its own executable is the trusted caller.
        Task<ElevatedHelperExitCode> helperTask = ElevatedHelperSession.RunAsync(
            pipeName,
            Environment.ProcessPath!,
            safetyFacts,
            new PrivilegedDnsChanger(environment),
            TestCancellationToken);

        await appSidePipe.WaitForConnectionAsync(TestCancellationToken);
        return helperTask;
    }

    private async Task<ElevatedHelperResponse> SendAndReceiveAsync(ElevatedHelperRequest request)
    {
        await ElevatedHelperMessageSerializer.WriteRequestAsync(appSidePipe, request, TestCancellationToken);
        ElevatedHelperResponse response = await ElevatedHelperMessageSerializer.ReadResponseAsync(appSidePipe, TestCancellationToken);

        Assert.Equal(request.RequestId, response.RequestId);
        return response;
    }

    private static Task<ElevatedHelperExitCode> WaitForHelperToEndAsync(Task<ElevatedHelperExitCode> helperTask)
    {
        return helperTask.WaitAsync(HelperEndTimeout, TestCancellationToken);
    }

    /// <summary>Starts a safe helper and has it apply Quad9, leaving it waiting for the decision.</summary>
    private async Task<Task<ElevatedHelperExitCode>> StartHelperAndApplyQuad9Async()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse applyResponse = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.ApplyApprovedDnsProfile));

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, applyResponse.Outcome);
        DnsChangeTestData.AssertSameSettings(AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure), environment.GetCurrentSettings(wifiAdapterId));
        return helperTask;
    }

    private void AssertAdapterIsBackToItsOriginalSettings()
    {
        DnsChangeTestData.AssertSameSettings(OriginalSettings, environment.GetCurrentSettings(wifiAdapterId));

        // The snapshot file is put back as well: it was empty before the change.
        Assert.Empty(environment.StoredSnapshot.Adapters);
    }

    // ---- A provider the user added ----

    private static ElevatedHelperRequest CreateUserProfileRequest()
    {
        return new ElevatedHelperRequest(
            ElevatedHelperProtocolConstants.CurrentProtocolVersion,
            Guid.NewGuid(),
            ElevatedHelperOperation.ApplyUserAddedDnsProfile,
            ProfileId: "user-home-provider",
            UserProfile: new ElevatedHelperUserProfile("Home provider", ["203.0.113.53"], [], "https://dns.home-provider.example/dns-query"));
    }

    [Fact]
    public async Task UserAddedProvider_WhenTheAdministratorSaysNo_ChangesNothing()
    {
        environment.AdministratorConfirms = false;
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateUserProfileRequest());

        Assert.Equal(ElevatedHelperOutcome.NotConfirmedByAdministrator, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Single(environment.ProfilesAdministratorWasAskedAbout);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        AssertAdapterIsBackToItsOriginalSettings();
    }

    [Fact]
    public async Task UserAddedProvider_WhenTheAdministratorSaysYes_IsAppliedAndThenNeedsADecisionLikeAnyChange()
    {
        environment.AdministratorConfirms = true;
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse applyResponse = await SendAndReceiveAsync(CreateUserProfileRequest());

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, applyResponse.Outcome);
        AdapterDnsSettings? appliedSettings = environment.GetCurrentSettings(wifiAdapterId);
        Assert.NotNull(appliedSettings);
        Assert.Equal(["203.0.113.53"], appliedSettings.Ipv4Servers.Select(address => address.ToString()));
        Assert.All(appliedSettings.DnsOverHttpsServerSettings, setting => Assert.False(setting.AllowsFallbackToPlaintext));

        // The app goes away without a decision: the change is put back, as for Quad9.
        appSidePipe.Dispose();

        Assert.Equal(ElevatedHelperExitCode.RolledBackWithoutDecision, await WaitForHelperToEndAsync(helperTask));
        AssertAdapterIsBackToItsOriginalSettings();
    }

    [Fact]
    public async Task UserAddedProvider_OnAHelperThatMayNotChangeDns_IsRefusedWithoutAskingTheAdministrator()
    {
        environment.AdministratorConfirms = true;
        HelperSafetyFacts managedHelper = SafeElevatedHelper with { IsCompiledAheadOfTime = false };
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(managedHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateUserProfileRequest());

        Assert.Equal(ElevatedHelperOutcome.RejectedUnsafeHelper, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.ProfilesAdministratorWasAskedAbout);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
    }

    [Fact]
    public async Task UserAddedProvider_WithDetailsThatFailTheChecks_IsRejectedWithoutAskingTheAdministrator()
    {
        environment.AdministratorConfirms = true;
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);
        ElevatedHelperRequest request = CreateUserProfileRequest();
        request = request with { UserProfile = request.UserProfile! with { DisplayName = "Quad9" } };

        ElevatedHelperResponse response = await SendAndReceiveAsync(request);

        Assert.Equal(ElevatedHelperOutcome.RejectedInvalidRequest, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.ProfilesAdministratorWasAskedAbout);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
    }

    // ---- Apply, then a decision ----

    [Fact]
    public async Task ApplyQuad9ThenKeep_LeavesTheAdapterOnQuad9()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAndApplyQuad9Async();

        ElevatedHelperResponse keepResponse = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.KeepAppliedChange));

        Assert.Equal(ElevatedHelperOutcome.Succeeded, keepResponse.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        DnsChangeTestData.AssertSameSettings(AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure), environment.GetCurrentSettings(wifiAdapterId));

        // The previous settings stay saved so that they can be restored later.
        AdapterDnsSnapshot savedEntry = Assert.Single(environment.StoredSnapshot.Adapters);
        Assert.Equal(wifiAdapterId, savedEntry.AdapterId);
        DnsChangeTestData.AssertSameSettings(OriginalSettings, savedEntry.SettingsBeforeChange);
    }

    [Fact]
    public async Task ApplyQuad9ThenRollBack_PutsTheOriginalSettingsBack()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAndApplyQuad9Async();

        ElevatedHelperResponse rollBackResponse = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.RollBackAppliedChange));

        Assert.Equal(ElevatedHelperOutcome.RolledBack, rollBackResponse.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        AssertAdapterIsBackToItsOriginalSettings();
    }

    [Fact]
    public async Task UseAutomaticDnsThenKeep_LeavesTheAdapterOnAutomatic()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse applyResponse = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.UseAutomaticDns));
        ElevatedHelperResponse keepResponse = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.KeepAppliedChange));

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, applyResponse.Outcome);
        Assert.Equal(ElevatedHelperOutcome.Succeeded, keepResponse.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        DnsChangeTestData.AssertSameSettings(AdapterDnsSettings.Automatic, environment.GetCurrentSettings(wifiAdapterId));
    }

    // ---- Apply, then no proper decision: only a valid "keep" keeps the change ----

    [Fact]
    public async Task ApplyThenTheAppClosesThePipeWithoutDeciding_RollsBack()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAndApplyQuad9Async();

        // What the helper sees when the app crashes or is closed while watching connectivity.
        appSidePipe.Dispose();

        Assert.Equal(ElevatedHelperExitCode.RolledBackWithoutDecision, await WaitForHelperToEndAsync(helperTask));
        AssertAdapterIsBackToItsOriginalSettings();
    }

    public static TheoryData<string, byte[]> BytesThatAreNotARequest()
    {
        return new TheoryData<string, byte[]>
        {
            { "a length prefix far above the allowed size", [0xFF, 0xFF, 0xFF, 0x7F] },
            { "a negative length prefix", [0xFF, 0xFF, 0xFF, 0xFF] },
            { "a correct length prefix followed by text that is not JSON", [0x04, 0x00, 0x00, 0x00, (byte)'k', (byte)'e', (byte)'e', (byte)'p'] },
        };
    }

    [Theory]
    [MemberData(nameof(BytesThatAreNotARequest))]
    public async Task ApplyThenBytesThatAreNotARequest_RollsBack(string whatIsSent, byte[] bytesSentInPlaceOfADecision)
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAndApplyQuad9Async();

        await appSidePipe.WriteAsync(bytesSentInPlaceOfADecision, TestCancellationToken);

        ElevatedHelperExitCode exitCode = await WaitForHelperToEndAsync(helperTask);
        Assert.True(exitCode == ElevatedHelperExitCode.RolledBackWithoutDecision, $"After {whatIsSent} the helper ended with {exitCode}.");
        AssertAdapterIsBackToItsOriginalSettings();
    }

    [Theory]
    [InlineData(ElevatedHelperOperation.ReportHelperStatus)]
    [InlineData(ElevatedHelperOperation.ApplyApprovedDnsProfile)]
    [InlineData(ElevatedHelperOperation.UseAutomaticDns)]
    [InlineData(ElevatedHelperOperation.RestorePreviousDnsSettings)]
    public async Task ApplyThenAValidRequestThatIsNotADecision_RollsBack(ElevatedHelperOperation operationSentInPlaceOfADecision)
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAndApplyQuad9Async();

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(operationSentInPlaceOfADecision));

        Assert.Equal(ElevatedHelperOutcome.RolledBack, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        AssertAdapterIsBackToItsOriginalSettings();
    }

    [Fact]
    public async Task ApplyThenAKeepDecisionWithTheWrongProtocolVersion_RollsBack()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAndApplyQuad9Async();
        ElevatedHelperRequest keepRequestOfAnotherVersion = CreateRequest(ElevatedHelperOperation.KeepAppliedChange)
            with { ProtocolVersion = ElevatedHelperProtocolConstants.CurrentProtocolVersion + 1 };

        await ElevatedHelperMessageSerializer.WriteRequestAsync(appSidePipe, keepRequestOfAnotherVersion, TestCancellationToken);

        Assert.Equal(ElevatedHelperExitCode.RolledBackWithoutDecision, await WaitForHelperToEndAsync(helperTask));
        AssertAdapterIsBackToItsOriginalSettings();
    }

    [Fact]
    public async Task ApplyThenAKeepDecisionThatNamesAProfile_RollsBack()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAndApplyQuad9Async();
        ElevatedHelperRequest keepRequestWithProfile = CreateRequest(ElevatedHelperOperation.KeepAppliedChange)
            with { ProfileId = DnsProfile.Quad9Secure.ProfileId };

        await ElevatedHelperMessageSerializer.WriteRequestAsync(appSidePipe, keepRequestWithProfile, TestCancellationToken);

        Assert.Equal(ElevatedHelperExitCode.RolledBackWithoutDecision, await WaitForHelperToEndAsync(helperTask));
        AssertAdapterIsBackToItsOriginalSettings();
    }

    // ---- First requests that are not a change ----

    [Theory]
    [InlineData(ElevatedHelperOperation.KeepAppliedChange)]
    [InlineData(ElevatedHelperOperation.RollBackAppliedChange)]
    public async Task DecisionAsTheFirstRequest_IsRejectedAndNothingIsWritten(ElevatedHelperOperation decision)
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(decision));

        Assert.Equal(ElevatedHelperOutcome.RejectedInvalidRequest, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.CallLog);
    }

    [Fact]
    public async Task RestorePreviousDnsSettings_IsAnsweredOnceWithNoDecisionStep()
    {
        environment.StoredSnapshot = new DnsSettingsSnapshot([DnsChangeTestData.CreateSnapshotEntry(wifiAdapterId, DnsChangeTestData.ManualRouterSettings)]);
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.RestorePreviousDnsSettings));

        // The helper ends by itself: the test sends nothing more.
        Assert.Equal(ElevatedHelperOutcome.Succeeded, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
        Assert.Empty(environment.StoredSnapshot.Adapters);
    }

    [Fact]
    public async Task RestorePreviousDnsSettings_WithNothingSaved_ReportsNoChangeNeeded()
    {
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.RestorePreviousDnsSettings));

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
    }

    [Fact]
    public async Task ApplyWhenEveryAdapterAlreadyHasTheProfile_IsAnsweredOnceWithNoDecisionStep()
    {
        environment.RemoveAdapter(wifiAdapterId);
        environment.AddActiveHardwareEthernetAdapter("Ethernet", AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure));
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(SafeElevatedHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.ApplyApprovedDnsProfile));

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
    }

    // ---- What the helper established about itself ----

    [Theory]
    [InlineData(false, true, ElevatedHelperOperation.ApplyApprovedDnsProfile)]
    [InlineData(false, true, ElevatedHelperOperation.UseAutomaticDns)]
    [InlineData(false, true, ElevatedHelperOperation.RestorePreviousDnsSettings)]
    [InlineData(true, false, ElevatedHelperOperation.ApplyApprovedDnsProfile)]
    [InlineData(true, false, ElevatedHelperOperation.UseAutomaticDns)]
    [InlineData(true, false, ElevatedHelperOperation.RestorePreviousDnsSettings)]
    [InlineData(false, false, ElevatedHelperOperation.ApplyApprovedDnsProfile)]
    public async Task HelperThatIsNotBuiltOrInstalledTheProtectedWay_RefusesEveryDnsChange(
        bool isCompiledAheadOfTime,
        bool isRunningFromProtectedFolder,
        ElevatedHelperOperation dnsChangingOperation)
    {
        // A saved entry gives "restore" something it would otherwise act on.
        environment.StoredSnapshot = new DnsSettingsSnapshot([DnsChangeTestData.CreateSnapshotEntry(wifiAdapterId, DnsChangeTestData.ManualRouterSettings)]);
        HelperSafetyFacts unsafeHelper = new(IsProcessElevated: true, isCompiledAheadOfTime, isRunningFromProtectedFolder);
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(unsafeHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(dnsChangingOperation));

        Assert.Equal(ElevatedHelperOutcome.RejectedUnsafeHelper, response.Outcome);
        Assert.True(response.IsHelperProcessElevated);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Empty(environment.SnapshotsOfSaveAttempts);
        DnsChangeTestData.AssertSameSettings(OriginalSettings, environment.GetCurrentSettings(wifiAdapterId));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task HelperThatIsNotBuiltOrInstalledTheProtectedWay_StillReportsItsStatus(bool isCompiledAheadOfTime, bool isRunningFromProtectedFolder)
    {
        HelperSafetyFacts unsafeHelper = new(IsProcessElevated: true, isCompiledAheadOfTime, isRunningFromProtectedFolder);
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(unsafeHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(ElevatedHelperOperation.ReportHelperStatus));

        Assert.Equal(ElevatedHelperOutcome.Succeeded, response.Outcome);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.CallLog);
    }

    [Theory]
    [InlineData(ElevatedHelperOperation.ReportHelperStatus)]
    [InlineData(ElevatedHelperOperation.ApplyApprovedDnsProfile)]
    [InlineData(ElevatedHelperOperation.UseAutomaticDns)]
    [InlineData(ElevatedHelperOperation.RestorePreviousDnsSettings)]
    public async Task HelperThatIsNotElevated_RefusesEveryOperation(ElevatedHelperOperation operation)
    {
        environment.StoredSnapshot = new DnsSettingsSnapshot([DnsChangeTestData.CreateSnapshotEntry(wifiAdapterId, DnsChangeTestData.ManualRouterSettings)]);
        HelperSafetyFacts notElevatedHelper = SafeElevatedHelper with { IsProcessElevated = false };
        Task<ElevatedHelperExitCode> helperTask = await StartHelperAsync(notElevatedHelper);

        ElevatedHelperResponse response = await SendAndReceiveAsync(CreateRequest(operation));

        Assert.Equal(ElevatedHelperOutcome.RejectedNotElevated, response.Outcome);
        Assert.False(response.IsHelperProcessElevated);
        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await WaitForHelperToEndAsync(helperTask));
        Assert.Empty(environment.CallLog);
    }
}
