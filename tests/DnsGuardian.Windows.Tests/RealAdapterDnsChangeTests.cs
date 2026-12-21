using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Profiles;
using DnsGuardian.ElevatedHelper;
using DnsGuardian.Windows.DnsConfiguration;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The only tests that really change DNS settings. They exist because the write path cannot
/// be proven any other way: they set a real adapter's DNS servers through Windows, read them
/// back, and put the original settings back.
/// </summary>
/// <remarks>
/// They never run on a developer's or a user's PC. They run only when the environment
/// variable <c>DNSGUARDIAN_RUN_DNS_CHANGE_TESTS</c> is "1", which only the CI workflow sets,
/// on a throwaway virtual machine that is deleted after the job. Everywhere else they are
/// reported as skipped.
/// </remarks>
public sealed class RealAdapterDnsChangeTests
{
    private const string OptInEnvironmentVariable = "DNSGUARDIAN_RUN_DNS_CHANGE_TESTS";

    private static void SkipUnlessExplicitlyAllowed()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable(OptInEnvironmentVariable) == "1",
            $"Changes real DNS settings. Runs only on the CI virtual machine, where {OptInEnvironmentVariable} is 1.");

        Assert.True(Environment.IsPrivilegedProcess, "Changing DNS settings requires administrator rights.");
    }

    private static NetworkAdapterDnsConfiguration FindActiveAdapterWithDns()
    {
        NetworkAdapterDnsConfiguration? adapter = NetworkAdapterDnsReader.ReadAllAdapters()
            .Where(candidate => candidate.IsOperational && candidate.EffectiveIpv4DnsServers.Count > 0)
            .FirstOrDefault(candidate => AdapterPolicy.Assess(candidate).Category != AdapterCategory.Loopback);

        Assert.NotNull(adapter);
        return adapter;
    }

    private static void WriteAndExpectToReadBack(Guid adapterId, AdapterDnsSettings settings, string description)
    {
        string? writeProblem = WindowsAdapterDnsSettingsAccess.TryWrite(adapterId, settings);
        Assert.True(writeProblem is null, $"Writing {description} failed: {writeProblem}");

        AdapterDnsSettings? settingsReadBack = WindowsAdapterDnsSettingsAccess.TryRead(adapterId);
        Assert.True(settings.HasSameSettingsAs(settingsReadBack), $"After writing {description}, Windows reports different settings: {Describe(settingsReadBack)}");
    }

    private static string Describe(AdapterDnsSettings? settings)
    {
        if (settings is null)
        {
            return "unreadable";
        }

        string servers = string.Join(",", settings.Ipv4Servers.Concat(settings.Ipv6Servers));
        string dnsOverHttps = string.Join(";", settings.DnsOverHttpsServerSettings.Select(setting =>
            $"{setting.ServerAddress}={setting.DnsOverHttpsTemplate ?? "(known-server list)"} fallback={setting.AllowsFallbackToPlaintext}"));
        return $"servers [{servers}] DNS over HTTPS [{dnsOverHttps}]";
    }

    [Fact]
    public void SettingsWrittenThroughWindows_AreReadBackExactly_AndTheOriginalIsRestored()
    {
        SkipUnlessExplicitlyAllowed();

        NetworkAdapterDnsConfiguration adapter = FindActiveAdapterWithDns();
        AdapterDnsSettings? originalSettings = WindowsAdapterDnsSettingsAccess.TryRead(adapter.AdapterId);
        Assert.NotNull(originalSettings);
        Assert.Null(originalSettings.FindProblem());

        AdapterDnsSettings quad9Settings = AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure);
        AdapterDnsSettings quad9WithFallback = AdapterDnsSettings.ForProfile(
            DnsProfile.Quad9Secure with { EncryptionBehavior = ProfileEncryptionBehavior.EncryptionPreferred });

        // The same servers with no encryption at all. Written after the encrypted form, it
        // proves that Windows does not keep the earlier DNS-over-HTTPS setting of a server,
        // which a faithful restore depends on.
        AdapterDnsSettings quad9WithoutEncryption = new(quad9Settings.Ipv4Servers, quad9Settings.Ipv6Servers, []);

        // A server Windows has never heard of, with its own DNS-over-HTTPS address: the form
        // a provider the user added takes. The addresses are reserved for documentation, so
        // no real server is involved; only the settings are written and read back.
        System.Net.IPAddress userAddedIpv4Server = System.Net.IPAddress.Parse("203.0.113.53");
        System.Net.IPAddress userAddedIpv6Server = System.Net.IPAddress.Parse("2001:db8::53");
        const string UserAddedDnsOverHttpsTemplate = "https://dns.user-added-provider.example/dns-query";
        AdapterDnsSettings userAddedProviderSettings = new(
            [userAddedIpv4Server],
            [userAddedIpv6Server],
            [
                new DnsOverHttpsServerSetting(userAddedIpv4Server, UserAddedDnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
                new DnsOverHttpsServerSetting(userAddedIpv6Server, UserAddedDnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
            ]);

        try
        {
            WriteAndExpectToReadBack(adapter.AdapterId, userAddedProviderSettings, "a provider the user added");
            WriteAndExpectToReadBack(adapter.AdapterId, quad9Settings, "Quad9 with encryption required");
            WriteAndExpectToReadBack(adapter.AdapterId, quad9WithFallback, "Quad9 with fallback allowed");
            WriteAndExpectToReadBack(adapter.AdapterId, quad9WithoutEncryption, "Quad9 servers without encryption");
            WriteAndExpectToReadBack(adapter.AdapterId, quad9Settings, "Quad9 with encryption required, again");
            WriteAndExpectToReadBack(adapter.AdapterId, AdapterDnsSettings.Automatic, "automatic DNS");
        }
        finally
        {
            WriteAndExpectToReadBack(adapter.AdapterId, originalSettings, "the original settings");
        }
    }

    [Fact]
    public void RealChanger_AppliesQuad9_ThenRollsBackToTheOriginalSettings()
    {
        SkipUnlessExplicitlyAllowed();

        PrivilegedDnsChanger dnsChanger = new(new WindowsPrivilegedDnsEnvironment());

        List<NetworkAdapterDnsConfiguration> managedAdapters = NetworkAdapterDnsReader.ReadAllAdapters()
            .Where(adapter => AdapterPolicy.Assess(adapter).IsManagementCandidate)
            .ToList();
        Assert.SkipWhen(managedAdapters.Count == 0, "This machine has no active hardware Wi-Fi or Ethernet adapter as Windows reports it.");

        Dictionary<Guid, AdapterDnsSettings> originalSettingsByAdapter = managedAdapters.ToDictionary(
            adapter => adapter.AdapterId,
            adapter => WindowsAdapterDnsSettingsAccess.TryRead(adapter.AdapterId)!);

        PrivilegedDnsChangeResult applyResult = dnsChanger.Apply(AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure));
        PrivilegedDnsChangeResult? rollbackResult = null;
        try
        {
            Assert.True(applyResult.Outcome == ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, $"Apply answered {applyResult.Outcome}: {applyResult.Detail}");
        }
        finally
        {
            if (applyResult.AppliedChange is not null)
            {
                rollbackResult = dnsChanger.RollBack(applyResult.AppliedChange);
            }
        }

        Assert.NotNull(rollbackResult);
        Assert.True(rollbackResult.Outcome == ElevatedHelperOutcome.RolledBack, $"Rollback answered {rollbackResult.Outcome}: {rollbackResult.Detail}");

        foreach ((Guid adapterId, AdapterDnsSettings originalSettings) in originalSettingsByAdapter)
        {
            Assert.True(originalSettings.HasSameSettingsAs(WindowsAdapterDnsSettingsAccess.TryRead(adapterId)), "An adapter was not returned to its original settings.");
        }
    }
    [Fact]
    public void RealChanger_UsesWindowsDefaultsWithDdr_ThenRollsBackServersAndTheDdrValue()
    {
        SkipUnlessExplicitlyAllowed();
        Assert.SkipUnless(
            Windows.Interop.DesignatedResolverDiscoveryAvailability.IsAvailableOnThisWindows,
            "This Windows has no DDR, so the helper writes no DDR setting here.");

        PrivilegedDnsChanger dnsChanger = new(new WindowsPrivilegedDnsEnvironment());
        List<NetworkAdapterDnsConfiguration> managedAdapters = NetworkAdapterDnsReader.ReadAllAdapters()
            .Where(adapter => AdapterPolicy.Assess(adapter).IsManagementCandidate)
            .ToList();
        Assert.SkipWhen(managedAdapters.Count == 0, "This machine has no active hardware Wi-Fi or Ethernet adapter as Windows reports it.");

        Dictionary<Guid, AdapterDnsSettings> originalSettingsByAdapter = managedAdapters.ToDictionary(
            adapter => adapter.AdapterId,
            adapter => WindowsAdapterDnsSettingsAccess.TryRead(adapter.AdapterId)!);

        PrivilegedDnsChangeResult applyResult = dnsChanger.Apply(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery);
        PrivilegedDnsChangeResult? rollbackResult = null;
        try
        {
            Assert.True(
                applyResult.Outcome is ElevatedHelperOutcome.ChangeAppliedAwaitingDecision or ElevatedHelperOutcome.NoChangeNeeded,
                $"Apply answered {applyResult.Outcome}: {applyResult.Detail}");

            foreach (Guid adapterId in originalSettingsByAdapter.Keys)
            {
                DesignatedResolverDiscoverySetting? ddrNow = WindowsAdapterDnsSettingsAccess.TryRead(adapterId)?.DesignatedResolverDiscovery;
                Assert.Equal(DesignatedResolverDiscoverySetting.OnWithoutFallback, ddrNow);
            }
        }
        finally
        {
            if (applyResult.AppliedChange is not null)
            {
                rollbackResult = dnsChanger.RollBack(applyResult.AppliedChange);
            }
        }

        if (applyResult.AppliedChange is not null)
        {
            Assert.NotNull(rollbackResult);
            Assert.True(rollbackResult.Outcome == ElevatedHelperOutcome.RolledBack, $"Rollback answered {rollbackResult.Outcome}: {rollbackResult.Detail}");
        }

        foreach ((Guid adapterId, AdapterDnsSettings originalSettings) in originalSettingsByAdapter)
        {
            Assert.True(originalSettings.HasSameSettingsAs(WindowsAdapterDnsSettingsAccess.TryRead(adapterId)), "An adapter was not returned to its original servers and DDR setting.");
        }
    }
}
