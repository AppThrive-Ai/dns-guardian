using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Preferences;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: with the default preference nothing is ever offered;
/// secure DNS is not offered while Windows reports anything but normal Internet access
/// (the captive portal rule); and an offer is made only for a provider the user set
/// through DNS Guardian and that still exists. These methods only decide whether to ask.
/// Nothing in them can change DNS.
/// </summary>
public sealed class BetweenRunsDnsOfferTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 6, 18, 0, 0, TimeSpan.Zero);

    private static readonly AppPreferences AskingPreferencesForQuad9 = new(KeepDnsSettingsBetweenRuns: false, LastAppliedProfileId: "quad9-secure");

    public static TheoryData<WindowsConnectivityLevel> EveryLevelOtherThanInternetAccess =>
        new(Enum.GetValues<WindowsConnectivityLevel>().Where(level => level != WindowsConnectivityLevel.InternetAccess));

    private static DnsObservation CreateObservation(bool isQuad9InEffect, WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess)
    {
        NetworkAdapterDnsConfiguration adapter = isQuad9InEffect
            ? TestAdapters.Create(
                isOperational: true,
                TestAdapters.HardwareEthernet,
                displayName: "Ethernet",
                ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
                dnsOverHttpsServerSettings: DnsProfile.Quad9Secure.Ipv4Resolvers
                    .Select(serverAddress => new DnsOverHttpsServerSetting(serverAddress, DnsProfile.Quad9Secure.DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false))
                    .ToList(),
                ipv4DnsServerSource: DnsServerSource.ManuallyConfigured)
            : TestAdapters.Create(
                isOperational: true,
                TestAdapters.HardwareEthernet,
                displayName: "Ethernet",
                ipv4DnsServers: [IPAddress.Parse("192.168.1.1")]);

        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.Startup,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            [new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))],
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    // ---- After start -----------------------------------------------------------------

    [Fact]
    public void AfterStart_WhenTheUserKeepsSettingsBetweenRuns_NothingIsOffered()
    {
        AppPreferences keepingPreferences = AskingPreferencesForQuad9 with { KeepDnsSettingsBetweenRuns = true };

        Assert.Null(BetweenRunsDnsOffer.FindProfileToOfferAfterStart(keepingPreferences, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: false)));
    }

    [Fact]
    public void AfterStart_WhenTheLastProviderIsNotInEffect_ItIsOffered()
    {
        DnsProfile? offeredProfile = BetweenRunsDnsOffer.FindProfileToOfferAfterStart(AskingPreferencesForQuad9, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: false));

        Assert.Same(DnsProfile.Quad9Secure, offeredProfile);
    }

    [Fact]
    public void AfterStart_WhenTheLastProviderIsAlreadyInEffect_NothingIsOffered()
    {
        Assert.Null(BetweenRunsDnsOffer.FindProfileToOfferAfterStart(AskingPreferencesForQuad9, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: true)));
    }

    [Theory]
    [MemberData(nameof(EveryLevelOtherThanInternetAccess))]
    public void AfterStart_WhenWindowsDoesNotReportInternetAccess_NothingIsOffered(WindowsConnectivityLevel connectivityLevel)
    {
        // Captive portal rule: on a sign-in network secure DNS is not even suggested.
        DnsObservation observation = CreateObservation(isQuad9InEffect: false, connectivityLevel);

        Assert.Null(BetweenRunsDnsOffer.FindProfileToOfferAfterStart(AskingPreferencesForQuad9, DnsProfile.BuiltIn, observation));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("user-removed-provider")]
    public void AfterStart_WhenNoProviderIsRememberedOrItNoLongerExists_NothingIsOffered(string? lastAppliedProfileId)
    {
        AppPreferences preferences = AskingPreferencesForQuad9 with { LastAppliedProfileId = lastAppliedProfileId };

        Assert.Null(BetweenRunsDnsOffer.FindProfileToOfferAfterStart(preferences, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: false)));
    }

    // ---- On exit ---------------------------------------------------------------------

    [Fact]
    public void OnExit_WhenTheUserKeepsSettingsBetweenRuns_NothingIsAsked()
    {
        AppPreferences keepingPreferences = AskingPreferencesForQuad9 with { KeepDnsSettingsBetweenRuns = true };

        Assert.False(BetweenRunsDnsOffer.ShouldOfferAutomaticDnsOnExit(keepingPreferences, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: true)));
    }

    [Fact]
    public void OnExit_WhenTheLastProviderIsInEffect_TheUserIsAsked()
    {
        Assert.True(BetweenRunsDnsOffer.ShouldOfferAutomaticDnsOnExit(AskingPreferencesForQuad9, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: true)));
    }

    [Fact]
    public void OnExit_WhenTheLastProviderIsNotInEffect_NothingIsAsked()
    {
        // Settings DNS Guardian did not apply are not its to offer to remove.
        Assert.False(BetweenRunsDnsOffer.ShouldOfferAutomaticDnsOnExit(AskingPreferencesForQuad9, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: false)));
    }

    [Fact]
    public void OnExit_WhenNoProviderIsRemembered_NothingIsAsked()
    {
        AppPreferences preferences = AskingPreferencesForQuad9 with { LastAppliedProfileId = null };

        Assert.False(BetweenRunsDnsOffer.ShouldOfferAutomaticDnsOnExit(preferences, DnsProfile.BuiltIn, CreateObservation(isQuad9InEffect: true)));
    }
}
