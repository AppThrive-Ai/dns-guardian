using System.Runtime.CompilerServices;
using DnsGuardian.ElevatedHelper;
using DnsGuardian.Windows.BlockedLookups;
using DnsGuardian.Windows.Security;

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

HelperSafetyFacts safetyFacts = new(
    IsProcessElevated: Environment.IsPrivilegedProcess,
    // A natively compiled program cannot generate code at run time. A program running on
    // the .NET runtime can, and that runtime is what environment variables can subvert.
    IsCompiledAheadOfTime: !RuntimeFeature.IsDynamicCodeSupported,
    IsRunningFromProtectedFolder: AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(AppContext.BaseDirectory));

ElevatedHelperExitCode exitCode = await ElevatedHelperSession.RunAsync(
    pipeName: args[0],
    trustedAppExecutablePath,
    safetyFacts,
    new PrivilegedDnsChanger(new WindowsPrivilegedDnsEnvironment()),

    // Making this touches nothing; it acts only when one of its two operations is asked for.
    new DnsLookupEventAccess(),
    CancellationToken.None);

return (int)exitCode;
