using DnsGuardian.Core.ManagedEnvironment;
using DnsGuardian.Windows.ManagedEnvironment;
using Windows.Win32.NetworkManagement.NetManagement;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The reader only reads, and reports what Windows does not say as unknown rather than
/// guessing. A workgroup, which every home PC is in, is not a domain.
/// </summary>
public sealed class WindowsManagedEnvironmentReaderTests(ITestOutputHelper testOutput)
{
    [Fact]
    public void ADomain_IsJoined_AndAWorkgroupOrNothing_IsNot()
    {
        Assert.Equal(DomainJoinState.Joined, WindowsManagedEnvironmentReader.InterpretJoinStatus(NETSETUP_JOIN_STATUS.NetSetupDomainName));
        Assert.Equal(DomainJoinState.NotJoined, WindowsManagedEnvironmentReader.InterpretJoinStatus(NETSETUP_JOIN_STATUS.NetSetupWorkgroupName));
        Assert.Equal(DomainJoinState.NotJoined, WindowsManagedEnvironmentReader.InterpretJoinStatus(NETSETUP_JOIN_STATUS.NetSetupUnjoined));
    }

    [Fact]
    public void AJoinStatusWindowsCouldNotDetermine_IsUnknown()
    {
        Assert.Equal(DomainJoinState.Unknown, WindowsManagedEnvironmentReader.InterpretJoinStatus(NETSETUP_JOIN_STATUS.NetSetupUnknownStatus));
        Assert.Equal(DomainJoinState.Unknown, WindowsManagedEnvironmentReader.InterpretJoinStatus((NETSETUP_JOIN_STATUS)99));
    }

    [Fact]
    public void AJoinedDevice_AndAnAddedWorkAccount_AreToldApart()
    {
        // The difference matters: a work account on a personal PC is not an organization's PC.
        Assert.Equal(EntraJoinState.DeviceJoined, WindowsManagedEnvironmentReader.InterpretEntraJoinType(DSREG_JOIN_TYPE.DSREG_DEVICE_JOIN));
        Assert.Equal(EntraJoinState.WorkAccountRegistered, WindowsManagedEnvironmentReader.InterpretEntraJoinType(DSREG_JOIN_TYPE.DSREG_WORKPLACE_JOIN));
        Assert.Equal(EntraJoinState.Unknown, WindowsManagedEnvironmentReader.InterpretEntraJoinType(DSREG_JOIN_TYPE.DSREG_UNKNOWN_JOIN));
    }

    [Fact]
    public void ReadingTheSignalsOnThisComputer_SucceedsWithoutElevation()
    {
        // Reads the real state of the machine the tests run on. What comes back depends on
        // that machine, so only "every value is a defined one" is asserted.
        ManagedEnvironmentSignals signals = new WindowsManagedEnvironmentReader().ReadSignals();

        testOutput.WriteLine(
            $"Domain: {signals.DomainJoinState}. Entra: {signals.EntraJoinState}. Device management: {signals.IsEnrolledInDeviceManagement?.ToString() ?? "unknown"}. " +
            $"Policy rules: {signals.PolicyNameResolutionRuleCount}. Local rules: {signals.LocalNameResolutionRuleCount}. Policy DNS client settings: {signals.HasPolicyDnsClientSettings}.");

        Assert.True(Enum.IsDefined(signals.DomainJoinState));
        Assert.True(Enum.IsDefined(signals.EntraJoinState));
        Assert.True(signals.PolicyNameResolutionRuleCount >= 0);
        Assert.True(signals.LocalNameResolutionRuleCount >= 0);
    }
}
