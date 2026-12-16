using System.IO.Pipes;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.ElevatedHelper;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// Exercises the helper's request handling over a real named pipe, inside the test process.
/// No elevation prompt is shown and nothing on the system is changed: the helper's DNS-changing
/// code is given a <see cref="FakePrivilegedDnsEnvironment"/>.
/// </summary>
public sealed class ElevatedHelperSessionTests
{
    private static readonly HelperSafetyFacts SafeElevatedHelper = new(IsProcessElevated: true, IsCompiledAheadOfTime: true, IsRunningFromProtectedFolder: true);

    private readonly FakePrivilegedDnsEnvironment environment = new();

    private static CancellationToken TestCancellationToken => TestContext.Current.CancellationToken;

    private Task<ElevatedHelperExitCode> RunHelperAsync(string pipeName, string trustedAppExecutablePath, HelperSafetyFacts safetyFacts)
    {
        return ElevatedHelperSession.RunAsync(pipeName, trustedAppExecutablePath, safetyFacts, new PrivilegedDnsChanger(environment), TestCancellationToken);
    }

    private static string CreatePipeName()
    {
        return ElevatedHelperProtocolConstants.PipeNamePrefix + Guid.NewGuid().ToString("N");
    }

    private static ElevatedHelperRequest CreateStatusRequest()
    {
        return new ElevatedHelperRequest(
            ElevatedHelperProtocolConstants.CurrentProtocolVersion,
            Guid.NewGuid(),
            ElevatedHelperOperation.ReportHelperStatus);
    }

    private static NamedPipeServerStream CreateAppSidePipe(string pipeName)
    {
        return new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
    }

    [Fact]
    public async Task RequestFromTheTrustedApp_IsAnsweredOverThePipe()
    {
        string pipeName = CreatePipeName();
        ElevatedHelperRequest request = CreateStatusRequest();
        using NamedPipeServerStream appSidePipe = CreateAppSidePipe(pipeName);

        // The test process plays the app, so its own executable is the trusted caller.
        Task<ElevatedHelperExitCode> helperTask = RunHelperAsync(pipeName, Environment.ProcessPath!, SafeElevatedHelper);

        await appSidePipe.WaitForConnectionAsync(TestCancellationToken);
        await ElevatedHelperMessageSerializer.WriteRequestAsync(appSidePipe, request, TestCancellationToken);
        ElevatedHelperResponse response = await ElevatedHelperMessageSerializer.ReadResponseAsync(appSidePipe, TestCancellationToken);

        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await helperTask);
        Assert.Equal(request.RequestId, response.RequestId);
        Assert.Equal(ElevatedHelperOutcome.Succeeded, response.Outcome);
    }

    [Fact]
    public async Task RequestFromAnyOtherProgram_IsRefusedBeforeItIsRead()
    {
        string pipeName = CreatePipeName();
        using NamedPipeServerStream appSidePipe = CreateAppSidePipe(pipeName);

        // The app side starts waiting before the helper starts. This helper refuses and closes
        // its end at once, and a wait that Windows only begins after the helper has left fails
        // with "The pipe is being closed" (ERROR_NO_DATA) instead of reporting the connection.
        Task appSideConnectionTask = appSidePipe.WaitForConnectionAsync(TestCancellationToken);
        Task<ElevatedHelperExitCode> helperTask = RunHelperAsync(pipeName, @"C:\Program Files\SomewhereElse\DnsGuardian.App.exe", SafeElevatedHelper);

        await appSideConnectionTask;

        Assert.Equal(ElevatedHelperExitCode.UntrustedCaller, await helperTask);
        Assert.Empty(environment.CallLog);
    }

    [Fact]
    public async Task MalformedRequest_EndsTheSessionWithoutAResponse()
    {
        string pipeName = CreatePipeName();
        using NamedPipeServerStream appSidePipe = CreateAppSidePipe(pipeName);

        Task<ElevatedHelperExitCode> helperTask = RunHelperAsync(pipeName, Environment.ProcessPath!, SafeElevatedHelper);

        await appSidePipe.WaitForConnectionAsync(TestCancellationToken);
        await appSidePipe.WriteAsync(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F }, TestCancellationToken);

        Assert.Equal(ElevatedHelperExitCode.ExchangeFailed, await helperTask);
        Assert.Empty(environment.CallLog);
    }

    [Fact]
    public async Task HelperThatIsNotElevated_RefusesToActAndSaysItIsNotElevated()
    {
        string pipeName = CreatePipeName();
        ElevatedHelperRequest request = CreateStatusRequest();
        using NamedPipeServerStream appSidePipe = CreateAppSidePipe(pipeName);
        HelperSafetyFacts notElevatedHelper = SafeElevatedHelper with { IsProcessElevated = false };

        Task<ElevatedHelperExitCode> helperTask = RunHelperAsync(pipeName, Environment.ProcessPath!, notElevatedHelper);

        await appSidePipe.WaitForConnectionAsync(TestCancellationToken);
        await ElevatedHelperMessageSerializer.WriteRequestAsync(appSidePipe, request, TestCancellationToken);
        ElevatedHelperResponse response = await ElevatedHelperMessageSerializer.ReadResponseAsync(appSidePipe, TestCancellationToken);

        Assert.Equal(ElevatedHelperExitCode.ResponseSent, await helperTask);
        Assert.Equal(ElevatedHelperOutcome.RejectedNotElevated, response.Outcome);
        Assert.False(response.IsHelperProcessElevated);
    }

    [Fact]
    public void RequestThatFailsValidation_IsRejectedEvenWhenElevated()
    {
        ElevatedHelperRequest invalidRequest = CreateStatusRequest() with { Operation = (ElevatedHelperOperation)9999 };

        PrivilegedDnsChangeResult result = ElevatedHelperSession.HandleFirstRequest(invalidRequest, SafeElevatedHelper, new PrivilegedDnsChanger(environment));

        Assert.Equal(ElevatedHelperOutcome.RejectedInvalidRequest, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Empty(environment.CallLog);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SomeOtherPipe")]
    [InlineData("DnsGuardian.ElevatedHelper.")]
    [InlineData("DnsGuardian.ElevatedHelper.not-a-guid")]
    [InlineData(@"DnsGuardian.ElevatedHelper.0123456789abcdef0123456789abcdef\..\other")]
    public void PipeNameThatTheAppWouldNeverGenerate_IsRejected(string? pipeName)
    {
        Assert.False(ElevatedHelperSession.IsValidPipeName(pipeName));
    }

    [Fact]
    public void PipeNameInTheShapeTheAppGenerates_IsAccepted()
    {
        Assert.True(ElevatedHelperSession.IsValidPipeName(CreatePipeName()));
    }
}
