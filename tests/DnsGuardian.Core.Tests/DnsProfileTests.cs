using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: Quad9 is the only provider offered by default; a profile
/// only gives a provider a name; and a provider the user added is named exactly as a
/// built-in one is, with Secured still earned by encryption and no fallback.
/// </summary>
public sealed class DnsProfileTests
{
    private const string UserProviderName = "Home DNS";
    private const string UserProviderDnsOverHttpsTemplate = "https://dns.home-provider.example/dns-query";

    private static readonly IPAddress UserProviderIpv4Address = IPAddress.Parse("94.140.14.14");
    private static readonly IPAddress UserProviderIpv6Address = IPAddress.Parse("2a10:50c0::ad1:ff");

    private static readonly DateTimeOffset ObservationTime = new(2026, 3, 14, 9, 26, 53, TimeSpan.Zero);

    // ---- The built-in profile ------------------------------------------------------

    [Fact]
    public void BuiltIn_StartsWithQuad9_TheRecommendedProfile()
    {
        DnsProfile firstBuiltInProfile = DnsProfile.BuiltIn[0];

        Assert.Same(DnsProfile.Quad9Secure, firstBuiltInProfile);
        Assert.Equal("Quad9", firstBuiltInProfile.DisplayName);
        Assert.True(firstBuiltInProfile.IsBuiltIn);
    }

    [Fact]
    public void Quad9Profile_RequiresEncryption_ThroughAnHttpsAddress()
    {
        DnsProfile quad9Profile = DnsProfile.Quad9Secure;

        Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, quad9Profile.EncryptionBehavior);
        Assert.StartsWith("https://", quad9Profile.DnsOverHttpsTemplate, StringComparison.Ordinal);
        Assert.Equal("https://dns.quad9.net/dns-query", quad9Profile.DnsOverHttpsTemplate);
    }

    [Fact]
    public void Quad9Profile_HasBothIpv4AndBothIpv6Quad9Addresses()
    {
        DnsProfile quad9Profile = DnsProfile.Quad9Secure;

        Assert.Equal(ParseAddresses("9.9.9.9", "149.112.112.112"), quad9Profile.Ipv4Resolvers);
        Assert.Equal(ParseAddresses("2620:fe::fe", "2620:fe::9"), quad9Profile.Ipv6Resolvers);
        Assert.Equal(
            ParseAddresses("9.9.9.9", "149.112.112.112", "2620:fe::fe", "2620:fe::9"),
            quad9Profile.AllResolvers);
    }

    [Fact]
    public void Quad9Profile_DescribesItselfInWords_AndLinksToHttpsDocumentation()
    {
        DnsProfile quad9Profile = DnsProfile.Quad9Secure;

        Assert.False(string.IsNullOrWhiteSpace(quad9Profile.Description));
        Assert.False(string.IsNullOrWhiteSpace(quad9Profile.FilteringDescription));
        Assert.False(string.IsNullOrWhiteSpace(quad9Profile.VerificationDescription));
        Assert.NotNull(quad9Profile.DocumentationUrl);
        Assert.StartsWith("https://", quad9Profile.DocumentationUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void Quad9Profile_HasAnIdentifierThatCanNeverBeAUserProfileIdentifier()
    {
        Assert.False(DnsProfile.Quad9Secure.ProfileId.StartsWith(DnsProfile.UserProfileIdPrefix, StringComparison.Ordinal));
        Assert.False(DnsProfileValidator.IsValidUserProfileId(DnsProfile.Quad9Secure.ProfileId));
    }

    // ---- Naming providers ----------------------------------------------------------

    [Fact]
    public void ToRecognizedProvider_CarriesTheNameEveryAddressAndTheDnsOverHttpsAddress()
    {
        DnsProfile userProfile = CreateUserProfile();

        DnsProvider recognizedProvider = userProfile.ToRecognizedProvider();

        Assert.Equal(UserProviderName, recognizedProvider.ProviderName);
        Assert.Equal(new[] { UserProviderIpv4Address, UserProviderIpv6Address }, recognizedProvider.ServerAddresses);
        Assert.Equal(UserProviderDnsOverHttpsTemplate, recognizedProvider.DnsOverHttpsTemplate);
    }

    [Fact]
    public void ToRecognizedProvider_ForQuad9_MatchesTheProviderTheEvaluatorAlreadyKnows()
    {
        DnsProvider recognizedProvider = DnsProfile.Quad9Secure.ToRecognizedProvider();

        Assert.Equal(DnsProvider.Quad9.ProviderName, recognizedProvider.ProviderName);
        Assert.Equal(DnsProvider.Quad9.ServerAddresses, recognizedProvider.ServerAddresses);
        Assert.Equal(DnsProvider.Quad9.DnsOverHttpsTemplate, recognizedProvider.DnsOverHttpsTemplate);
    }

    [Fact]
    public void GetRecognizedProviders_WithNoUserProfiles_IsTheBuiltInProviders()
    {
        IReadOnlyList<DnsProvider> recognizedProviders = DnsProfile.GetRecognizedProviders([]);

        Assert.Equal(DnsProvider.BuiltIn, recognizedProviders);
    }

    [Fact]
    public void GetRecognizedProviders_IsTheBuiltInProvidersFollowedByTheUserProfilesInOrder()
    {
        DnsProfile firstUserProfile = CreateUserProfile("user-first", "First provider", "94.140.14.14");
        DnsProfile secondUserProfile = CreateUserProfile("user-second", "Second provider", "76.76.2.0");

        IReadOnlyList<DnsProvider> recognizedProviders = DnsProfile.GetRecognizedProviders([firstUserProfile, secondUserProfile]);

        Assert.Equal(DnsProvider.BuiltIn.Count + 2, recognizedProviders.Count);
        Assert.Equal(DnsProvider.BuiltIn, recognizedProviders.Take(DnsProvider.BuiltIn.Count));
        string[] expectedUserProviderNames = ["First provider", "Second provider"];
        Assert.Equal(
            expectedUserProviderNames,
            recognizedProviders.Skip(DnsProvider.BuiltIn.Count).Select(provider => provider.ProviderName));
    }

    [Fact]
    public void GetRecognizedProviders_WithoutAList_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => DnsProfile.GetRecognizedProviders(null!));
    }

    // ---- End to end: a user-added provider is named, and Secured is still earned ----

    [Fact]
    public void UserAddedProvider_WithItsOwnDnsOverHttpsAddressAndNoFallback_IsSecuredAndNamed()
    {
        DnsProfile userProfile = CreateUserProfile();
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(UserProviderIpv4Address, UserProviderDnsOverHttpsTemplate, allowsFallbackToPlaintext: false));

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProfile.GetRecognizedProviders([userProfile]));

        Assert.Empty(evaluation.Findings);
        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Equal(new[] { UserProviderName }, evaluation.ProviderNames);
        Assert.Empty(evaluation.UnrecognizedServerAddresses);
    }

    [Fact]
    public void UserAddedProvider_IsNotNamed_WhenTheUserHasNotAddedIt()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(UserProviderIpv4Address, UserProviderDnsOverHttpsTemplate, allowsFallbackToPlaintext: false));

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProfile.GetRecognizedProviders([]));

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.ProviderNames);
        Assert.Equal(new[] { UserProviderIpv4Address }, evaluation.UnrecognizedServerAddresses);
    }

    [Fact]
    public void UserAddedProvider_WithFallbackAllowed_IsNotSecured_BecauseAddingAProviderOnlyNamesIt()
    {
        DnsProfile userProfile = CreateUserProfile();
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(UserProviderIpv4Address, UserProviderDnsOverHttpsTemplate, allowsFallbackToPlaintext: true));

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProfile.GetRecognizedProviders([userProfile]));

        Assert.NotEqual(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Contains(evaluation.Findings, finding => finding.Kind == ProtectionFindingKind.PlaintextFallbackAllowed);
    }

    [Fact]
    public void UserAddedProvider_WithNoEncryptionConfigured_IsNotSecured_BecauseAddingAProviderOnlyNamesIt()
    {
        DnsProfile userProfile = CreateUserProfile();
        NetworkAdapterDnsConfiguration ethernetWithoutEncryption = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            ipv4DnsServers: [UserProviderIpv4Address]);
        DnsObservation observation = CreateObservationWithInternet(ethernetWithoutEncryption);

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProfile.GetRecognizedProviders([userProfile]));

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Contains(evaluation.Findings, finding => finding.Kind == ProtectionFindingKind.EncryptionNotConfigured);
    }

    [Fact]
    public void UserAddedProvidersServer_ReachedThroughSomeOtherDnsOverHttpsAddress_IsNotNamedAsThatProvider()
    {
        DnsProfile userProfile = CreateUserProfile();
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(UserProviderIpv4Address, "https://dns.someone-else.example/dns-query", allowsFallbackToPlaintext: false));

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProfile.GetRecognizedProviders([userProfile]));

        Assert.Empty(evaluation.ProviderNames);
        Assert.Equal(new[] { UserProviderIpv4Address }, evaluation.UnrecognizedServerAddresses);
    }

    // Reported, not yet decided: the evaluator confirms a "use Windows' own known-server
    // list" setting for any recognized provider's address, and a user-added provider is
    // recognized. Windows has no known-server entry for an address the user made up, so
    // nothing shows that lookups to it are encrypted.
    [Fact]
    public void UserAddedProvider_WithOnlyTheWindowsKnownServerListSetting_IsNotSecured_BecauseWindowsHasNoEntryForIt()
    {
        DnsProfile userProfile = CreateUserProfile();
        NetworkAdapterDnsConfiguration ethernet = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            ipv4DnsServers: [UserProviderIpv4Address],
            dnsOverHttpsServerSettings:
            [
                new DnsOverHttpsServerSetting(
                    UserProviderIpv4Address,
                    DnsOverHttpsTemplate: null,
                    UsesWindowsKnownServerTemplate: true,
                    AllowsFallbackToPlaintext: false),
            ]);
        DnsObservation observation = CreateObservationWithInternet(ethernet);

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProfile.GetRecognizedProviders([userProfile]));

        Assert.NotEqual(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Contains(evaluation.Findings, finding => finding.Kind == ProtectionFindingKind.EncryptionCouldNotBeConfirmed);
    }

    // ---- Helpers --------------------------------------------------------------------

    private static IPAddress[] ParseAddresses(params string[] addressTexts)
    {
        return addressTexts.Select(IPAddress.Parse).ToArray();
    }

    /// <summary>A user-added profile with one IPv4 and one IPv6 server, built by the real validator.</summary>
    private static DnsProfile CreateUserProfile()
    {
        DnsProfileValidationResult validationResult = DnsProfileValidator.Validate(
            "user-home-dns",
            UserProviderName,
            [UserProviderIpv4Address.ToString()],
            [UserProviderIpv6Address.ToString()],
            UserProviderDnsOverHttpsTemplate,
            DnsProfile.BuiltIn);

        Assert.Empty(validationResult.Problems);
        return validationResult.Profile!;
    }

    private static DnsProfile CreateUserProfile(string profileId, string displayName, string ipv4ResolverText)
    {
        DnsProfileValidationResult validationResult = DnsProfileValidator.Validate(
            profileId,
            displayName,
            [ipv4ResolverText],
            [],
            UserProviderDnsOverHttpsTemplate,
            DnsProfile.BuiltIn);

        Assert.Empty(validationResult.Problems);
        return validationResult.Profile!;
    }

    /// <summary>An active hardware Ethernet connection with one DNS server and one DNS-over-HTTPS setting for it.</summary>
    private static NetworkAdapterDnsConfiguration CreateEthernet(
        IPAddress dnsServerAddress,
        string dnsOverHttpsTemplate,
        bool allowsFallbackToPlaintext)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            ipv4DnsServers: [dnsServerAddress],
            dnsOverHttpsServerSettings:
            [
                new DnsOverHttpsServerSetting(
                    dnsServerAddress,
                    dnsOverHttpsTemplate,
                    UsesWindowsKnownServerTemplate: false,
                    allowsFallbackToPlaintext),
            ]);
    }

    private static DnsObservation CreateObservationWithInternet(params NetworkAdapterDnsConfiguration[] adapters)
    {
        // Adapters are assessed by the real adapter policy, as in DnsProtectionEvaluatorTests.
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    [Fact]
    public void Quad9WithoutMalwareBlocking_IsOfferedSecond_AndItsNameAndTextSayWhatIsMissing()
    {
        DnsProfile profile = DnsProfile.Quad9WithoutMalwareBlocking;

        Assert.Equal([DnsProfile.Quad9Secure, profile], DnsProfile.BuiltIn);
        Assert.True(profile.IsBuiltIn);
        Assert.Contains("no malware blocking", profile.DisplayName, StringComparison.Ordinal);
        Assert.StartsWith("Does not block any websites", profile.FilteringDescription, StringComparison.Ordinal);
        Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, profile.EncryptionBehavior);
        Assert.Equal("https://dns10.quad9.net/dns-query", profile.DnsOverHttpsTemplate);
        Assert.Equal(["9.9.9.10", "149.112.112.10"], profile.Ipv4Resolvers.Select(address => address.ToString()));
        Assert.Equal(["2620:fe::10", "2620:fe::fe:10"], profile.Ipv6Resolvers.Select(address => address.ToString()));
        Assert.Empty(profile.AllResolvers.Intersect(DnsProfile.Quad9Secure.AllResolvers));
    }
}
