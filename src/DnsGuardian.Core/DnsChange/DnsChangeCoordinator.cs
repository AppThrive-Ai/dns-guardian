using System.Net.Sockets;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// Runs the elevated helper for one change on behalf of the app.
/// </summary>
/// <remarks>
/// This interface exists because starting the helper is a real operating-system and
/// privilege boundary: it shows a Windows elevation prompt. Unit tests replace it.
/// </remarks>
public interface IElevatedHelperClient
{
    /// <summary>
    /// Starts the helper, sends the request, and returns the helper's last response.
    /// </summary>
    /// <param name="request">The request to send.</param>
    /// <param name="decideWhetherToKeepAsync">
    /// Called when the helper answers <see cref="ElevatedHelperOutcome.ChangeAppliedAwaitingDecision"/>.
    /// It must return <see cref="ElevatedHelperOperation.KeepAppliedChange"/> or
    /// <see cref="ElevatedHelperOperation.RollBackAppliedChange"/>, which is then sent to the
    /// helper. When null, an applied change is rolled back.
    /// </param>
    Task<ElevatedHelperLaunchResult> RunAsync(
        ElevatedHelperRequest request,
        Func<Task<ElevatedHelperOperation>>? decideWhetherToKeepAsync);
}

/// <summary>How a DNS change the user asked for ended.</summary>
public enum DnsChangeOutcome
{
    /// <summary>A precondition was not met. Nothing was changed and no elevation prompt was shown.</summary>
    NotStarted = 0,

    /// <summary>The user declined the Windows elevation prompt. Nothing was changed.</summary>
    ElevationDeclined = 1,

    /// <summary>The settings were already as requested. Nothing was changed.</summary>
    NoChangeNeeded = 2,

    /// <summary>The change was made and kept.</summary>
    Completed = 3,

    /// <summary>The change was made, Windows then stopped reporting Internet access, and the previous settings were put back.</summary>
    RolledBack = 4,

    /// <summary>The change could not be made. The message says what is known.</summary>
    Failed = 5,

    /// <summary>The previous settings could not be confirmed as put back. The most serious outcome.</summary>
    RollbackFailed = 6,

    /// <summary>The helper did not answer, so what happened is not known. The app must show what Windows reports now.</summary>
    OutcomeUnknown = 7,
}

/// <summary>How serious the result of a DNS change is, which decides how its card is drawn.</summary>
/// <remarks>
/// There is no "success" level on purpose (docs/ux-brief.md, "Result card"): a green check
/// under a `DNS Not Secured` mark would mislead, and the state on Home already says how
/// things stand.
/// </remarks>
public enum DnsChangeResultSeverity
{
    /// <summary>What was asked was done, or everything was left untouched by the person's choice.</summary>
    Informational = 0,

    /// <summary>Something went wrong, but how the settings stand is known.</summary>
    Warning = 1,

    /// <summary>How the settings stand is not known.</summary>
    Error = 2,
}

/// <summary>The result of one DNS change, in words for the user.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Severity">How serious it is.</param>
/// <param name="Title">What happened to the settings; "Nothing was changed" whenever they are untouched.</param>
/// <param name="Message">A plain-language account for the user. May be empty.</param>
/// <param name="TechnicalDetail">The helper's own diagnostic text, or null when there is none.</param>
public sealed record DnsChangeResult(DnsChangeOutcome Outcome, DnsChangeResultSeverity Severity, string Title, string Message, string? TechnicalDetail)
{
    /// <summary>The title of every result that left the settings untouched.</summary>
    public const string NothingWasChangedTitle = "Nothing was changed";

    /// <summary>The result when what happened is not known. The app then shows what Windows reports.</summary>
    /// <param name="technicalDetail">Diagnostic text, or null when there is none.</param>
    public static DnsChangeResult CreateOutcomeUnknown(string? technicalDetail)
    {
        return new DnsChangeResult(
            DnsChangeOutcome.OutcomeUnknown,
            DnsChangeResultSeverity.Error,
            "DNS Guardian could not confirm what happened",
            "The state on Home is what Windows reports now. If the Internet stops working, choose Restore previous settings or Use Windows Defaults.",
            technicalDetail);
    }

    /// <summary>The result when the person chose not to go on. Nothing was asked of Windows.</summary>
    public static DnsChangeResult CreateNothingWasChanged(string message)
    {
        return new DnsChangeResult(DnsChangeOutcome.NotStarted, DnsChangeResultSeverity.Informational, NothingWasChangedTitle, message, null);
    }
}

/// <summary>
/// Carries out a DNS change the user explicitly asked for, as one transaction
/// (PRD sections 18 to 21, docs/security-model.md "Safe-change invariant").
/// </summary>
/// <remarks>
/// <para>
/// The steps: confirm that Windows reports normal Internet access; have the helper capture
/// the current settings and apply the change; watch what Windows reports about connectivity;
/// tell the helper to keep the change, or to put the previous settings back when Windows no
/// longer reports Internet access.
/// </para>
/// <para>
/// Windows alone decides whether there is Internet access. This class never contacts any
/// server to find out. It runs unelevated: only the helper changes settings.
/// </para>
/// <para>
/// A change is started only by a call to one of the public methods, which the app makes only
/// when the user chose the action. Nothing here reacts to network events.
/// </para>
/// </remarks>
public sealed class DnsChangeCoordinator
{
    /// <summary>
    /// How long Windows is watched after a change before the change may be kept, when no
    /// test lookup follows the watch: <c>Use Windows Defaults</c>, and a provider when the
    /// app has no way to make the lookup.
    /// </summary>
    public static readonly TimeSpan MinimumObservationTime = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How long Windows is watched after a provider was set before the test lookup is
    /// made (owner decision 132, 2026-12-13: one second; decision 127 had made it three,
    /// and before that it was <see cref="MinimumObservationTime"/>).
    /// </summary>
    /// <remarks>
    /// The watch alone cannot show that DNS works: Windows can go on reporting Internet
    /// access for minutes while no DNS server answers (issue 12). The lookup that follows
    /// is what shows it, so the watch before it only has to give Windows a moment to put
    /// the new settings to use and to notice a connection that is gone. One second
    /// rests on a measurement (acceptance run on build 0.1.1161.0, five tries on one
    /// guest): Windows sent the next lookup to Quad9 at most 0.09 seconds after the
    /// helper had written the settings, and no lookup started after that went to the
    /// old server. A connection that drops later than this watch and the lookup, and
    /// before the old eight seconds, is no longer a reason to put the change back.
    /// </remarks>
    public static readonly TimeSpan MinimumObservationTimeBeforeALookup = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long Windows is given to report Internet access again before the change is rolled
    /// back. Shorter than <see cref="ElevatedHelperProtocolConstants.AppDecisionDeadline"/>.
    /// </summary>
    public static readonly TimeSpan MaximumObservationTime = TimeSpan.FromSeconds(30);

    /// <summary>How often the connectivity Windows reports is read while watching.</summary>
    public static readonly TimeSpan ObservationInterval = TimeSpan.FromSeconds(1);

    /// <summary>The longest a test lookup may take after a change before it counts as unanswered.</summary>
    public static readonly TimeSpan MaximumAnswerCheckTime = TimeSpan.FromSeconds(8);

    /// <summary>
    /// The latest moment, counted from the change, by which the decision is made. It leaves
    /// a margin before <see cref="ElevatedHelperProtocolConstants.AppDecisionDeadline"/>,
    /// when the helper would put the previous settings back by itself.
    /// </summary>
    public static readonly TimeSpan LatestDecisionTime = TimeSpan.FromSeconds(36);

    private readonly IElevatedHelperClient elevatedHelperClient;
    private readonly IWindowsConnectivityMonitor windowsConnectivityMonitor;
    private readonly Func<TimeSpan, Task> waitAsync;
    private readonly IDnsAnswerCheck? dnsAnswerCheck;

    /// <summary>Creates a coordinator.</summary>
    /// <param name="elevatedHelperClient">Starts the elevated helper.</param>
    /// <param name="windowsConnectivityMonitor">Reads the connectivity Windows reports.</param>
    /// <param name="waitAsync">Test seam for waiting; null waits in real time.</param>
    /// <param name="dnsAnswerCheck">
    /// Makes the one test lookup after a provider is set. Null leaves that check out, and a
    /// change is then judged by the connectivity Windows reports alone.
    /// </param>
    public DnsChangeCoordinator(
        IElevatedHelperClient elevatedHelperClient,
        IWindowsConnectivityMonitor windowsConnectivityMonitor,
        Func<TimeSpan, Task>? waitAsync = null,
        IDnsAnswerCheck? dnsAnswerCheck = null)
    {
        this.dnsAnswerCheck = dnsAnswerCheck;
        ArgumentNullException.ThrowIfNull(elevatedHelperClient);
        ArgumentNullException.ThrowIfNull(windowsConnectivityMonitor);

        this.elevatedHelperClient = elevatedHelperClient;
        this.windowsConnectivityMonitor = windowsConnectivityMonitor;
        this.waitAsync = waitAsync ?? (duration => Task.Delay(duration));
    }

    /// <summary>
    /// Sets the active Wi-Fi and Ethernet connections to one of the profiles that ship with
    /// DNS Guardian.
    /// SIDE EFFECT: shows a Windows elevation prompt and, when approved, changes DNS settings.
    /// </summary>
    /// <param name="profile">The profile to set.</param>
    /// <param name="reportChangeAppliedAndWatched">
    /// Called, on any thread, once the helper has applied the change and the watch of the
    /// connection begins, so that the app can say so. It decides nothing.
    /// </param>
    public async Task<DnsChangeResult> ApplyProfileAsync(DnsProfile profile, Action? reportChangeAppliedAndWatched = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // Checked here with the helper's own rule, so that a profile the helper would
        // refuse never causes an elevation prompt.
        if (ElevatedHelperRequestValidator.FindApprovedProfile(profile.ProfileId) is null)
        {
            return DnsChangeResult.CreateNothingWasChanged($"{profile.DisplayName} is not a provider DNS Guardian sets.");
        }

        ElevatedHelperRequest request = CreateRequest(ElevatedHelperOperation.ApplyApprovedDnsProfile, profile.ProfileId);

        // Captive portal rule: secure DNS is never applied while Windows reports anything
        // other than normal Internet access. There would also be no working baseline to
        // compare against afterwards.
        if (!windowsConnectivityMonitor.ReadCurrentConnectivityState().HasNormalInternetAccess)
        {
            return DnsChangeResult.CreateNothingWasChanged(
                "Windows does not report normal Internet access right now. If this network needs you to sign in, sign in first and then try again.");
        }

        // Windows can go on reporting Internet access for minutes while no DNS server
        // answers (issue 12). So before a provider is kept, Windows is asked to look up one
        // name through it: the provider's own.
        bool serversDidNotAnswer = false;
        Uri? dnsOverHttpsAddress = null;
        bool isLookupMadeAfterTheWatch = dnsAnswerCheck is not null
            && Uri.TryCreate(profile.DnsOverHttpsTemplate, UriKind.Absolute, out dnsOverHttpsAddress)
            && dnsOverHttpsAddress.HostNameType == UriHostNameType.Dns;
        async Task<ElevatedHelperOperation> DecideAfterWatchingConnectivityAndLookingUpAsync()
        {
            reportChangeAppliedAndWatched?.Invoke();

            // The shorter watch only where the lookup follows it: the lookup is what
            // shows that the provider answers (MinimumObservationTimeBeforeALookup).
            (ElevatedHelperOperation decision, TimeSpan watchedTime) = await WatchConnectivityAsync(
                isLookupMadeAfterTheWatch ? MinimumObservationTimeBeforeALookup : MinimumObservationTime).ConfigureAwait(false);
            if (decision != ElevatedHelperOperation.KeepAppliedChange || !isLookupMadeAfterTheWatch)
            {
                return decision;
            }

            TimeSpan timeLeft = LatestDecisionTime - watchedTime;
            TimeSpan timeLimit = timeLeft < MaximumAnswerCheckTime ? timeLeft : MaximumAnswerCheckTime;
            if (await dnsAnswerCheck!.DoesALookupGetAnAnswerAsync(dnsOverHttpsAddress!.Host, timeLimit).ConfigureAwait(false))
            {
                return ElevatedHelperOperation.KeepAppliedChange;
            }

            serversDidNotAnswer = true;
            return ElevatedHelperOperation.RollBackAppliedChange;
        }

        ElevatedHelperLaunchResult launchResult = await elevatedHelperClient.RunAsync(request, DecideAfterWatchingConnectivityAndLookingUpAsync).ConfigureAwait(false);

        if (serversDidNotAnswer && launchResult.Response?.Outcome == ElevatedHelperOutcome.RolledBack)
        {
            return new DnsChangeResult(
                DnsChangeOutcome.RolledBack,
                DnsChangeResultSeverity.Warning,
                ChangeWasUndoneTitle,
                $"A test lookup through {profile.DisplayName} got no answer, so your previous settings were put back. Try again later.",
                launchResult.Response.Detail);
        }

        return DescribeResult(
            launchResult,
            completedTitle: $"{profile.DisplayName} is set on {DnsChangeResultDescriber.AllManagedConnections}",
            completedMessage: DnsChangeResultDescriber.KeptChangeWords,
            noChangeNeededMessage: $"Your Wi-Fi and Ethernet connections were already set to {profile.DisplayName}.",
            rolledBackMessage: $"Windows stopped reporting Internet access after {profile.DisplayName} was set, so your previous settings were put back.");
    }

    /// <summary>
    /// Sets the active Wi-Fi and Ethernet connections to take their DNS servers from the network.
    /// SIDE EFFECT: shows a Windows elevation prompt and, when approved, changes DNS settings.
    /// </summary>
    /// <remarks>
    /// Unlike applying a profile this is allowed without Internet access, because it is the
    /// way out when a network's sign-in page cannot be reached. In that case there is no
    /// working connection to lose, so the change is kept without watching.
    /// </remarks>
    /// <param name="reportChangeAppliedAndWatched">
    /// Called, on any thread, once the helper has applied the change and the watch of the
    /// connection begins. Not called when there was no Internet access to watch.
    /// </param>
    public async Task<DnsChangeResult> UseAutomaticDnsAsync(Action? reportChangeAppliedAndWatched = null)
    {
        bool hadInternetAccessBeforeChange = windowsConnectivityMonitor.ReadCurrentConnectivityState().HasNormalInternetAccess;

        Func<Task<ElevatedHelperOperation>> decideWhetherToKeepAsync = hadInternetAccessBeforeChange
            ? () =>
            {
                reportChangeAppliedAndWatched?.Invoke();
                return DecideAfterWatchingConnectivityAsync();
            }
            : () => Task.FromResult(ElevatedHelperOperation.KeepAppliedChange);

        ElevatedHelperRequest request = CreateRequest(ElevatedHelperOperation.UseAutomaticDns, profileId: null);
        ElevatedHelperLaunchResult launchResult = await elevatedHelperClient.RunAsync(request, decideWhetherToKeepAsync).ConfigureAwait(false);

        return DescribeResult(
            launchResult,
            completedTitle: "DNS now comes from the network",
            completedMessage: "Your Wi-Fi and Ethernet connections take their DNS servers from the network. Lookups are not encrypted unless the network provides that.",
            noChangeNeededMessage: "Your connections already take their DNS servers from the network.",
            rolledBackMessage: "Windows stopped reporting Internet access after the change, so your previous settings were put back.");
    }

    /// <summary>
    /// Puts back the settings captured before DNS Guardian's most recent change.
    /// SIDE EFFECT: shows a Windows elevation prompt and, when approved, changes DNS settings.
    /// </summary>
    public async Task<DnsChangeResult> RestorePreviousSettingsAsync()
    {
        ElevatedHelperRequest request = CreateRequest(ElevatedHelperOperation.RestorePreviousDnsSettings, profileId: null);
        ElevatedHelperLaunchResult launchResult = await elevatedHelperClient.RunAsync(request, decideWhetherToKeepAsync: null).ConfigureAwait(false);

        return DescribeResult(
            launchResult,
            completedTitle: "Your previous settings were put back",
            completedMessage: DnsChangeResultDescriber.StateAboveIsWhatWindowsReports,
            noChangeNeededMessage: "There are no previous settings to put back.",
            rolledBackMessage: "Windows stopped reporting Internet access after the change, so the settings from before it were put back.");
    }

    /// <summary>
    /// After applying a profile, says in plain language when Windows is not using it on one
    /// of the user's connections, or returns null when every connection uses it with
    /// encryption (PRD section 21: configured is not the same as verified).
    /// </summary>
    /// <param name="observation">An observation made after the change.</param>
    /// <param name="profile">The profile that was applied.</param>
    public static string? FindProfileVerificationProblem(DnsObservation observation, DnsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(profile);

        List<ObservedNetworkAdapter> managementCandidates = observation.ManagementCandidates.ToList();
        if (managementCandidates.Count == 0)
        {
            return $"Windows reports no active Wi-Fi or Ethernet connection to check. {DnsChangeResultDescriber.StateAboveIsWhatWindowsReports}";
        }

        foreach (ObservedNetworkAdapter adapter in managementCandidates)
        {
            // Windows lists three fixed placeholder addresses on an adapter that has no
            // IPv6 DNS server. Nobody configured them, so they are not counted.
            List<ObservedDnsServer> dnsServers = adapter.GetDnsServers(AddressFamily.InterNetwork)
                .Concat(adapter.GetDnsServers(AddressFamily.InterNetworkV6))
                .Where(server => !server.IsWindowsPlaceholderAddress)
                .ToList();

            bool usesOnlyProfileServers = dnsServers.Count > 0
                && dnsServers.All(server => profile.AllResolvers.Contains(server.ServerAddress));
            bool isEveryServerEncrypted = dnsServers.All(server =>
                server.EncryptionConfiguration == DnsServerEncryptionConfiguration.DnsOverHttpsRequired);

            if (!usesOnlyProfileServers || !isEveryServerEncrypted)
            {
                return $"Windows does not report {profile.DisplayName} with encryption on {adapter.Configuration.AdapterDisplayName}. {DnsChangeResultDescriber.StateAboveIsWhatWindowsReports}";
            }
        }

        return null;
    }

    /// <summary>
    /// Watches the connectivity Windows reports and decides whether the change stays.
    /// </summary>
    /// <remarks>
    /// The change is kept once Windows has been watched for the minimum time and reports
    /// normal Internet access. If Windows has not reported Internet access by the end of the
    /// maximum time, the change is rolled back. Windows may take a moment to notice that DNS
    /// stopped working, which is why the first seconds are never enough to keep a change.
    /// No test lookup follows this watch, so the minimum is the longer one.
    /// </remarks>
    private async Task<ElevatedHelperOperation> DecideAfterWatchingConnectivityAsync()
    {
        return (await WatchConnectivityAsync(MinimumObservationTime).ConfigureAwait(false)).Decision;
    }

    private async Task<(ElevatedHelperOperation Decision, TimeSpan WatchedTime)> WatchConnectivityAsync(TimeSpan minimumObservationTime)
    {
        for (TimeSpan watchedTime = ObservationInterval; watchedTime <= MaximumObservationTime; watchedTime += ObservationInterval)
        {
            await waitAsync(ObservationInterval).ConfigureAwait(false);

            bool hasWatchedLongEnough = watchedTime >= minimumObservationTime;
            if (hasWatchedLongEnough && windowsConnectivityMonitor.ReadCurrentConnectivityState().HasNormalInternetAccess)
            {
                return (ElevatedHelperOperation.KeepAppliedChange, watchedTime);
            }
        }

        return (ElevatedHelperOperation.RollBackAppliedChange, MaximumObservationTime);
    }

    private static ElevatedHelperRequest CreateRequest(ElevatedHelperOperation operation, string? profileId)
    {
        return new ElevatedHelperRequest(
            ElevatedHelperProtocolConstants.CurrentProtocolVersion,
            Guid.NewGuid(),
            operation,
            profileId);
    }

    /// <summary>The title of the result of a change that was made and put back. The History row for it says the same.</summary>
    public const string ChangeWasUndoneTitle = "The change was undone";

    private static DnsChangeResult DescribeResult(
        ElevatedHelperLaunchResult launchResult,
        string completedTitle,
        string completedMessage,
        string noChangeNeededMessage,
        string rolledBackMessage)
    {
        switch (launchResult.Status)
        {
            case ElevatedHelperLaunchStatus.HelperResponded when launchResult.Response is not null:
                break;

            case ElevatedHelperLaunchStatus.ElevationDeclinedByUser:
                return new DnsChangeResult(DnsChangeOutcome.ElevationDeclined, DnsChangeResultSeverity.Informational, DnsChangeResult.NothingWasChangedTitle, "You declined the Windows prompt.", null);

            case ElevatedHelperLaunchStatus.HelperExecutableMissing or ElevatedHelperLaunchStatus.HelperFailedToStart:
                return new DnsChangeResult(DnsChangeOutcome.Failed, DnsChangeResultSeverity.Warning, DnsChangeResult.NothingWasChangedTitle, "The part of DNS Guardian that changes settings could not be started.", launchResult.Detail);

            default:
                return DnsChangeResult.CreateOutcomeUnknown(launchResult.Detail);
        }

        ElevatedHelperResponse response = launchResult.Response;
        return response.Outcome switch
        {
            ElevatedHelperOutcome.Succeeded => new DnsChangeResult(DnsChangeOutcome.Completed, DnsChangeResultSeverity.Informational, completedTitle, completedMessage, response.Detail),

            ElevatedHelperOutcome.NoChangeNeeded => new DnsChangeResult(DnsChangeOutcome.NoChangeNeeded, DnsChangeResultSeverity.Informational, DnsChangeResult.NothingWasChangedTitle, noChangeNeededMessage, response.Detail),

            ElevatedHelperOutcome.RolledBack => new DnsChangeResult(DnsChangeOutcome.RolledBack, DnsChangeResultSeverity.Warning, ChangeWasUndoneTitle, rolledBackMessage, response.Detail),

            // The recovery instructions are never shortened: this is the one result after
            // which the Internet may not work and the app cannot say how the settings stand.
            ElevatedHelperOutcome.RollbackFailed => new DnsChangeResult(
                DnsChangeOutcome.RollbackFailed,
                DnsChangeResultSeverity.Error,
                "Your previous settings may not be back",
                "DNS Guardian tried to put them back and could not confirm that it worked. If the Internet does not work, open Windows Settings, Network & internet, choose your connection, and set DNS server assignment to Automatic.",
                response.Detail),

            // Not a failure: the saved setting is kept and waits for its own network.
            ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork => new DnsChangeResult(
                DnsChangeOutcome.Failed,
                DnsChangeResultSeverity.Warning,
                "Not put back on this Wi-Fi network",
                DescribeRestoreWaitingForTheOtherNetwork(response.WaitingForNetworkName),
                response.Detail),

            ElevatedHelperOutcome.Failed
                or ElevatedHelperOutcome.RejectedInvalidRequest
                or ElevatedHelperOutcome.RejectedNotElevated
                or ElevatedHelperOutcome.RejectedUnsafeHelper => new DnsChangeResult(
                    DnsChangeOutcome.Failed,
                    DnsChangeResultSeverity.Warning,
                    "The change could not be made",
                    DnsChangeResultDescriber.StateAboveIsWhatWindowsReports,
                    response.Detail),

            // An answer that should not be the last one, such as "awaiting decision".
            _ => DnsChangeResult.CreateOutcomeUnknown(response.Detail),
        };
    }

    /// <summary>
    /// Says only what is known: that the saved setting belongs to another Wi-Fi network, and
    /// which one when the helper found its name. The name comes from outside this class's
    /// control, so it is shown only when it is short and holds no control characters.
    /// </summary>
    public static string DescribeRestoreWaitingForTheOtherNetwork(string? waitingForNetworkName)
    {
        const string end = " so this network was not changed.";
        if (waitingForNetworkName is { Length: > 0 and <= 64 } && !waitingForNetworkName.Any(char.IsControl))
        {
            return $"The saved setting belongs to the Wi-Fi network \u201c{waitingForNetworkName}\u201d, not the one you are connected to now,{end} Connect to \u201c{waitingForNetworkName}\u201d and choose Restore previous settings again.";
        }

        return $"The saved setting belongs to a different Wi-Fi network than the one you are connected to now,{end} Connect to that network and choose Restore previous settings again.";
    }
}
