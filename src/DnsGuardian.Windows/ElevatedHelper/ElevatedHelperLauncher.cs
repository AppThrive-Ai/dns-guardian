using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using DnsGuardian.Core.ElevatedHelperProtocol;

namespace DnsGuardian.Windows.ElevatedHelper;

/// <summary>
/// Runs the elevated helper for exactly one request and returns its response.
/// </summary>
/// <remarks>
/// <para>
/// SIDE EFFECT: calling <see cref="RunSingleRequestAsync"/> makes Windows show an elevation
/// (UAC) prompt. Call it only for an action the user explicitly asked for, after the UI has
/// explained why elevation is needed (PRD section 19).
/// </para>
/// <para>
/// SECURITY BOUNDARY: this class runs in the unelevated app. It starts one fixed executable
/// that ships next to the app; the path is never taken from user input. The helper is given
/// only the name of a one-time pipe. The helper lives only as long as the single exchange.
/// </para>
/// </remarks>
public sealed class ElevatedHelperLauncher
{
    private const int WindowsErrorCancelledByUser = 1223;

    private readonly string helperExecutablePath;

    /// <summary>Creates a launcher for the helper that ships in the app's own installation folder.</summary>
    public ElevatedHelperLauncher()
        : this(Path.Combine(AppContext.BaseDirectory, ElevatedHelperProtocolConstants.HelperExecutableFileName))
    {
    }

    /// <summary>Test seam: lets tests point at a helper built elsewhere. Not reachable from the app.</summary>
    internal ElevatedHelperLauncher(string helperExecutablePath)
    {
        this.helperExecutablePath = helperExecutablePath;
    }

    /// <summary>
    /// Starts the helper with a Windows elevation prompt, sends one request, and waits for one response.
    /// </summary>
    public async Task<ElevatedHelperLaunchResult> RunSingleRequestAsync(ElevatedHelperRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!File.Exists(helperExecutablePath))
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperExecutableMissing, null, "The elevated helper is missing from the installation.");
        }

        string pipeName = ElevatedHelperProtocolConstants.PipeNamePrefix + Guid.NewGuid().ToString("N");

        NamedPipeServerStream serverPipe;
        try
        {
            serverPipe = CreateSingleUsePipe(pipeName);
        }
        catch (Exception pipeException) when (pipeException is IOException or UnauthorizedAccessException)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperFailedToStart, null, "The channel to the elevated helper could not be created.");
        }

        using NamedPipeServerStream ownedServerPipe = serverPipe;

        Process? helperProcess;
        try
        {
            helperProcess = Process.Start(new ProcessStartInfo(helperExecutablePath)
            {
                // "runas" asks Windows to show the elevation prompt. It requires shell execution.
                UseShellExecute = true,
                Verb = "runas",
                Arguments = pipeName,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        catch (Win32Exception startException) when (startException.NativeErrorCode == WindowsErrorCancelledByUser)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.ElevationDeclinedByUser, null, "The elevation prompt was declined. Nothing was changed.");
        }
        catch (Win32Exception startException)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperFailedToStart, null, $"Windows could not start the elevated helper (error {startException.NativeErrorCode}).");
        }

        if (helperProcess is null)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperFailedToStart, null, "Windows did not start the elevated helper.");
        }

        using (helperProcess)
        {
            return await ExchangeWithHelperAsync(serverPipe, helperProcess, request, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<ElevatedHelperLaunchResult> ExchangeWithHelperAsync(
        NamedPipeServerStream serverPipe,
        Process helperProcess,
        ElevatedHelperRequest request,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(ElevatedHelperProtocolConstants.PeerResponseTimeout);

        try
        {
            // Only the process this method just started may take part in the exchange. Any
            // other process that connects is disconnected and the wait continues, so that
            // another program cannot block the helper merely by connecting first.
            bool wasUnexpectedPeerSeen = false;
            while (true)
            {
                try
                {
                    await serverPipe.WaitForConnectionAsync(timeoutSource.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (wasUnexpectedPeerSeen && !cancellationToken.IsCancellationRequested)
                {
                    return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.UnexpectedPeerRejected, null, "Only unexpected processes connected to the helper channel." + DescribeHelperExit(helperProcess));
                }

                if (NamedPipePeerIdentity.TryGetClientProcessId(serverPipe) == helperProcess.Id)
                {
                    break;
                }

                wasUnexpectedPeerSeen = true;
                serverPipe.Disconnect();
            }

            await ElevatedHelperMessageSerializer.WriteRequestAsync(serverPipe, request, timeoutSource.Token).ConfigureAwait(false);
            ElevatedHelperResponse response = await ElevatedHelperMessageSerializer.ReadResponseAsync(serverPipe, timeoutSource.Token).ConfigureAwait(false);

            if (response.RequestId != request.RequestId)
            {
                return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperDidNotRespond, null, "The helper answered a different request.");
            }

            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperResponded, response, response.Detail);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperDidNotRespond, null, "The elevated helper did not respond in time." + DescribeHelperExit(helperProcess));
        }
        catch (Exception exchangeException) when (exchangeException is IOException or InvalidDataException)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperDidNotRespond, null, "The exchange with the elevated helper failed." + DescribeHelperExit(helperProcess));
        }
    }

    /// <summary>
    /// Adds the helper's exit code to a failure message when the helper has already ended.
    /// The exit code says which of the helper's own checks stopped it.
    /// </summary>
    private static string DescribeHelperExit(Process helperProcess)
    {
        try
        {
            return helperProcess.WaitForExit(TimeSpan.FromSeconds(2))
                ? $" The helper ended with exit code {helperProcess.ExitCode}."
                : " The helper is still running.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            return " The helper's exit code could not be read.";
        }
    }

    /// <summary>
    /// Creates the pipe the helper connects to. Access is granted to the current user and to
    /// the local Administrators group only.
    /// </summary>
    /// <remarks>
    /// Administrators is included because a standard user elevates by entering a different
    /// administrator's credentials; the helper then runs as that administrator, not as the
    /// current user, and must still be able to connect.
    /// </remarks>
    private static NamedPipeServerStream CreateSingleUsePipe(string pipeName)
    {
        using WindowsIdentity currentUser = WindowsIdentity.GetCurrent();

        PipeSecurity pipeSecurity = new();
        pipeSecurity.AddAccessRule(new PipeAccessRule(
            currentUser.User!,
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        pipeSecurity.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            // FirstPipeInstance makes creation fail if another process already created a pipe
            // with this name, so the app can never end up sharing the name with an impostor.
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            inBufferSize: 0,
            outBufferSize: 0,
            pipeSecurity);
    }
}
