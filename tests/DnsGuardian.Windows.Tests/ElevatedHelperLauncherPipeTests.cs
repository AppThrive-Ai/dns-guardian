using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Windows.ElevatedHelper;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// Who may connect to the one-time pipe the app creates for the elevated helper. Only the
/// pipe is created; the helper is never started, so no elevation prompt is shown.
/// </summary>
public sealed class ElevatedHelperLauncherPipeTests
{
    private static string CreatePipeName()
    {
        return ElevatedHelperProtocolConstants.PipeNamePrefix + Guid.NewGuid().ToString("N");
    }

    private static List<PipeAccessRule> ReadAccessRules(NamedPipeServerStream pipe)
    {
        return pipe.GetAccessControl()
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>()
            .ToList();
    }

    [Fact]
    public void SingleUsePipe_AllowsOnlyTheAdministratorsGroupToConnect()
    {
        SecurityIdentifier administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
        using NamedPipeServerStream pipe = ElevatedHelperLauncher.CreateSingleUsePipe(CreatePipeName());

        List<PipeAccessRule> allowRules = ReadAccessRules(pipe)
            .Where(rule => rule.AccessControlType == AccessControlType.Allow)
            .ToList();

        PipeAccessRule onlyAllowRule = Assert.Single(allowRules);
        Assert.Equal(administrators, onlyAllowRule.IdentityReference);
    }

    [Fact]
    public void SingleUsePipe_DeniesConnectionsFromOtherComputers()
    {
        SecurityIdentifier network = new(WellKnownSidType.NetworkSid, null);
        using NamedPipeServerStream pipe = ElevatedHelperLauncher.CreateSingleUsePipe(CreatePipeName());

        Assert.Contains(
            ReadAccessRules(pipe),
            rule => rule.AccessControlType == AccessControlType.Deny && rule.IdentityReference.Equals(network));
    }

    [Fact]
    public void SingleUsePipe_GrantsNothingToTheCurrentUserByName()
    {
        // Other programs running as the user have no business connecting. The elevated
        // helper gets in through the Administrators group, never through the user's own identity.
        SecurityIdentifier currentUser = WindowsIdentity.GetCurrent().User!;
        using NamedPipeServerStream pipe = ElevatedHelperLauncher.CreateSingleUsePipe(CreatePipeName());

        Assert.DoesNotContain(
            ReadAccessRules(pipe),
            rule => rule.AccessControlType == AccessControlType.Allow && rule.IdentityReference.Equals(currentUser));
    }

    [Fact]
    public void SingleUsePipe_CannotBeCreatedTwiceUnderTheSameName()
    {
        // Proves the "first instance" protection: the app can never end up sharing its pipe
        // name with a pipe another program created first.
        string pipeName = CreatePipeName();
        using NamedPipeServerStream firstPipe = ElevatedHelperLauncher.CreateSingleUsePipe(pipeName);

        Assert.ThrowsAny<Exception>(() => ElevatedHelperLauncher.CreateSingleUsePipe(pipeName).Dispose());
    }
}
