using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;

namespace DnsGuardian.Windows.ElevatedHelper;

/// <summary>
/// Runs the elevated helper for one operation and returns its last response.
/// </summary>
/// <remarks>
/// <para>
/// SIDE EFFECT: calling <see cref="RunAsync"/> makes Windows show an elevation
/// (UAC) prompt. Call it only for an action the user explicitly asked for, after the UI has
/// explained why elevation is needed (PRD section 19).
/// </para>
/// <para>
/// SECURITY BOUNDARY: this class runs in the unelevated app. It starts one fixed executable
/// that ships next to the app; the path is never taken from user input. The helper is given
/// only the name of a one-time pipe. The helper lives only as long as the one operation.
/// </para>
/// <para>
/// DEADLINES: once the request has been sent nothing here can be cancelled, so a change is
/// never abandoned part-way by the app. The app's decision is due within
/// <see cref="ElevatedHelperProtocolConstants.AppDecisionDeadline"/>, which is shorter than
/// the time the helper waits for it.
/// </para>
/// </remarks>
public sealed class ElevatedHelperLauncher : IElevatedHelperClient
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
    /// Starts the helper with a Windows elevation prompt, sends the request, and returns the
    /// helper's last response. When the helper applied a change and waits to be told whether
    /// to keep it, <paramref name="decideWhetherToKeepAsync"/> is asked and its answer sent.
    /// </summary>
    /// <inheritdoc cref="IElevatedHelperClient.RunAsync" path="/param"/>
    public async Task<ElevatedHelperLaunchResult> RunAsync(
        ElevatedHelperRequest request,
        Func<Task<ElevatedHelperOperation>>? decideWhetherToKeepAsync)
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
            // Started from another thread than the caller's. Windows shows its elevation
            // prompt inside this call, which does not return until the prompt is answered.
            // Made on the window's own thread, as it was until build 0.1.1159.0, the call
            // left the app unable to answer Windows for as long as the prompt was open: an
            // update that began meanwhile waited half a minute and then ended the app by
            // force, recorded as an "Application Hang" (acceptance run on 0.1.1159.0, step
            // af6). What is started, and how, is unchanged.
            helperProcess = await Task.Run(() => Process.Start(new ProcessStartInfo(helperExecutablePath)
            {
                // "runas" asks Windows to show the elevation prompt. It requires shell execution.
                UseShellExecute = true,
                Verb = "runas",
                Arguments = pipeName,
                WindowStyle = ProcessWindowStyle.Hidden,
            })).ConfigureAwait(false);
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
            return await ExchangeWithHelperAsync(serverPipe, helperProcess, request, decideWhetherToKeepAsync).ConfigureAwait(false);
        }
    }

    private static async Task<ElevatedHelperLaunchResult> ExchangeWithHelperAsync(
        NamedPipeServerStream serverPipe,
        Process helperProcess,
        ElevatedHelperRequest request,
        Func<Task<ElevatedHelperOperation>>? decideWhetherToKeepAsync)
    {
        try
        {
            if (!await WaitForHelperConnectionAsync(serverPipe, helperProcess).ConfigureAwait(false))
            {
                return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.UnexpectedPeerRejected, null, "Only unexpected processes connected to the helper channel." + DescribeHelperExit(helperProcess));
            }

            ElevatedHelperResponse response = await SendAndReceiveAsync(serverPipe, request).ConfigureAwait(false);

            if (response.Outcome == ElevatedHelperOutcome.ChangeAppliedAwaitingDecision)
            {
                ElevatedHelperOperation decision = await DecideWithinDeadlineAsync(decideWhetherToKeepAsync).ConfigureAwait(false);
                ElevatedHelperRequest decisionRequest = new(ElevatedHelperProtocolConstants.CurrentProtocolVersion, Guid.NewGuid(), decision);
                response = await SendAndReceiveAsync(serverPipe, decisionRequest).ConfigureAwait(false);
            }

            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperResponded, response, response.Detail);
        }
        catch (OperationCanceledException)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperDidNotRespond, null, "The elevated helper did not respond in time." + DescribeHelperExit(helperProcess));
        }
        catch (Exception exchangeException) when (exchangeException is IOException or InvalidDataException)
        {
            return new ElevatedHelperLaunchResult(ElevatedHelperLaunchStatus.HelperDidNotRespond, null, "The exchange with the elevated helper failed." + DescribeHelperExit(helperProcess));
        }
    }

    /// <summary>
    /// Waits for the helper this launcher started to connect.
    /// </summary>
    /// <returns>False when the time ran out and only other processes had connected.</returns>
    /// <exception cref="OperationCanceledException">Nothing connected in time.</exception>
    private static async Task<bool> WaitForHelperConnectionAsync(NamedPipeServerStream serverPipe, Process helperProcess)
    {
        using CancellationTokenSource timeoutSource = new(ElevatedHelperProtocolConstants.PeerResponseTimeout);

        // Only the process this launcher just started may take part in the exchange. Any
        // other process that connects is disconnected and the wait continues, so that
        // another program cannot block the helper merely by connecting first.
        bool wasUnexpectedPeerSeen = false;
        while (true)
        {
            try
            {
                await serverPipe.WaitForConnectionAsync(timeoutSource.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (wasUnexpectedPeerSeen)
            {
                return false;
            }

            if (NamedPipePeerIdentity.TryGetClientProcessId(serverPipe) == helperProcess.Id)
            {
                return true;
            }

            wasUnexpectedPeerSeen = true;
            serverPipe.Disconnect();
        }
    }

    /// <summary>Sends one request and reads the response to it, each exchange with its own time limit.</summary>
    private static async Task<ElevatedHelperResponse> SendAndReceiveAsync(NamedPipeServerStream serverPipe, ElevatedHelperRequest request)
    {
        using CancellationTokenSource timeoutSource = new(ElevatedHelperProtocolConstants.PeerResponseTimeout);

        await ElevatedHelperMessageSerializer.WriteRequestAsync(serverPipe, request, timeoutSource.Token).ConfigureAwait(false);
        ElevatedHelperResponse response = await ElevatedHelperMessageSerializer.ReadResponseAsync(serverPipe, timeoutSource.Token).ConfigureAwait(false);

        if (response.RequestId != request.RequestId)
        {
            throw new InvalidDataException("The helper answered a different request.");
        }

        return response;
    }

    /// <summary>
    /// Asks the caller whether the applied change stays. Anything other than a clear "keep"
    /// in time (no decision function, a late answer, an error, an unexpected value) means
    /// the previous settings are put back.
    /// </summary>
    private static async Task<ElevatedHelperOperation> DecideWithinDeadlineAsync(Func<Task<ElevatedHelperOperation>>? decideWhetherToKeepAsync)
    {
        if (decideWhetherToKeepAsync is null)
        {
            return ElevatedHelperOperation.RollBackAppliedChange;
        }

        try
        {
            // WaitAsync throws TimeoutException when the deadline passes, which the catch
            // below turns into a rollback.
            ElevatedHelperOperation decision = await decideWhetherToKeepAsync()
                .WaitAsync(ElevatedHelperProtocolConstants.AppDecisionDeadline)
                .ConfigureAwait(false);

            return decision == ElevatedHelperOperation.KeepAppliedChange
                ? ElevatedHelperOperation.KeepAppliedChange
                : ElevatedHelperOperation.RollBackAppliedChange;
        }
#pragma warning disable CA1031 // Any failure to decide must end in a rollback, whatever its type.
        catch (Exception)
#pragma warning restore CA1031
        {
            return ElevatedHelperOperation.RollBackAppliedChange;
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
    /// Creates the pipe the helper connects to. Only the local Administrators group may
    /// connect, and never from another computer.
    /// </summary>
    /// <remarks>
    /// The elevated helper always holds the Administrators group, whether the current user
    /// approved the prompt, a standard user entered another administrator's credentials, or
    /// Windows Administrator Protection ran it under its own account. The current user is
    /// deliberately not granted access: the unelevated app already holds the server end, and
    /// no other program running as the user has any business connecting.
    /// </remarks>
    internal static NamedPipeServerStream CreateSingleUsePipe(string pipeName)
    {
        PipeSecurity pipeSecurity = new();
        pipeSecurity.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));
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
