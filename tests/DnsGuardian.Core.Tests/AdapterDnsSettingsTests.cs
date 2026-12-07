using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: applying Quad9 never permits unencrypted fallback; two
/// settings are "the same" only when Windows would behave the same; and malformed settings
/// are recognized before the elevated helper writes them to an adapter.
/// </summary>
public sealed class AdapterDnsSettingsTests
{
    private const string Quad9Template = "https://dns.quad9.net/dns-query";

    private static readonly IPAddress Quad9PrimaryIpv4 = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress Quad9SecondaryIpv4 = IPAddress.Parse("149.112.112.112");
    private static readonly IPAddress Quad9PrimaryIpv6 = IPAddress.Parse("2620:fe::fe");
    private static readonly IPAddress Quad9SecondaryIpv6 = IPAddress.Parse("2620:fe::9");

    private static DnsOverHttpsServerSetting CreateDnsOverHttpsSetting(
        IPAddress serverAddress,
        string? dnsOverHttpsTemplate = Quad9Template,
        bool usesWindowsKnownServerTemplate = false,
        bool allowsFallbackToPlaintext = false)
    {
        return new DnsOverHttpsServerSetting(serverAddress, dnsOverHttpsTemplate, usesWindowsKnownServerTemplate, allowsFallbackToPlaintext);
    }

    /// <summary>One IPv4 server with one DNS-over-HTTPS setting: the smallest settings that have every part.</summary>
    private static AdapterDnsSettings CreateSettingsWithOneServer(DnsOverHttpsServerSetting dnsOverHttpsServerSetting)
    {
        return new AdapterDnsSettings([Quad9PrimaryIpv4], [], [dnsOverHttpsServerSetting]);
    }

    private static AdapterDnsSettings CreateSettingsWithOneServerAndTemplate(string? dnsOverHttpsTemplate)
    {
        return CreateSettingsWithOneServer(CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, dnsOverHttpsTemplate));
    }

    private static DnsProfile CreateProfileWithOtherServers(ProfileEncryptionBehavior encryptionBehavior)
    {
        return new DnsProfile(
            ProfileId: "home-provider",
            DisplayName: "Home provider",
            Description: "A profile with servers of its own, to show the settings follow the profile.",
            Ipv4Resolvers: [IPAddress.Parse("203.0.113.53")],
            Ipv6Resolvers: [IPAddress.Parse("2001:db8::53")],
            DnsOverHttpsTemplate: "https://dns.home-provider.example/dns-query",
            EncryptionBehavior: encryptionBehavior,
            FilteringDescription: "None.",
            VerificationDescription: "None.",
            DocumentationUrl: null);
    }

    private static List<IPAddress> CreateDistinctIpv4Servers(int count)
    {
        return Enumerable.Range(1, count).Select(lastOctet => IPAddress.Parse($"192.0.2.{lastOctet}")).ToList();
    }

    private static List<IPAddress> CreateDistinctIpv6Servers(int count)
    {
        return Enumerable.Range(1, count).Select(lastGroup => IPAddress.Parse($"2001:db8::{lastGroup}")).ToList();
    }

    // ---- ForProfile ------------------------------------------------------------------

    [Fact]
    public void ForQuad9_ListsBothIpv4AndBothIpv6Quad9Servers()
    {
        AdapterDnsSettings settings = AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure);

        Assert.Equal([Quad9PrimaryIpv4, Quad9SecondaryIpv4], settings.Ipv4Servers);
        Assert.Equal([Quad9PrimaryIpv6, Quad9SecondaryIpv6], settings.Ipv6Servers);
    }

    [Fact]
    public void ForQuad9_GivesEveryServerTheQuad9HttpsAddress_WithoutFallbackToUnencryptedDns()
    {
        AdapterDnsSettings settings = AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure);

        List<DnsOverHttpsServerSetting> expectedSettings =
        [
            new(Quad9PrimaryIpv4, Quad9Template, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
            new(Quad9SecondaryIpv4, Quad9Template, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
            new(Quad9PrimaryIpv6, Quad9Template, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
            new(Quad9SecondaryIpv6, Quad9Template, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
        ];
        Assert.Equal(expectedSettings, settings.DnsOverHttpsServerSettings);
    }

    [Fact]
    public void ForQuad9_IsWellFormed()
    {
        Assert.Null(AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure).FindProblem());
    }

    [Fact]
    public void ForProfileThatOnlyPrefersEncryption_AllowsFallbackOnEveryServer()
    {
        AdapterDnsSettings settings = AdapterDnsSettings.ForProfile(CreateProfileWithOtherServers(ProfileEncryptionBehavior.EncryptionPreferred));

        Assert.Equal(2, settings.DnsOverHttpsServerSettings.Count);
        Assert.All(settings.DnsOverHttpsServerSettings, setting => Assert.True(setting.AllowsFallbackToPlaintext));
    }

    [Fact]
    public void ForProfileThatRequiresEncryption_AllowsFallbackOnNoServer()
    {
        AdapterDnsSettings settings = AdapterDnsSettings.ForProfile(CreateProfileWithOtherServers(ProfileEncryptionBehavior.EncryptionRequired));

        Assert.Equal(2, settings.DnsOverHttpsServerSettings.Count);
        Assert.All(settings.DnsOverHttpsServerSettings, setting => Assert.False(setting.AllowsFallbackToPlaintext));
    }

    [Fact]
    public void ForProfile_WithoutAProfile_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => AdapterDnsSettings.ForProfile(null!));
    }

    // ---- Automatic -------------------------------------------------------------------

    [Fact]
    public void Automatic_HasNoServersAndNoDnsOverHttpsSettings()
    {
        Assert.Empty(AdapterDnsSettings.Automatic.Ipv4Servers);
        Assert.Empty(AdapterDnsSettings.Automatic.Ipv6Servers);
        Assert.Empty(AdapterDnsSettings.Automatic.DnsOverHttpsServerSettings);
    }

    [Fact]
    public void Automatic_IsWellFormed()
    {
        Assert.Null(AdapterDnsSettings.Automatic.FindProblem());
    }

    // ---- GetServers ------------------------------------------------------------------

    [Fact]
    public void GetServers_ReturnsTheListOfTheAddressFamilyAskedFor()
    {
        AdapterDnsSettings settings = AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure);

        Assert.Equal(settings.Ipv4Servers, settings.GetServers(AddressFamily.InterNetwork));
        Assert.Equal(settings.Ipv6Servers, settings.GetServers(AddressFamily.InterNetworkV6));
    }

    // ---- HasSameSettingsAs -----------------------------------------------------------

    [Fact]
    public void SameContentInDifferentListInstances_IsTheSame()
    {
        AdapterDnsSettings firstSettings = AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure);
        AdapterDnsSettings secondSettings = new(
            [IPAddress.Parse("9.9.9.9"), IPAddress.Parse("149.112.112.112")],
            [IPAddress.Parse("2620:fe::fe"), IPAddress.Parse("2620:fe::9")],
            [
                CreateDnsOverHttpsSetting(IPAddress.Parse("9.9.9.9")),
                CreateDnsOverHttpsSetting(IPAddress.Parse("149.112.112.112")),
                CreateDnsOverHttpsSetting(IPAddress.Parse("2620:fe::fe")),
                CreateDnsOverHttpsSetting(IPAddress.Parse("2620:fe::9")),
            ]);

        Assert.True(firstSettings.HasSameSettingsAs(secondSettings));
        Assert.True(secondSettings.HasSameSettingsAs(firstSettings));
    }

    [Fact]
    public void AutomaticComparedWithEmptySettings_IsTheSame()
    {
        Assert.True(AdapterDnsSettings.Automatic.HasSameSettingsAs(new AdapterDnsSettings([], [], [])));
    }

    [Fact]
    public void ComparedWithNothing_IsDifferent()
    {
        Assert.False(AdapterDnsSettings.Automatic.HasSameSettingsAs(null));
    }

    [Fact]
    public void Ipv4ServersInADifferentOrder_AreDifferent()
    {
        // Windows asks the first server first, so the order is part of the configuration.
        AdapterDnsSettings firstSettings = new([Quad9PrimaryIpv4, Quad9SecondaryIpv4], [], []);
        AdapterDnsSettings secondSettings = new([Quad9SecondaryIpv4, Quad9PrimaryIpv4], [], []);

        Assert.False(firstSettings.HasSameSettingsAs(secondSettings));
    }

    [Fact]
    public void Ipv6ServersInADifferentOrder_AreDifferent()
    {
        AdapterDnsSettings firstSettings = new([], [Quad9PrimaryIpv6, Quad9SecondaryIpv6], []);
        AdapterDnsSettings secondSettings = new([], [Quad9SecondaryIpv6, Quad9PrimaryIpv6], []);

        Assert.False(firstSettings.HasSameSettingsAs(secondSettings));
    }

    [Fact]
    public void ADifferentServer_IsDifferent()
    {
        AdapterDnsSettings firstSettings = new([Quad9PrimaryIpv4], [], []);
        AdapterDnsSettings secondSettings = new([Quad9SecondaryIpv4], [], []);

        Assert.False(firstSettings.HasSameSettingsAs(secondSettings));
    }

    [Fact]
    public void AnAdditionalServer_IsDifferent()
    {
        AdapterDnsSettings firstSettings = new([Quad9PrimaryIpv4], [], []);
        AdapterDnsSettings secondSettings = new([Quad9PrimaryIpv4, Quad9SecondaryIpv4], [], []);

        Assert.False(firstSettings.HasSameSettingsAs(secondSettings));
        Assert.False(secondSettings.HasSameSettingsAs(firstSettings));
    }

    [Fact]
    public void DnsOverHttpsSettingsListedInADifferentOrder_AreTheSame()
    {
        // Each setting belongs to the server it names, so their order carries no meaning.
        AdapterDnsSettings firstSettings = new(
            [Quad9PrimaryIpv4, Quad9SecondaryIpv4],
            [],
            [CreateDnsOverHttpsSetting(Quad9PrimaryIpv4), CreateDnsOverHttpsSetting(Quad9SecondaryIpv4)]);
        AdapterDnsSettings secondSettings = new(
            [Quad9PrimaryIpv4, Quad9SecondaryIpv4],
            [],
            [CreateDnsOverHttpsSetting(Quad9SecondaryIpv4), CreateDnsOverHttpsSetting(Quad9PrimaryIpv4)]);

        Assert.True(firstSettings.HasSameSettingsAs(secondSettings));
    }

    [Fact]
    public void TemplateThatDiffersOnlyInLetterCase_IsTheSame()
    {
        AdapterDnsSettings firstSettings = CreateSettingsWithOneServerAndTemplate("https://dns.quad9.net/dns-query");
        AdapterDnsSettings secondSettings = CreateSettingsWithOneServerAndTemplate("HTTPS://DNS.QUAD9.NET/dns-query");

        Assert.True(firstSettings.HasSameSettingsAs(secondSettings));
    }

    [Fact]
    public void ADifferentTemplate_IsDifferent()
    {
        AdapterDnsSettings firstSettings = CreateSettingsWithOneServerAndTemplate("https://dns.quad9.net/dns-query");
        AdapterDnsSettings secondSettings = CreateSettingsWithOneServerAndTemplate("https://dns.other-provider.example/dns-query");

        Assert.False(firstSettings.HasSameSettingsAs(secondSettings));
    }

    [Fact]
    public void ADifferentFallbackFlag_IsDifferent()
    {
        // SECURITY: "may fall back to unencrypted DNS" must never be mistaken for "may not".
        AdapterDnsSettings settingsWithoutFallback = CreateSettingsWithOneServer(CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, allowsFallbackToPlaintext: false));
        AdapterDnsSettings settingsWithFallback = CreateSettingsWithOneServer(CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, allowsFallbackToPlaintext: true));

        Assert.False(settingsWithoutFallback.HasSameSettingsAs(settingsWithFallback));
        Assert.False(settingsWithFallback.HasSameSettingsAs(settingsWithoutFallback));
    }

    [Fact]
    public void ADifferentKnownServerFlag_IsDifferent()
    {
        AdapterDnsSettings settingsWithOwnTemplate = CreateSettingsWithOneServer(
            CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, Quad9Template, usesWindowsKnownServerTemplate: false));
        AdapterDnsSettings settingsUsingWindowsList = CreateSettingsWithOneServer(
            CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, Quad9Template, usesWindowsKnownServerTemplate: true));

        Assert.False(settingsWithOwnTemplate.HasSameSettingsAs(settingsUsingWindowsList));
        Assert.False(settingsUsingWindowsList.HasSameSettingsAs(settingsWithOwnTemplate));
    }

    [Fact]
    public void AMissingDnsOverHttpsSetting_IsDifferent()
    {
        AdapterDnsSettings encryptedSettings = CreateSettingsWithOneServer(CreateDnsOverHttpsSetting(Quad9PrimaryIpv4));
        AdapterDnsSettings unencryptedSettings = new([Quad9PrimaryIpv4], [], []);

        Assert.False(encryptedSettings.HasSameSettingsAs(unencryptedSettings));
    }

    [Fact]
    public void AnExtraDnsOverHttpsSetting_IsDifferent()
    {
        AdapterDnsSettings unencryptedSettings = new([Quad9PrimaryIpv4], [], []);
        AdapterDnsSettings encryptedSettings = CreateSettingsWithOneServer(CreateDnsOverHttpsSetting(Quad9PrimaryIpv4));

        Assert.False(unencryptedSettings.HasSameSettingsAs(encryptedSettings));
    }

    [Fact]
    public void ADnsOverHttpsSettingForADifferentServer_IsDifferent()
    {
        AdapterDnsSettings firstSettings = new(
            [Quad9PrimaryIpv4, Quad9SecondaryIpv4],
            [],
            [CreateDnsOverHttpsSetting(Quad9PrimaryIpv4)]);
        AdapterDnsSettings secondSettings = new(
            [Quad9PrimaryIpv4, Quad9SecondaryIpv4],
            [],
            [CreateDnsOverHttpsSetting(Quad9SecondaryIpv4)]);

        Assert.False(firstSettings.HasSameSettingsAs(secondSettings));
    }

    [Theory]
    [InlineData(null, "https://dns.quad9.net/dns-query")]
    [InlineData("https://dns.quad9.net/dns-query", null)]
    [InlineData("https://dns.quad9.net/dns-query", "https://dns.other-provider.example/dns-query")]
    [InlineData(null, null)]
    public void WhenBothUseWindowsKnownServerList_TheTemplateTextIsIgnored(string? firstTemplate, string? secondTemplate)
    {
        // With Windows' own list in use, Windows chooses the address. Whatever text is
        // stored next to the setting has no effect, so it must not make two settings differ.
        AdapterDnsSettings firstSettings = CreateSettingsWithOneServer(
            CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, firstTemplate, usesWindowsKnownServerTemplate: true));
        AdapterDnsSettings secondSettings = CreateSettingsWithOneServer(
            CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, secondTemplate, usesWindowsKnownServerTemplate: true));

        Assert.True(firstSettings.HasSameSettingsAs(secondSettings));
        Assert.True(secondSettings.HasSameSettingsAs(firstSettings));
    }

    // ---- FindProblem: server lists ---------------------------------------------------

    [Fact]
    public void TheMostServersAllowed_AreWellFormed()
    {
        AdapterDnsSettings settings = new(
            CreateDistinctIpv4Servers(AdapterDnsSettings.MaximumServersPerAddressFamily),
            CreateDistinctIpv6Servers(AdapterDnsSettings.MaximumServersPerAddressFamily),
            []);

        Assert.Null(settings.FindProblem());
    }

    [Fact]
    public void TooManyIpv4Servers_AreAProblem()
    {
        AdapterDnsSettings settings = new(CreateDistinctIpv4Servers(AdapterDnsSettings.MaximumServersPerAddressFamily + 1), [], []);

        Assert.Contains("too many", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void TooManyIpv6Servers_AreAProblem()
    {
        AdapterDnsSettings settings = new([], CreateDistinctIpv6Servers(AdapterDnsSettings.MaximumServersPerAddressFamily + 1), []);

        Assert.Contains("too many", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnIpv6AddressInTheIpv4List_IsAProblem()
    {
        AdapterDnsSettings settings = new([Quad9PrimaryIpv4, Quad9PrimaryIpv6], [], []);

        Assert.Contains("wrong kind", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnIpv4AddressInTheIpv6List_IsAProblem()
    {
        AdapterDnsSettings settings = new([], [Quad9PrimaryIpv6, Quad9PrimaryIpv4], []);

        Assert.Contains("wrong kind", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingServerInAList_IsAProblem()
    {
        AdapterDnsSettings settings = new([null!], [], []);

        Assert.Contains("wrong kind", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnIpv4ServerListedTwice_IsAProblem()
    {
        AdapterDnsSettings settings = new([Quad9PrimaryIpv4, IPAddress.Parse("9.9.9.9")], [], []);

        Assert.Contains("listed twice", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnIpv6ServerListedTwice_IsAProblem()
    {
        AdapterDnsSettings settings = new([], [Quad9PrimaryIpv6, IPAddress.Parse("2620:fe::fe")], []);

        Assert.Contains("listed twice", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void ServersWithoutAnyDnsOverHttpsSetting_AreWellFormed()
    {
        // Unencrypted settings are what many adapters have before a change, and they must
        // be restorable.
        AdapterDnsSettings settings = new([IPAddress.Parse("192.168.1.1")], [], []);

        Assert.Null(settings.FindProblem());
    }

    // ---- FindProblem: DNS-over-HTTPS settings ----------------------------------------

    [Fact]
    public void ADnsOverHttpsSettingForAServerNotListed_IsAProblem()
    {
        AdapterDnsSettings settings = new([Quad9PrimaryIpv4], [], [CreateDnsOverHttpsSetting(Quad9SecondaryIpv4)]);

        Assert.Contains("not in the list", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void ADnsOverHttpsSettingWhenNoServerIsListed_IsAProblem()
    {
        AdapterDnsSettings settings = new([], [], [CreateDnsOverHttpsSetting(Quad9PrimaryIpv4)]);

        Assert.Contains("not in the list", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void TwoDnsOverHttpsSettingsForOneServer_AreAProblem()
    {
        // Which of the two Windows would use must never be a question: one might allow
        // fallback to unencrypted DNS and the other not.
        AdapterDnsSettings settings = new(
            [Quad9PrimaryIpv4],
            [],
            [
                CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, allowsFallbackToPlaintext: false),
                CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, allowsFallbackToPlaintext: true),
            ]);

        Assert.Contains("more than one", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void ADnsOverHttpsSettingWithoutAServer_IsAProblem()
    {
        AdapterDnsSettings settings = new([Quad9PrimaryIpv4], [], [CreateDnsOverHttpsSetting(serverAddress: null!)]);

        Assert.Contains("missing its server", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingEntryInTheDnsOverHttpsSettings_IsAProblem()
    {
        AdapterDnsSettings settings = new([Quad9PrimaryIpv4], [], [null!]);

        Assert.Contains("missing its server", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AMissingTemplate_IsAProblem(string? missingTemplate)
    {
        AdapterDnsSettings settings = CreateSettingsWithOneServerAndTemplate(missingTemplate);

        Assert.Contains("missing or too long", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void ATemplateOfTheGreatestLengthAllowed_IsWellFormed()
    {
        const string TemplateStart = "https://dns.quad9.net/";
        string longestAllowedTemplate = TemplateStart + new string('a', AdapterDnsSettings.MaximumTemplateLength - TemplateStart.Length);

        Assert.Null(CreateSettingsWithOneServerAndTemplate(longestAllowedTemplate).FindProblem());
    }

    [Fact]
    public void ATemplateOneCharacterTooLong_IsAProblem()
    {
        const string TemplateStart = "https://dns.quad9.net/";
        string tooLongTemplate = TemplateStart + new string('a', AdapterDnsSettings.MaximumTemplateLength - TemplateStart.Length + 1);

        Assert.Contains("missing or too long", CreateSettingsWithOneServerAndTemplate(tooLongTemplate).FindProblem(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://dns.quad9.net/dns-query")]
    [InlineData("ftp://dns.quad9.net/dns-query")]
    [InlineData("file:///C:/Windows/System32/drivers/etc/hosts")]
    // Not an address at all, or one without a scheme.
    [InlineData("dns.quad9.net/dns-query")]
    [InlineData("//dns.quad9.net/dns-query")]
    [InlineData("9.9.9.9")]
    public void ATemplateThatIsNotAnHttpsAddress_IsAProblem(string template)
    {
        // SECURITY: an http address would send every lookup unencrypted while Windows
        // reports DNS over HTTPS as configured.
        Assert.Contains("not an https address", CreateSettingsWithOneServerAndTemplate(template).FindProblem(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://dns.quad9.net/dns query")]
    [InlineData(" https://dns.quad9.net/dns-query")]
    [InlineData("https://dns.quad9.net/dns-query ")]
    [InlineData("https://dns.quad9.net/dns-query\t")]
    [InlineData("https://dns.quad9.net/dns-query\r\n")]
    [InlineData("https://dns.quad9.net/dns-query\0")]
    // A Cyrillic letter that looks like the Latin "a".
    [InlineData("https://dns.qu\u0430d9.net/dns-query")]
    [InlineData("https://dns.quad9.net/dns-qu\u00e9ry")]
    [InlineData("https://dns.quad9.net/dns-query\u007f")]
    public void ATemplateWithASpaceControlOrNonAsciiCharacter_IsAProblem(string template)
    {
        Assert.Contains("characters that are not allowed", CreateSettingsWithOneServerAndTemplate(template).FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AKnownServerSettingWithoutATemplate_IsWellFormed()
    {
        AdapterDnsSettings settings = CreateSettingsWithOneServer(
            CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, dnsOverHttpsTemplate: null, usesWindowsKnownServerTemplate: true));

        Assert.Null(settings.FindProblem());
    }

    [Theory]
    [InlineData("https://dns.quad9.net/dns-query")]
    [InlineData("")]
    public void AKnownServerSettingThatAlsoNamesATemplate_IsAProblem(string template)
    {
        // Windows refuses a setting that both uses its own list and names an address.
        AdapterDnsSettings settings = CreateSettingsWithOneServer(
            CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, template, usesWindowsKnownServerTemplate: true));

        Assert.Contains("Windows' own list", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void AProblemInALaterDnsOverHttpsSetting_IsStillFound()
    {
        AdapterDnsSettings settings = new(
            [Quad9PrimaryIpv4, Quad9SecondaryIpv4],
            [],
            [
                CreateDnsOverHttpsSetting(Quad9PrimaryIpv4),
                CreateDnsOverHttpsSetting(Quad9SecondaryIpv4, "http://dns.quad9.net/dns-query"),
            ]);

        Assert.Contains("not an https address", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsWithFallbackToUnencryptedDnsAllowed_AreWellFormed()
    {
        // Fallback is a weaker choice, not a malformed one: it can be what an adapter had
        // before a change, and it must be restorable.
        AdapterDnsSettings settings = CreateSettingsWithOneServer(CreateDnsOverHttpsSetting(Quad9PrimaryIpv4, allowsFallbackToPlaintext: true));

        Assert.Null(settings.FindProblem());
    }
}
