using System.IO.Pipes;
using System.Security.Principal;
using DnsGuardian.Core.ElevatedHelperProtocol;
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

    /// <summary>The exchange with the app failed or timed out.</summary>
    ExchangeFailed = 4,
}

/// <summary>
/// Handles the helper's single request: connect, confirm the caller, read, validate, act, answer.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: everything received from the pipe is untrusted until validated. The
/// helper performs at most one operation from the fixed <see cref="ElevatedHelperOperation"/>
/// list and then ends. It never runs commands, scripts, or other executables.
/// </remarks>
internal static class ElevatedHelperSession
{
    /// <summary>
    /// Runs one exchange.
    /// </summary>
    /// <param name="pipeName">The one-time pipe name received on the command line.</param>
    /// <param name="trustedAppExecutablePath">The only executable the helper accepts requests from.</param>
    /// <param name="isProcessElevated">Whether this process holds administrator rights.</param>
    /// <param name="cancellationToken">Cancels the exchange.</param>
    internal static async Task<ElevatedHelperExitCode> RunAsync(
        string pipeName,
        string trustedAppExecutablePath,
        bool isProcessElevated,
        CancellationToken cancellationToken)
    {
        if (!IsValidPipeName(pipeName))
        {
            return ElevatedHelperExitCode.InvalidCommandLine;
        }

        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(ElevatedHelperProtocolConstants.PeerResponseTimeout);

        // The pipe server is an unelevated process. Anonymous impersonation level ensures it
        // can never borrow this process's administrator identity through the connection.
        using NamedPipeClientStream clientPipe = new(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Anonymous);

        try
        {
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
            ElevatedHelperResponse response = HandleRequest(request, isProcessElevated);
            await ElevatedHelperMessageSerializer.WriteResponseAsync(clientPipe, response, timeoutSource.Token).ConfigureAwait(false);

            return ElevatedHelperExitCode.ResponseSent;
        }
        catch (Exception exchangeException) when (exchangeException is IOException or InvalidDataException or OperationCanceledException or TimeoutException or UnauthorizedAccessException)
        {
            return ElevatedHelperExitCode.ExchangeFailed;
        }
    }

    /// <summary>Validates the request and performs the one requested operation.</summary>
    internal static ElevatedHelperResponse HandleRequest(ElevatedHelperRequest request, bool isProcessElevated)
    {
        string? rejectionReason = ElevatedHelperRequestValidator.FindRejectionReason(request);
        if (rejectionReason is not null)
        {
            return new ElevatedHelperResponse(request.RequestId, ElevatedHelperOutcome.RejectedInvalidRequest, isProcessElevated, rejectionReason);
        }

        if (!isProcessElevated)
        {
            return new ElevatedHelperResponse(request.RequestId, ElevatedHelperOutcome.RejectedNotElevated, isProcessElevated, "The helper is not running with administrator rights.");
        }

        return request.Operation switch
        {
            ElevatedHelperOperation.ReportHelperStatus => new ElevatedHelperResponse(
                request.RequestId,
                ElevatedHelperOutcome.Succeeded,
                isProcessElevated,
                "The helper is running with administrator rights. No system setting was changed."),

            // Unreachable while the validator and this switch agree; kept so that a newly
            // added operation without a handler is refused rather than silently ignored.
            _ => new ElevatedHelperResponse(request.RequestId, ElevatedHelperOutcome.RejectedInvalidRequest, isProcessElevated, "The requested operation is not implemented."),
        };
    }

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
