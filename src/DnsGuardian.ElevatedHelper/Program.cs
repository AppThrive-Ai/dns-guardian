using DnsGuardian.ElevatedHelper;

// Entry point of the elevated helper. The only accepted input is one pipe name.
// See ElevatedHelperSession for the security rules.

if (args.Length != 1)
{
    return (int)ElevatedHelperExitCode.InvalidCommandLine;
}

// The app and the helper are installed side by side in the same read-only package folder,
// so the trusted caller is the app executable next to this one.
const string AppExecutableFileName = "DnsGuardian.App.exe";
string trustedAppExecutablePath = Path.Combine(AppContext.BaseDirectory, AppExecutableFileName);

ElevatedHelperExitCode exitCode = await ElevatedHelperSession.RunAsync(
    pipeName: args[0],
    trustedAppExecutablePath,
    isProcessElevated: Environment.IsPrivilegedProcess,
    CancellationToken.None);

return (int)exitCode;
