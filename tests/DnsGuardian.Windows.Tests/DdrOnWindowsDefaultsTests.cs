using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.ElevatedHelper;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// What the helper does with Windows' DDR setting when it sets a connection to Windows
/// defaults: set it on with no fallback, read it back, roll it back, restore it. The source
/// is the approved plan for DNG-110 piece 3 (DDR under Windows defaults); the fake
/// environment stands in for Windows, so no real setting changes.
/// </summary>
public sealed class DdrOnWindowsDefaultsTests
{
    // Flags Windows reports: 0 off, 1 on without fallback, 3 on with fallback, 7 on with
    // fallback and non-blocking.
    private const uint DdrOff = 0;
    private const uint DdrOnWithFallbackAndNonBlocking = 7;

    private readonly FakePrivilegedDnsEnvironment environment = new();
    private readonly PrivilegedDnsChanger dnsChanger;

    public DdrOnWindowsDefaultsTests()
    {
        dnsChanger = new PrivilegedDnsChanger(environment);
    }

    private static AdapterDnsSettings WithDdr(AdapterDnsSettings settings, uint? flags)
    {
        return settings with { DesignatedResolverDiscovery = flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null };
    }

    private static AdapterDnsSettings AutomaticWithDdr(uint? flags) => WithDdr(AdapterDnsSettings.Automatic, flags);

    [Fact]
    public void UseWindowsDefaults_OnAnAdapterWithDdrOff_SetsServersToAutomaticAndDdrOnWithoutFallback()
    {
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WithDdr(DnsChangeTestData.ManualRouterSettings, DdrOff));

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        AdapterDnsSettings written = environment.GetCurrentSettings(adapterId);
        Assert.Empty(written.Ipv4Servers);
        Assert.True(written.DesignatedResolverDiscovery!.IsOn);
        Assert.False(written.DesignatedResolverDiscovery.AllowsFallbackToPlaintext);
        Assert.Equal(1u, written.DesignatedResolverDiscovery.Flags);
    }

    [Fact]
    public void UseWindowsDefaults_ReadsTheDdrSettingBackAfterTheWrite()
    {
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", AutomaticWithDdr(DdrOff));
        environment.AcceptWritesWithoutApplyingThem(adapterId);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        // The servers were already automatic: only the DDR value differs, and Windows
        // reporting success without showing it is a failure, not a change.
        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Equal(DdrOff, environment.GetCurrentSettings(adapterId).DesignatedResolverDiscovery!.Flags);
        Assert.Contains("does not report them as set", result.Detail);
    }

    [Fact]
    public void UseWindowsDefaults_WhenOnlyDdrDiffers_StillChangesTheAdapter()
    {
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", AutomaticWithDdr(DdrOff));

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        Assert.Equal(1u, environment.GetCurrentSettings(adapterId).DesignatedResolverDiscovery!.Flags);
    }

    [Fact]
    public void UseWindowsDefaults_WhenDdrIsAlreadyOnWithoutFallbackAndServersAreAutomatic_NeedsNoChange()
    {
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", AutomaticWithDdr(1));

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, result.Outcome);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
    }

    [Fact]
    public void UseWindowsDefaults_OnAnAdapterThatReportsNoDdr_WritesNoDdrSetting()
    {
        // A Windows without DDR reports no setting; the helper must not invent one.
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WithDdr(DnsChangeTestData.ManualRouterSettings, null));

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        Assert.Null(environment.GetCurrentSettings(adapterId).DesignatedResolverDiscovery);
        Assert.All(
            environment.CallLog.Where(call => call.Kind == FakeEnvironmentCallKind.WriteSettings),
            call => Assert.Null(call.Settings!.DesignatedResolverDiscovery));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(DdrOff)]
    [InlineData(1u)]
    [InlineData(DdrOnWithFallbackAndNonBlocking)]
    public void UseQuad9_LeavesTheAdaptersDdrSettingAsItWas(uint? flagsBefore)
    {
        // Never DDR in place of the Quad9 setting, and never a DDR value set beside it.
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WithDdr(DnsChangeTestData.ManualRouterSettings, flagsBefore));

        PrivilegedDnsChangeResult result = dnsChanger.Apply(DnsChangeTestData.Quad9Settings);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        AdapterDnsSettings written = environment.GetCurrentSettings(adapterId);
        Assert.Equal(DnsChangeTestData.Quad9Settings.Ipv4Servers, written.Ipv4Servers);
        Assert.Equal(flagsBefore, written.DesignatedResolverDiscovery?.Flags);
    }

    [Fact]
    public void RollBack_PutsBackServersAndTheExactDdrValue()
    {
        AdapterDnsSettings before = WithDdr(DnsChangeTestData.ManualRouterSettings, DdrOnWithFallbackAndNonBlocking);
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", before);
        AppliedDnsChange appliedChange = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery).AppliedChange!;
        Assert.Equal(1u, environment.GetCurrentSettings(adapterId).DesignatedResolverDiscovery!.Flags);

        PrivilegedDnsChangeResult result = dnsChanger.RollBack(appliedChange);

        Assert.Equal(ElevatedHelperOutcome.RolledBack, result.Outcome);
        DnsChangeTestData.AssertSameSettings(before, environment.GetCurrentSettings(adapterId));
        Assert.Equal(DdrOnWithFallbackAndNonBlocking, environment.GetCurrentSettings(adapterId).DesignatedResolverDiscovery!.Flags);
    }

    [Fact]
    public void WhenTheWriteIsRefused_NeitherTheServersNorTheDdrSettingStayChanged()
    {
        AdapterDnsSettings before = WithDdr(DnsChangeTestData.ManualRouterSettings, DdrOff);
        Guid firstAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", before);
        Guid secondAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", before);
        environment.RefuseEveryWrite(secondAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        DnsChangeTestData.AssertSameSettings(before, environment.GetCurrentSettings(firstAdapterId));
        DnsChangeTestData.AssertSameSettings(before, environment.GetCurrentSettings(secondAdapterId));
    }

    [Fact]
    public void SavedSettings_HoldTheDdrValueBeforeTheChange()
    {
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WithDdr(DnsChangeTestData.ManualRouterSettings, DdrOnWithFallbackAndNonBlocking));

        dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        AdapterDnsSnapshot saved = Assert.Single(environment.StoredSnapshot.Adapters);
        Assert.Equal(adapterId, saved.AdapterId);
        Assert.Equal(DdrOnWithFallbackAndNonBlocking, saved.SettingsBeforeChange.DesignatedResolverDiscovery!.Flags);
    }

    [Fact]
    public void Restore_PutsBackServersAndTheExactDdrValue_AndOnlyOnAnAdapterThatHasOne()
    {
        AdapterDnsSettings withDdr = WithDdr(DnsChangeTestData.ManualRouterSettings, DdrOnWithFallbackAndNonBlocking);
        AdapterDnsSettings withoutDdr = WithDdr(DnsChangeTestData.ManualRouterSettings, null);
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", withDdr);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", withoutDdr);
        dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        DnsChangeTestData.AssertSameSettings(withDdr, environment.GetCurrentSettings(wifiAdapterId));
        DnsChangeTestData.AssertSameSettings(withoutDdr, environment.GetCurrentSettings(ethernetAdapterId));
        Assert.Null(environment.GetCurrentSettings(ethernetAdapterId).DesignatedResolverDiscovery);
    }

    [Fact]
    public void UseWindowsDefaults_WhenTheAdaptersDdrFlagsAreUnknownToThisBuild_ChangesNothing()
    {
        // A flag this build does not know cannot be put back faithfully.
        Guid adapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WithDdr(DnsChangeTestData.ManualRouterSettings, 0x80));

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Equal(0x80u, environment.GetCurrentSettings(adapterId).DesignatedResolverDiscovery!.Flags);
    }
}
