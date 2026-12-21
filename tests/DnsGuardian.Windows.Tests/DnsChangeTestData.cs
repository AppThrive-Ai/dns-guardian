using System.Net;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>Sample DNS settings and comparisons shared by the DNS-change tests.</summary>
internal static class DnsChangeTestData
{
    /// <summary>What applying the built-in Quad9 profile sets an adapter to.</summary>
    internal static AdapterDnsSettings Quad9Settings => AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure);

    /// <summary>
    /// What applying the built-in Quad9 profile sets a Wi-Fi adapter to: Quad9 for the
    /// connected network only, the adapter's own list left automatic.
    /// </summary>
    internal static AdapterDnsSettings Quad9SettingsOnWifi => Quad9Settings.ForConnectedNetworkOnly();

    /// <summary>A manually entered, unencrypted home-router address.</summary>
    internal static AdapterDnsSettings ManualRouterSettings => new([IPAddress.Parse("192.168.1.1")], [], []);

    /// <summary>
    /// Manually entered servers of another provider for both address families, with an
    /// explicit DNS-over-HTTPS address and fallback allowed: a configuration with every
    /// kind of detail a rollback has to put back.
    /// </summary>
    internal static AdapterDnsSettings ManualEncryptedSettings
    {
        get
        {
            IPAddress ipv4Server = IPAddress.Parse("1.1.1.1");
            IPAddress ipv6Server = IPAddress.Parse("2606:4700:4700::1111");
            const string DnsOverHttpsTemplate = "https://cloudflare-dns.com/dns-query";

            return new AdapterDnsSettings(
                [ipv4Server],
                [ipv6Server],
                [
                    new DnsOverHttpsServerSetting(ipv4Server, DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true),
                    new DnsOverHttpsServerSetting(ipv6Server, DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true),
                ]);
        }
    }

    /// <summary>A snapshot entry for an adapter that is not in any fake environment.</summary>
    internal static AdapterDnsSnapshot CreateSnapshotEntry(Guid adapterId, AdapterDnsSettings settingsBeforeChange)
    {
        return new AdapterDnsSnapshot(
            adapterId,
            "Earlier adapter",
            "Earlier adapter (fake adapter)",
            settingsBeforeChange,
            new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero),
            "0.1.0-earlier");
    }

    /// <summary>
    /// The settings records hold lists, which records compare by reference, so settings are
    /// compared with the product's own rule.
    /// </summary>
    internal static void AssertSameSettings(AdapterDnsSettings expectedSettings, AdapterDnsSettings? actualSettings)
    {
        Assert.True(
            WithoutAnEmptyNetworkPart(expectedSettings).HasSameSettingsAs(actualSettings is null ? null : WithoutAnEmptyNetworkPart(actualSettings)),
            $"Expected IPv4 [{string.Join(", ", expectedSettings.Ipv4Servers)}] IPv6 [{string.Join(", ", expectedSettings.Ipv6Servers)}] with {expectedSettings.DnsOverHttpsServerSettings.Count} DNS-over-HTTPS setting(s), "
            + (actualSettings is null
                ? "but there were no settings."
                : $"but found IPv4 [{string.Join(", ", actualSettings.Ipv4Servers)}] IPv6 [{string.Join(", ", actualSettings.Ipv6Servers)}] with {actualSettings.DnsOverHttpsServerSettings.Count} DNS-over-HTTPS setting(s)."));
    }

    /// <summary>
    /// A Wi-Fi adapter always reports the setting of its connected network, empty when it has
    /// none, so an empty network part and no network part say the same for a test that is
    /// not about the network's setting.
    /// </summary>
    private static AdapterDnsSettings WithoutAnEmptyNetworkPart(AdapterDnsSettings settings)
    {
        bool isNetworkPartEmpty = settings.NetworkProfile is { Ipv4Servers.Count: 0, Ipv6Servers.Count: 0, DnsOverHttpsServerSettings.Count: 0 };
        return isNetworkPartEmpty ? settings with { NetworkProfile = null } : settings;
    }

    /// <summary>Asserts that two snapshots hold the same entries, in any order.</summary>
    internal static void AssertSameSnapshot(DnsSettingsSnapshot expectedSnapshot, DnsSettingsSnapshot? actualSnapshot)
    {
        Assert.NotNull(actualSnapshot);
        Assert.Equal(
            expectedSnapshot.Adapters.Select(entry => entry.AdapterId).Order(),
            actualSnapshot.Adapters.Select(entry => entry.AdapterId).Order());

        foreach (AdapterDnsSnapshot expectedEntry in expectedSnapshot.Adapters)
        {
            AdapterDnsSnapshot actualEntry = actualSnapshot.Adapters.Single(entry => entry.AdapterId == expectedEntry.AdapterId);

            Assert.Equal(expectedEntry.AdapterDisplayName, actualEntry.AdapterDisplayName);
            Assert.Equal(expectedEntry.AdapterDescription, actualEntry.AdapterDescription);
            Assert.Equal(expectedEntry.CapturedAtUtc, actualEntry.CapturedAtUtc);
            Assert.Equal(expectedEntry.CapturedByAppVersion, actualEntry.CapturedByAppVersion);
            AssertSameSettings(expectedEntry.SettingsBeforeChange, actualEntry.SettingsBeforeChange);
        }
    }
}
