using System.Net;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.Interop;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The pure part of writing DNS settings (how a setting becomes native flags) and the
/// read-only half of <see cref="WindowsAdapterDnsSettingsAccess"/>.
/// </summary>
/// <remarks>
/// SAFETY: nothing here writes. <c>TryWrite</c> and <c>InterfaceDnsSettingsWriter.Write</c>
/// change the machine's DNS settings and are deliberately never called from a test.
/// </remarks>
public sealed class AdapterDnsSettingsAccessTests(ITestOutputHelper testOutput)
{
    // The values Windows documents for DNS_DOH_SERVER_SETTINGS.Flags. Written out here so
    // that the test does not merely repeat the constants the product code uses.
    private const ulong NativeEnableAutoFlag = 0x1;
    private const ulong NativeEnableFlag = 0x2;
    private const ulong NativeFallbackToUdpFlag = 0x4;

    private const string ExplicitTemplate = "https://dns.quad9.net/dns-query";

    private static readonly IPAddress ServerAddress = IPAddress.Parse("9.9.9.9");

    [Fact]
    public void ExplicitTemplateWithoutFallback_BecomesExactlyTheEnableFlag()
    {
        DnsOverHttpsServerSetting setting = new(ServerAddress, ExplicitTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false);

        // No fallback bit: this is what makes encryption required rather than preferred.
        Assert.Equal(NativeEnableFlag, InterfaceDnsSettingsWriter.ComposeDnsOverHttpsFlags(setting));
    }

    [Fact]
    public void ExplicitTemplateWithFallback_AddsTheFallbackFlag()
    {
        DnsOverHttpsServerSetting setting = new(ServerAddress, ExplicitTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true);

        Assert.Equal(NativeEnableFlag | NativeFallbackToUdpFlag, InterfaceDnsSettingsWriter.ComposeDnsOverHttpsFlags(setting));
    }

    [Fact]
    public void KnownServerTemplateWithoutFallback_BecomesExactlyTheEnableAutoFlag()
    {
        DnsOverHttpsServerSetting setting = new(ServerAddress, DnsOverHttpsTemplate: null, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false);

        Assert.Equal(NativeEnableAutoFlag, InterfaceDnsSettingsWriter.ComposeDnsOverHttpsFlags(setting));
    }

    [Fact]
    public void KnownServerTemplateWithFallback_AddsTheFallbackFlag()
    {
        DnsOverHttpsServerSetting setting = new(ServerAddress, DnsOverHttpsTemplate: null, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: true);

        Assert.Equal(NativeEnableAutoFlag | NativeFallbackToUdpFlag, InterfaceDnsSettingsWriter.ComposeDnsOverHttpsFlags(setting));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void FlagsComposedForWriting_AreReadBackAsTheSameSetting(bool usesWindowsKnownServerTemplate, bool allowsFallbackToPlaintext)
    {
        // The helper confirms every write by reading it back, so the writer and the reader
        // must agree on what each flag means.
        DnsOverHttpsServerSetting setting = new(
            ServerAddress,
            usesWindowsKnownServerTemplate ? null : ExplicitTemplate,
            usesWindowsKnownServerTemplate,
            allowsFallbackToPlaintext);

        ulong nativeFlags = InterfaceDnsSettingsWriter.ComposeDnsOverHttpsFlags(setting);
        (bool isDnsOverHttpsEnabled, bool readBackUsesKnownServerTemplate, bool readBackAllowsFallback) =
            InterfaceDnsSettingsReader.InterpretDnsOverHttpsFlags(nativeFlags);

        Assert.True(isDnsOverHttpsEnabled);
        Assert.Equal(usesWindowsKnownServerTemplate, readBackUsesKnownServerTemplate);
        Assert.Equal(allowsFallbackToPlaintext, readBackAllowsFallback);
    }

    [Fact]
    public void ReadingTheSettingsOfRealAdapters_ReturnsSettingsThatCanBeChecked()
    {
        // An adapter whose DNS source is known for both address families is one for which
        // Windows answered GetInterfaceDnsSettings, so its settings must be readable here too.
        List<NetworkAdapterDnsConfiguration> adaptersWindowsReportsSettingsFor = NetworkAdapterDnsReader.ReadAllAdapters()
            .Where(adapter => adapter.Ipv4DnsServerSource != DnsServerSource.Unknown && adapter.Ipv6DnsServerSource != DnsServerSource.Unknown)
            .ToList();
        Assert.NotEmpty(adaptersWindowsReportsSettingsFor);

        foreach (NetworkAdapterDnsConfiguration adapter in adaptersWindowsReportsSettingsFor)
        {
            AdapterDnsSettings? settings = WindowsAdapterDnsSettingsAccess.TryRead(adapter.AdapterId);

            Assert.NotNull(settings);

            // Either answer is legitimate for settings someone else made. It must not throw.
            string? settingsProblem = settings.FindProblem();
            testOutput.WriteLine(
                $"{adapter.AdapterTypeName} up={adapter.IsOperational} ipv4Count={settings.Ipv4Servers.Count} ipv6Count={settings.Ipv6Servers.Count} "
                + $"dohSettings={settings.DnsOverHttpsServerSettings.Count} problem={settingsProblem ?? "none"}");

            Assert.True(settings.HasSameSettingsAs(settings));
        }
    }

    [Fact]
    public void ReadingTheSettingsOfAnAdapterThatDoesNotExist_ReturnsNull()
    {
        Assert.Null(WindowsAdapterDnsSettingsAccess.TryRead(Guid.NewGuid()));
    }
}
