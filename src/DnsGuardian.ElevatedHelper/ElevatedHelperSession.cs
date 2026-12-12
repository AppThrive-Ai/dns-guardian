using System.IO.Pipes;
using System.Security.Principal;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Windows.BlockedLookups;
using DnsGuardian.Windows.ElevatedHelper;

namespace DnsGuardian.ElevatedHelper;

/// <summary>Process exit codes of the elevated helper.</summary>
internal enum ElevatedHelperExitCode
{
    /// <summary>A response was sent to the app. The response says whether the operation succeeded.</summary>
    ResponseSent = 0,

    /// <summary>The command line did not contain exactly one valid pipe name.</summary>
    InvalidCommandLine = 2,

    /// <summary>The process that created the pipe is not the DNS Guardian app.</summary>
    UntrustedCaller = 3,

    /// <summary>The exchange with the app failed or timed out. No setting was left changed by this run.</summary>
    ExchangeFailed = 4,

    /// <summary>
    /// A change was applied and the app did not say whether to keep it, so the helper put
    /// the previous settings back by itself, and confirmed them.
    /// </summary>
    RolledBackWithoutDecision = 5,

    /// <summary>
    /// A change was applied, no decision arrived, and the helper could not confirm that the
    /// previous settings were put back.
    /// </summary>
    RollbackWithoutDecisionFailed = 6,
}

/// <summary>
/// What the helper established about itself before it will change anything.
/// </summary>
/// <param name="IsProcessElevated">The process holds administrator rights.</param>
/// <param name="IsCompiledAheadOfTime">
/// The helper was compiled to native code. A helper running on the .NET runtime can be made
/// to load other code through environment variables an unelevated program controls, so only
/// the natively compiled build may change DNS (docs/security-model.md, release gate 1).
/// </param>
/// <param name="IsRunningFromProtectedFolder">
/// The helper's own folder can be changed only by administrators, as the installed app's
/// folder can. A copy placed anywhere else does not act (release gate 2).
/// </param>
internal sealed record HelperSafetyFacts(
    bool IsProcessElevated,
    bool IsCompiledAheadOfTime,
    bool IsRunningFromProtectedFolder)
{
    /// <summary>True when every condition for changing DNS holds.</summary>
    internal bool MayChangeDns => IsProcessElevated && IsCompiledAheadOfTime && IsRunningFromProtectedFolder;
}

/// <summary>
/// Handles the helper's one operation: connect, confirm the caller, read, validate, act,
/// answer, and for a DNS change wait to be told whether to keep it.
/// </summary>
/// <remarks>
/// <para>
/// SECURITY BOUNDARY: everything received from the pipe is untrusted until validated. The
/// helper performs at most one operation from the fixed <see cref="ElevatedHelperOperation"/>
/// list and then ends. It never runs commands, scripts, or other executables.
/// </para>
/// <para>
/// DEADLINES: reading and validating can time out, and nothing has been changed then. Once
/// the helper starts changing settings it does not look at any timer or cancellation until
/// every adapter is either changed or put back. After a change it waits a limited time for
/// the decision, and puts the previous settings back by itself when none arrives.
/// </para>
/// </remarks>
internal static class ElevatedHelperSession
{
    /// <summary>
    /// Runs one operation.
    /// </summary>
    /// <param name="pipeName">The one-time pipe name received on the command line.</param>
    /// <param name="trustedAppExecutablePath">The only executable the helper accepts requests from.</param>
    /// <param name="safetyFacts">What the helper established about itself.</param>
    /// <param name="dnsChanger">The code that changes DNS settings.</param>
    /// <param name="lookupEventAccess">
    /// The code that gives and takes away the permission to read DNS lookup events.
    /// Always handed in, never made here: a test that forgot it would otherwise change
    /// the PC it runs on.
    /// </param>
    /// <param name="cancellationToken">Cancels waiting for the first request only.</param>
    internal static async Task<ElevatedHelperExitCode> RunAsync(
        string pipeName,
        string trustedAppExecutablePath,
        HelperSafetyFacts safetyFacts,
        PrivilegedDnsChanger dnsChanger,
        DnsLookupEventAccess lookupEventAccess,
        CancellationToken cancellationToken)
    {
        if (!IsValidPipeName(pipeName))
        {
            return ElevatedHelperExitCode.InvalidCommandLine;
        }

        // The pipe server is an unelevated process. Anonymous impersonation level ensures it
        // can never borrow this process's administrator identity through the connection.
        using NamedPipeClientStream clientPipe = new(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Anonymous);

        PrivilegedDnsChangeResult firstResult;
        Guid firstRequestId;
        try
        {
            using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(ElevatedHelperProtocolConstants.PeerResponseTimeout);

            await clientPipe.ConnectAsync(timeoutSource.Token).ConfigureAwait(false);

            // Defence in depth only. This stops a casual program from starting the helper
            // and driving it after the user approves the familiar DNS Guardian prompt. It
            // is NOT a security boundary: code running as the same user can inject into the
            // genuine app or falsify the path this check reads. Every request must
            // therefore be safe to perform even when it comes from a hostile caller
            // (see docs/security-model.md, "What the helper may trust").
            int? callerProcessId = NamedPipePeerIdentity.TryGetServerProcessId(clientPipe);
            if (callerProcessId is null || !NamedPipePeerIdentity.IsProcessRunningExecutable(callerProcessId.Value, trustedAppExecutablePath))
            {
                return ElevatedHelperExitCode.UntrustedCaller;
            }

            ElevatedHelperRequest request = await ElevatedHelperMessageSerializer.ReadRequestAsync(clientPipe, timeoutSource.Token).ConfigureAwait(false);

            // From here until the response is ready nothing is cancelled: a change that has
            // started is finished or put back, never abandoned part-way.
            firstRequestId = request.RequestId;
            firstResult = HandleFirstRequestWithoutThrowing(request, safetyFacts, dnsChanger, lookupEventAccess);

        }
        catch (Exception exchangeException) when (exchangeException is IOException or InvalidDataException or OperationCanceledException or TimeoutException or UnauthorizedAccessException)
        {
            return ElevatedHelperExitCode.ExchangeFailed;
        }

        try
        {
            await WriteResponseAsync(clientPipe, firstRequestId, firstResult, safetyFacts).ConfigureAwait(false);
        }
        catch (Exception exchangeException) when (exchangeException is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The answer could not be delivered. When a change was applied this is not the
            // end: the decision step below finds the pipe closed and rolls the change back.
            if (firstResult.AppliedChange is null)
            {
                return ElevatedHelperExitCode.ExchangeFailed;
            }
        }

        if (firstResult.AppliedChange is null)
        {
            return ElevatedHelperExitCode.ResponseSent;
        }

        return await CompleteAppliedChangeAsync(clientPipe, firstResult.AppliedChange, safetyFacts, dnsChanger).ConfigureAwait(false);
    }

    /// <summary>
    /// Performs the first request and turns an unexpected error into a failure answer, so
    /// the app is told to re-read the settings instead of being left waiting.
    /// </summary>
    /// <remarks>
    /// <see cref="PrivilegedDnsChanger"/> does not throw once it has written to an adapter,
    /// so an error that arrives here happened before any change, while reading.
    /// </remarks>
    private static PrivilegedDnsChangeResult HandleFirstRequestWithoutThrowing(ElevatedHelperRequest request, HelperSafetyFacts safetyFacts, PrivilegedDnsChanger dnsChanger, DnsLookupEventAccess lookupEventAccess)
    {
        try
        {
            return HandleFirstRequest(request, safetyFacts, dnsChanger, lookupEventAccess);
        }
#pragma warning disable CA1031 // The helper must answer whatever went wrong.
        catch (Exception unexpectedException)
#pragma warning restore CA1031
        {
            // The operations about DNS lookup events write to Windows in two steps, so
            // "nothing was changed" cannot be promised for them.
            return new PrivilegedDnsChangeResult(
                ElevatedHelperOutcome.Failed,
                ElevatedHelperRequestValidator.IsAboutDnsLookupEvents(request.Operation)
                    ? $"The helper stopped on an unexpected error ({unexpectedException.GetType().Name}). Switch the feature off to make sure nothing of the permission is left."
                    : $"The helper stopped on an unexpected error while reading the current settings ({unexpectedException.GetType().Name}). Nothing was changed.");
        }
    }

    /// <summary>Validates the first request of a run and performs it.</summary>
    /// <param name="request">The request, untrusted.</param>
    /// <param name="safetyFacts">What this copy of the helper found out about itself.</param>
    /// <param name="dnsChanger">Performs the operations that change DNS settings.</param>
    /// <param name="lookupEventAccess">Performs the two operations about DNS lookup events. Always handed in, so that no test reaches Windows by forgetting it.</param>
    internal static PrivilegedDnsChangeResult HandleFirstRequest(ElevatedHelperRequest request, HelperSafetyFacts safetyFacts, PrivilegedDnsChanger dnsChanger, DnsLookupEventAccess lookupEventAccess)
    {
        string? rejectionReason = ElevatedHelperRequestValidator.FindRejectionReason(request);
        if (rejectionReason is not null)
        {
            return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.RejectedInvalidRequest, rejectionReason);
        }

        if (ElevatedHelperRequestValidator.IsDecision(request.Operation))
        {
            return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.RejectedInvalidRequest, "There is no applied change to keep or roll back.");
        }

        if (!safetyFacts.IsProcessElevated)
        {
            return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.RejectedNotElevated, "The helper is not running with administrator rights.");
        }

        if (request.Operation == ElevatedHelperOperation.ReportHelperStatus)
        {
            return new PrivilegedDnsChangeResult(
                ElevatedHelperOutcome.Succeeded,
                "The helper is running with administrator rights. No system setting was changed. "
                + (safetyFacts.MayChangeDns
                    ? "This build of the helper is able to change DNS settings."
                    : $"This build of the helper will refuse to change DNS settings (compiled ahead of time: {DescribeYesNo(safetyFacts.IsCompiledAheadOfTime)}; running from a protected folder: {DescribeYesNo(safetyFacts.IsRunningFromProtectedFolder)})."));
        }

        // SECURITY: the two operations about DNS lookup events change no DNS setting, but
        // they change who may do what on this PC, so they pass the same checks as a DNS
        // change: only a copy of the helper that is compiled ahead of time and runs from
        // a folder only administrators can change may perform them. They take nothing
        // from the request: whom the permission is for is asked of Windows.
        if (ElevatedHelperRequestValidator.IsAboutDnsLookupEvents(request.Operation))
        {
            if (!safetyFacts.MayChangeDns)
            {
                return new PrivilegedDnsChangeResult(
                    ElevatedHelperOutcome.RejectedUnsafeHelper,
                    $"This copy of the helper is not allowed to change who may see lookups (compiled ahead of time: {DescribeYesNo(safetyFacts.IsCompiledAheadOfTime)}; running from a protected folder: {DescribeYesNo(safetyFacts.IsRunningFromProtectedFolder)}). Nothing was changed.");
            }

            DnsLookupEventAccessResult accessResult = request.Operation == ElevatedHelperOperation.AllowReadingDnsLookupEvents
                ? lookupEventAccess.Allow()
                : lookupEventAccess.StopAllowing();
            return new PrivilegedDnsChangeResult(accessResult.Outcome, accessResult.Detail);
        }

        // SECURITY: every operation below changes DNS settings.
        if (!safetyFacts.MayChangeDns)
        {
            return new PrivilegedDnsChangeResult(
                ElevatedHelperOutcome.RejectedUnsafeHelper,
                $"This copy of the helper is not allowed to change DNS settings (compiled ahead of time: {DescribeYesNo(safetyFacts.IsCompiledAheadOfTime)}; running from a protected folder: {DescribeYesNo(safetyFacts.IsRunningFromProtectedFolder)}). Nothing was changed.");
        }

        switch (request.Operation)
        {
            case ElevatedHelperOperation.ApplyApprovedDnsProfile:
                // The validator already confirmed the identifier; it is looked up again here
                // so that the settings applied can only ever come from the approved table.
                DnsProfile? approvedProfile = ElevatedHelperRequestValidator.FindApprovedProfile(request.ProfileId);
                return approvedProfile is null
                    ? new PrivilegedDnsChangeResult(ElevatedHelperOutcome.RejectedInvalidRequest, "The request does not name an approved DNS profile.")
                    : dnsChanger.Apply(AdapterDnsSettings.ForProfile(approvedProfile));

            case ElevatedHelperOperation.UseAutomaticDns:
                return dnsChanger.Apply(AdapterDnsSettings.Automatic);

            case ElevatedHelperOperation.RestorePreviousDnsSettings:
                return dnsChanger.RestorePrevious();

            default:
                // Unreachable while the validator and this switch agree; kept so that a newly
                // added operation without a handler is refused rather than silently ignored.
                return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.RejectedInvalidRequest, "The requested operation is not implemented.");
        }
    }

    /// <summary>
    /// Waits for the decision about an applied change and carries it out. Only a valid
    /// "keep" that arrives in time keeps the change. Everything else (a rollback request,
    /// silence, a closed pipe, a malformed or unexpected message) puts the previous settings back.
    /// </summary>
    private static async Task<ElevatedHelperExitCode> CompleteAppliedChangeAsync(
        NamedPipeClientStream clientPipe,
        AppliedDnsChange appliedChange,
        HelperSafetyFacts safetyFacts,
        PrivilegedDnsChanger dnsChanger)
    {
        ElevatedHelperRequest? decisionRequest = null;
        try
        {
            using CancellationTokenSource decisionTimeoutSource = new(ElevatedHelperProtocolConstants.HelperDecisionTimeout);
            decisionRequest = await ElevatedHelperMessageSerializer.ReadRequestAsync(clientPipe, decisionTimeoutSource.Token).ConfigureAwait(false);
        }
        catch (Exception exchangeException) when (exchangeException is IOException or InvalidDataException or OperationCanceledException or ObjectDisposedException)
        {
            // Handled below: no decision means roll back.
        }

        bool isValidKeepDecision =
            decisionRequest is not null
            && ElevatedHelperRequestValidator.FindRejectionReason(decisionRequest) is null
            && decisionRequest.Operation == ElevatedHelperOperation.KeepAppliedChange;

        PrivilegedDnsChangeResult finalResult = isValidKeepDecision
            ? PrivilegedDnsChanger.Keep(appliedChange)
            : dnsChanger.RollBack(appliedChange);

        bool wasDecisionReceived = decisionRequest is not null && ElevatedHelperRequestValidator.FindRejectionReason(decisionRequest) is null;
        if (wasDecisionReceived)
        {
            try
            {
                await WriteResponseAsync(clientPipe, decisionRequest!.RequestId, finalResult, safetyFacts).ConfigureAwait(false);
                return ElevatedHelperExitCode.ResponseSent;
            }
            catch (Exception exchangeException) when (exchangeException is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // The work is done either way; only the report could not be delivered.
            }
        }

        return finalResult.Outcome switch
        {
            ElevatedHelperOutcome.Succeeded => ElevatedHelperExitCode.ResponseSent,
            ElevatedHelperOutcome.RolledBack => ElevatedHelperExitCode.RolledBackWithoutDecision,
            _ => ElevatedHelperExitCode.RollbackWithoutDecisionFailed,
        };
    }

    private static async Task WriteResponseAsync(NamedPipeClientStream clientPipe, Guid requestId, PrivilegedDnsChangeResult result, HelperSafetyFacts safetyFacts)
    {
        using CancellationTokenSource timeoutSource = new(ElevatedHelperProtocolConstants.PeerResponseTimeout);
        ElevatedHelperResponse response = new(requestId, result.Outcome, safetyFacts.IsProcessElevated, result.Detail);
        await ElevatedHelperMessageSerializer.WriteResponseAsync(clientPipe, response, timeoutSource.Token).ConfigureAwait(false);
    }

    private static string DescribeYesNo(bool value) => value ? "yes" : "no";

    /// <summary>
    /// Accepts only the exact shape the app generates: the fixed prefix followed by a GUID
    /// in 32-hexadecimal-digit form. Anything else on the command line is rejected.
    /// </summary>
    internal static bool IsValidPipeName(string? pipeName)
    {
        if (pipeName is null || !pipeName.StartsWith(ElevatedHelperProtocolConstants.PipeNamePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string uniqueSuffix = pipeName[ElevatedHelperProtocolConstants.PipeNamePrefix.Length..];
        return Guid.TryParseExact(uniqueSuffix, "N", out _);
    }
}
