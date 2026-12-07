using System.Net;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: everything about a user-added provider is untrusted text;
/// a user-added provider can never describe unencrypted DNS as secure, never take the name
/// or an address of a provider DNS Guardian already names, and never become built-in; and
/// every refusal says what is wrong in plain language.
/// </summary>
public sealed class DnsProfileValidatorTests
{
    private const string ValidProfileId = "user-home-dns";
    private const string ValidDisplayName = "Home DNS";
    private const string ValidIpv4ResolverText = "194.242.2.2";
    private const string SecondValidIpv4ResolverText = "194.242.2.3";
    private const string ValidIpv6ResolverText = "2a07:e340::ad1:ff";
    private const string SecondValidIpv6ResolverText = "2a07:e340::ad2:ff";
    private const string ValidDnsOverHttpsTemplate = "https://dns.home-provider.example/dns-query";

    // ---- Accepted ------------------------------------------------------------------

    [Fact]
    public void Ipv4OnlyProvider_IsAccepted()
    {
        DnsProfileValidationResult validationResult = Validate(
            ipv4ResolverTexts: [ValidIpv4ResolverText, SecondValidIpv4ResolverText],
            ipv6ResolverTexts: []);

        DnsProfile profile = AssertAccepted(validationResult);
        Assert.Equal(ParseAddresses(ValidIpv4ResolverText, SecondValidIpv4ResolverText), profile.Ipv4Resolvers);
        Assert.Empty(profile.Ipv6Resolvers);
    }

    [Fact]
    public void Ipv6OnlyProvider_IsAccepted()
    {
        DnsProfileValidationResult validationResult = Validate(
            ipv4ResolverTexts: [],
            ipv6ResolverTexts: [ValidIpv6ResolverText, SecondValidIpv6ResolverText]);

        DnsProfile profile = AssertAccepted(validationResult);
        Assert.Empty(profile.Ipv4Resolvers);
        Assert.Equal(ParseAddresses(ValidIpv6ResolverText, SecondValidIpv6ResolverText), profile.Ipv6Resolvers);
    }

    [Fact]
    public void DualStackProvider_IsAccepted_WithIpv4AddressesFirst()
    {
        DnsProfileValidationResult validationResult = Validate(
            ipv4ResolverTexts: [ValidIpv4ResolverText],
            ipv6ResolverTexts: [ValidIpv6ResolverText]);

        DnsProfile profile = AssertAccepted(validationResult);
        Assert.Equal(ParseAddresses(ValidIpv4ResolverText), profile.Ipv4Resolvers);
        Assert.Equal(ParseAddresses(ValidIpv6ResolverText), profile.Ipv6Resolvers);
        Assert.Equal(ParseAddresses(ValidIpv4ResolverText, ValidIpv6ResolverText), profile.AllResolvers);
    }

    [Fact]
    public void AcceptedProvider_HasTheGivenIdentifier_RequiresEncryption_AndIsNotBuiltIn()
    {
        DnsProfile profile = AssertAccepted(Validate(profileId: "user-my-provider-2"));

        Assert.Equal("user-my-provider-2", profile.ProfileId);
        Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, profile.EncryptionBehavior);
        Assert.False(profile.IsBuiltIn);
    }

    [Fact]
    public void AcceptedProvider_HasItsNameAndDnsOverHttpsAddressTrimmed()
    {
        DnsProfile profile = AssertAccepted(Validate(
            displayName: "  Home DNS \t",
            dnsOverHttpsTemplate: "  https://dns.home-provider.example/dns-query \r\n"));

        Assert.Equal("Home DNS", profile.DisplayName);
        Assert.Equal("https://dns.home-provider.example/dns-query", profile.DnsOverHttpsTemplate);
    }

    [Fact]
    public void AcceptedProvider_SaysInWordsThatDnsGuardianCannotVouchForIt_AndClaimsNoDocumentation()
    {
        DnsProfile profile = AssertAccepted(Validate());

        Assert.False(string.IsNullOrWhiteSpace(profile.Description));
        Assert.False(string.IsNullOrWhiteSpace(profile.FilteringDescription));
        Assert.False(string.IsNullOrWhiteSpace(profile.VerificationDescription));
        Assert.Null(profile.DocumentationUrl);
    }

    [Fact]
    public void BlankAddressEntries_AreIgnored()
    {
        DnsProfileValidationResult validationResult = Validate(
            ipv4ResolverTexts: ["", "  ", null, ValidIpv4ResolverText, "\t"],
            ipv6ResolverTexts: [null, "", ValidIpv6ResolverText]);

        DnsProfile profile = AssertAccepted(validationResult);
        Assert.Equal(ParseAddresses(ValidIpv4ResolverText), profile.Ipv4Resolvers);
        Assert.Equal(ParseAddresses(ValidIpv6ResolverText), profile.Ipv6Resolvers);
    }

    [Fact]
    public void AddressesWithSpacesAroundThem_AreAccepted()
    {
        DnsProfile profile = AssertAccepted(Validate(
            ipv4ResolverTexts: ["  194.242.2.2 "],
            ipv6ResolverTexts: [" 2a07:e340::ad1:ff  "]));

        Assert.Equal(ParseAddresses(ValidIpv4ResolverText), profile.Ipv4Resolvers);
        Assert.Equal(ParseAddresses(ValidIpv6ResolverText), profile.Ipv6Resolvers);
    }

    [Theory]
    [InlineData("192.168.1.53")]
    [InlineData("10.0.0.53")]
    [InlineData("172.16.0.53")]
    public void PrivateIpv4Address_IsAccepted_BecauseAHomeDnsServerCanOfferDnsOverHttps(string privateAddressText)
    {
        DnsProfile profile = AssertAccepted(Validate(ipv4ResolverTexts: [privateAddressText], ipv6ResolverTexts: []));

        Assert.Equal(ParseAddresses(privateAddressText), profile.Ipv4Resolvers);
    }

    [Fact]
    public void PrivateIpv6Address_IsAccepted_BecauseAHomeDnsServerCanOfferDnsOverHttps()
    {
        DnsProfile profile = AssertAccepted(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: ["fd00::53"]));

        Assert.Equal(ParseAddresses("fd00::53"), profile.Ipv6Resolvers);
    }

    [Fact]
    public void Ipv6AddressWrittenInFull_IsAccepted_AndKeptInItsShortForm()
    {
        DnsProfile profile = AssertAccepted(Validate(
            ipv4ResolverTexts: [],
            ipv6ResolverTexts: ["2A07:E340:0000:0000:0000:0000:0AD1:00FF"]));

        Assert.Equal(ParseAddresses(ValidIpv6ResolverText), profile.Ipv6Resolvers);
    }

    [Fact]
    public void NameOfExactlyTheMaximumLength_IsAccepted()
    {
        string longestAllowedName = new('n', DnsProfileValidator.MaximumDisplayNameLength);

        DnsProfile profile = AssertAccepted(Validate(displayName: longestAllowedName));

        Assert.Equal(longestAllowedName, profile.DisplayName);
    }

    [Fact]
    public void DnsOverHttpsAddressOfExactlyTheMaximumLength_IsAccepted()
    {
        string longestAllowedTemplate = CreateDnsOverHttpsTemplateOfLength(DnsProfileValidator.MaximumDnsOverHttpsTemplateLength);

        DnsProfile profile = AssertAccepted(Validate(dnsOverHttpsTemplate: longestAllowedTemplate));

        Assert.Equal(longestAllowedTemplate, profile.DnsOverHttpsTemplate);
    }

    [Fact]
    public void ProviderThatSharesNothingWithAnExistingUserProvider_IsAccepted()
    {
        DnsProfile existingUserProfile = CreateExistingUserProfile();

        DnsProfileValidationResult validationResult = Validate(
            profileId: "user-another",
            displayName: "Another provider",
            ipv4ResolverTexts: ["76.76.2.0"],
            ipv6ResolverTexts: [],
            existingProfiles: [DnsProfile.Quad9Secure, existingUserProfile]);

        AssertAccepted(validationResult);
    }

    // ---- Name ----------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void MissingName_IsRejected(string? displayName)
    {
        AssertRejected(Validate(displayName: displayName));
    }

    [Fact]
    public void NameLongerThanTheMaximum_IsRejected()
    {
        string tooLongName = new('n', DnsProfileValidator.MaximumDisplayNameLength + 1);

        AssertRejected(Validate(displayName: tooLongName));
    }

    [Theory]
    [InlineData("Home\nDNS")]
    [InlineData("Home\tDNS")]
    [InlineData("Home\0DNS")]
    [InlineData("Home\u001bDNS")]
    [InlineData("Home\u0085DNS")]
    public void NameWithAControlCharacter_IsRejected(string displayName)
    {
        AssertRejected(Validate(displayName: displayName));
    }

    [Theory]
    [InlineData("Quad9")]
    [InlineData("quad9")]
    [InlineData("QUAD9")]
    [InlineData("  Quad9  ")]
    [InlineData("Cloudflare")]
    [InlineData("CLOUDFLARE")]
    [InlineData("Google Public DNS")]
    [InlineData("google public dns")]
    public void NameOfAProviderDnsGuardianAlreadyNames_InAnyCase_IsRejected(string displayName)
    {
        AssertRejected(Validate(displayName: displayName));
    }

    [Theory]
    [InlineData("Cloudflare")]
    [InlineData("Google Public DNS")]
    public void NameOfAWellKnownProvider_IsRejected_EvenWhenNoProfileExistsForIt(string displayName)
    {
        // Cloudflare and Google have no profile, so the name can only be found among the
        // providers the evaluator recognizes.
        AssertRejected(Validate(displayName: displayName, existingProfiles: []));
    }

    [Theory]
    [InlineData("Existing provider")]
    [InlineData("existing PROVIDER")]
    public void NameOfAnExistingUserProvider_InAnyCase_IsRejected(string displayName)
    {
        DnsProfile existingUserProfile = CreateExistingUserProfile();

        AssertRejected(Validate(displayName: displayName, existingProfiles: [DnsProfile.Quad9Secure, existingUserProfile]));
    }

    // ---- Addresses -----------------------------------------------------------------

    [Fact]
    public void NoAddressesAtAll_IsRejected()
    {
        AssertRejected(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: []));
    }

    [Fact]
    public void OnlyBlankAddresses_IsRejected()
    {
        AssertRejected(Validate(ipv4ResolverTexts: ["", null, "  "], ipv6ResolverTexts: [" "]));
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("dns.example")]
    [InlineData("194.242.2")]
    [InlineData("194.242.2.2.14")]
    [InlineData("194.242.2.256")]
    [InlineData("194.242.2.2:53")]
    [InlineData("194.242.2.2/24")]
    [InlineData("94,140,14,14")]
    [InlineData("https://194.242.2.2")]
    public void MalformedIpv4Address_IsRejected(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [addressText], ipv6ResolverTexts: []));
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("2a07:e340::ad1::ff")]
    [InlineData("2a07:e340:ad1:ff")]
    [InlineData("2a07:e340::ad1:gggg")]
    [InlineData("2a07:e340::ad1:ff/64")]
    public void MalformedIpv6Address_IsRejected(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: [addressText]));
    }

    [Theory]
    [InlineData("9")]
    [InlineData("9.9")]
    [InlineData("9.9.9")]
    [InlineData("009.009.009.009")]
    [InlineData("010.010.010.010")]
    [InlineData("0x5e.140.14.14")]
    [InlineData("1586236942")]
    public void Ipv4Shorthand_IsRejected_BecauseItWouldBeReadAsAnAddressTheUserDidNotMean(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [addressText], ipv6ResolverTexts: []));
    }

    [Fact]
    public void Ipv6AddressInAnIpv4Field_IsRejected()
    {
        AssertRejected(Validate(ipv4ResolverTexts: [ValidIpv6ResolverText], ipv6ResolverTexts: []));
    }

    [Fact]
    public void Ipv4AddressInAnIpv6Field_IsRejected()
    {
        AssertRejected(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: [ValidIpv4ResolverText]));
    }

    [Theory]
    [InlineData("fe80::1%12")]
    [InlineData("2a07:e340::ad1:ff%12")]
    [InlineData("fe80::1%eth0")]
    public void Ipv6AddressWithAZone_IsRejected_BecauseItNamesAnAdapterOnThisPc(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: [addressText]));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.53")]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("224.0.0.1")]
    [InlineData("239.255.255.250")]
    [InlineData("240.0.0.1")]
    public void Ipv4AddressThatCannotBeADnsServer_IsRejected(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [addressText], ipv6ResolverTexts: []));
    }

    [Theory]
    [InlineData("::1")]
    [InlineData("::")]
    [InlineData("ff02::1")]
    [InlineData("ff05::1:3")]
    [InlineData("::ffff:9.9.9.9")]
    [InlineData("::ffff:194.242.2.2")]
    public void Ipv6AddressThatCannotBeADnsServer_IsRejected(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: [addressText]));
    }

    [Theory]
    [InlineData("fec0:0:0:ffff::1")]
    [InlineData("fec0:0:0:ffff::2")]
    [InlineData("fec0:0:0:ffff::3")]
    public void WindowsPlaceholderIpv6Address_IsRejected_BecauseItIsNotAServerAnyoneConfigured(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: [addressText]));
    }

    [Fact]
    public void SameIpv4AddressTwice_IsRejected()
    {
        AssertRejected(Validate(ipv4ResolverTexts: [ValidIpv4ResolverText, ValidIpv4ResolverText], ipv6ResolverTexts: []));
    }

    [Fact]
    public void SameIpv6AddressTwice_IsRejected_EvenWhenWrittenDifferently()
    {
        AssertRejected(Validate(
            ipv4ResolverTexts: [],
            ipv6ResolverTexts: ["2a07:e340::ad1:ff", "2A07:E340:0:0:0:0:AD1:FF"]));
    }

    [Fact]
    public void MoreThanTwoIpv4Addresses_IsRejected()
    {
        AssertRejected(Validate(ipv4ResolverTexts: ["194.242.2.2", "194.242.2.3", "194.242.2.4"], ipv6ResolverTexts: []));
    }

    [Fact]
    public void MoreThanTwoIpv6Addresses_IsRejected()
    {
        AssertRejected(Validate(
            ipv4ResolverTexts: [],
            ipv6ResolverTexts: ["2a07:e340::ad1:ff", "2a07:e340::ad2:ff", "2a07:e340::ad3:ff"]));
    }

    [Theory]
    [InlineData("9.9.9.9")]
    [InlineData("149.112.112.112")]
    [InlineData("1.1.1.1")]
    [InlineData("1.0.0.1")]
    [InlineData("8.8.8.8")]
    [InlineData("8.8.4.4")]
    public void Ipv4AddressOfAProviderDnsGuardianAlreadyNames_IsRejected(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [addressText], ipv6ResolverTexts: []));
    }

    [Theory]
    [InlineData("2620:fe::fe")]
    [InlineData("2620:fe::9")]
    [InlineData("2620:00fe:0:0:0:0:0:00fe")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2606:4700:4700::1001")]
    [InlineData("2001:4860:4860::8888")]
    [InlineData("2001:4860:4860::8844")]
    public void Ipv6AddressOfAProviderDnsGuardianAlreadyNames_IsRejected(string addressText)
    {
        AssertRejected(Validate(ipv4ResolverTexts: [], ipv6ResolverTexts: [addressText]));
    }

    [Fact]
    public void AddressOfAWellKnownProvider_IsRejected_EvenAlongsideAnAddressOfTheUsersOwn()
    {
        AssertRejected(Validate(ipv4ResolverTexts: [ValidIpv4ResolverText, "1.1.1.1"], ipv6ResolverTexts: []));
    }

    [Fact]
    public void AddressOfAWellKnownProvider_IsRejected_EvenWhenNoProfileExistsForIt()
    {
        AssertRejected(Validate(ipv4ResolverTexts: ["8.8.8.8"], ipv6ResolverTexts: [], existingProfiles: []));
    }

    [Fact]
    public void AddressOfAnExistingUserProvider_IsRejected()
    {
        DnsProfile existingUserProfile = CreateExistingUserProfile();

        DnsProfileValidationResult validationResult = Validate(
            profileId: "user-another",
            displayName: "Another provider",
            ipv4ResolverTexts: [existingUserProfile.Ipv4Resolvers[0].ToString()],
            ipv6ResolverTexts: [],
            existingProfiles: [DnsProfile.Quad9Secure, existingUserProfile]);

        AssertRejected(validationResult);
    }

    [Fact]
    public void RejectedAddress_IsNamedInTheProblem_SoTheUserCanFindIt()
    {
        DnsProfileValidationResult validationResult = Validate(ipv4ResolverTexts: [ValidIpv4ResolverText, "127.0.0.1"], ipv6ResolverTexts: []);

        AssertRejected(validationResult);
        Assert.Contains(validationResult.Problems, problem => problem.Contains("127.0.0.1", StringComparison.Ordinal));
    }

    // ---- DNS over HTTPS address ----------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingDnsOverHttpsAddress_IsRejected(string? dnsOverHttpsTemplate)
    {
        AssertRejected(Validate(dnsOverHttpsTemplate: dnsOverHttpsTemplate));
    }

    [Theory]
    [InlineData("http://dns.home-provider.example/dns-query")]
    [InlineData("HTTP://dns.home-provider.example/dns-query")]
    [InlineData("dns.home-provider.example/dns-query")]
    [InlineData("//dns.home-provider.example/dns-query")]
    [InlineData("ftp://dns.home-provider.example/dns-query")]
    [InlineData("file:///C:/dns-query")]
    [InlineData("tls://dns.home-provider.example")]
    [InlineData("https:dns.home-provider.example/dns-query")]
    [InlineData("https:\\\\dns.home-provider.example\\dns-query")]
    [InlineData("https://")]
    [InlineData("https:///dns-query")]
    [InlineData("194.242.2.2")]
    public void DnsOverHttpsAddressThatIsNotAnHttpsAddress_IsRejected_BecauseLookupsWouldNotBeEncrypted(string dnsOverHttpsTemplate)
    {
        AssertRejected(Validate(dnsOverHttpsTemplate: dnsOverHttpsTemplate));
    }

    [Theory]
    [InlineData("https://someone@dns.home-provider.example/dns-query")]
    [InlineData("https://someone:secret@dns.home-provider.example/dns-query")]
    [InlineData("https://dns.quad9.net@dns.home-provider.example/dns-query")]
    public void DnsOverHttpsAddressWithUserInformation_IsRejected(string dnsOverHttpsTemplate)
    {
        AssertRejected(Validate(dnsOverHttpsTemplate: dnsOverHttpsTemplate));
    }

    [Theory]
    [InlineData("https://dns.home-provider.example/dns-query#part")]
    [InlineData("https://dns.home-provider.example/dns-query#")]
    public void DnsOverHttpsAddressWithAFragment_IsRejected(string dnsOverHttpsTemplate)
    {
        AssertRejected(Validate(dnsOverHttpsTemplate: dnsOverHttpsTemplate));
    }

    [Theory]
    [InlineData("https://dns.home-provider.example/dns query")]
    [InlineData("https://dns.home-provider.example/dns\tquery")]
    [InlineData("https://dns.home-provider.example/dns\nquery")]
    public void DnsOverHttpsAddressWithASpaceInside_IsRejected(string dnsOverHttpsTemplate)
    {
        AssertRejected(Validate(dnsOverHttpsTemplate: dnsOverHttpsTemplate));
    }

    [Fact]
    public void DnsOverHttpsAddressLongerThanTheMaximum_IsRejected()
    {
        string tooLongTemplate = CreateDnsOverHttpsTemplateOfLength(DnsProfileValidator.MaximumDnsOverHttpsTemplateLength + 1);

        AssertRejected(Validate(dnsOverHttpsTemplate: tooLongTemplate));
    }

    // ---- Identifier ----------------------------------------------------------------

    [Theory]
    [InlineData("user-a", true)]
    [InlineData("user-0", true)]
    [InlineData("user-home-dns-2", true)]
    [InlineData("user--", true)]
    [InlineData("user-0123456789012345678901234567890123456789", true)]
    [InlineData("user-01234567890123456789012345678901234567890", false)]
    [InlineData("", false)]
    [InlineData("user-", false)]
    [InlineData("user", false)]
    [InlineData("home-dns", false)]
    [InlineData("quad9-secure", false)]
    [InlineData("User-home", false)]
    [InlineData("USER-home", false)]
    [InlineData("user-Home", false)]
    [InlineData("user-home dns", false)]
    [InlineData(" user-home", false)]
    [InlineData("user-home ", false)]
    [InlineData("user-home_dns", false)]
    [InlineData("user-home.dns", false)]
    [InlineData("user-..", false)]
    [InlineData("user-../evil", false)]
    [InlineData("../user-evil", false)]
    [InlineData("user-a/b", false)]
    [InlineData("user-a\\b", false)]
    [InlineData("user-a:b", false)]
    [InlineData("user-caf\u00e9", false)]
    [InlineData("user-\u0661", false)]
    [InlineData("user-a\0", false)]
    [InlineData("user-a\n", false)]
    public void IsValidUserProfileId_AcceptsOnlyThePrefixFollowedByOneToFortyLowercaseLettersDigitsOrHyphens(
        string profileId,
        bool expectedToBeValid)
    {
        Assert.Equal(expectedToBeValid, DnsProfileValidator.IsValidUserProfileId(profileId));
    }

    [Theory]
    [InlineData("home-dns")]
    [InlineData("quad9-secure")]
    [InlineData("User-home")]
    [InlineData("user-Home")]
    [InlineData("user-a/b")]
    [InlineData("user-..")]
    [InlineData("user-../evil")]
    [InlineData("user-")]
    [InlineData("")]
    [InlineData("user-01234567890123456789012345678901234567890")]
    public void IdentifierThatIsNotAUserProfileIdentifier_IsRejected(string profileId)
    {
        AssertRejected(Validate(profileId: profileId));
    }

    [Fact]
    public void IdentifierAlreadyUsed_IsRejected()
    {
        DnsProfile existingUserProfile = CreateExistingUserProfile();

        DnsProfileValidationResult validationResult = Validate(
            profileId: existingUserProfile.ProfileId,
            displayName: "Another provider",
            ipv4ResolverTexts: ["76.76.2.0"],
            ipv6ResolverTexts: [],
            existingProfiles: [DnsProfile.Quad9Secure, existingUserProfile]);

        AssertRejected(validationResult);
    }

    // ---- Several problems, and misuse ----------------------------------------------

    [Fact]
    public void SeveralProblemsAtOnce_AreAllReported()
    {
        DnsProfileValidationResult validationResult = Validate(
            profileId: "Not A Valid Identifier",
            displayName: "Quad9",
            ipv4ResolverTexts: ["127.0.0.1", "9.9"],
            ipv6ResolverTexts: ["ff02::1"],
            dnsOverHttpsTemplate: "http://dns.home-provider.example/dns-query");

        AssertRejected(validationResult);

        // One each for: the identifier, the name, each of the three addresses, and the
        // DNS over HTTPS address.
        Assert.Equal(6, validationResult.Problems.Count);
        Assert.Equal(validationResult.Problems.Count, validationResult.Problems.Distinct().Count());
        Assert.Contains(validationResult.Problems, problem => problem.Contains("127.0.0.1", StringComparison.Ordinal));
        Assert.Contains(validationResult.Problems, problem => problem.Contains("9.9", StringComparison.Ordinal));
        Assert.Contains(validationResult.Problems, problem => problem.Contains("ff02::1", StringComparison.Ordinal));
        Assert.Contains(validationResult.Problems, problem => problem.Contains("https://", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingAddressesAndABadDnsOverHttpsAddress_AreBothReported()
    {
        DnsProfileValidationResult validationResult = Validate(
            ipv4ResolverTexts: [],
            ipv6ResolverTexts: [],
            dnsOverHttpsTemplate: "http://dns.home-provider.example/dns-query");

        AssertRejected(validationResult);
        Assert.Equal(2, validationResult.Problems.Count);
    }

    [Fact]
    public void MissingArguments_AreRefused()
    {
        Assert.Throws<ArgumentNullException>(() => DnsProfileValidator.Validate(null!, ValidDisplayName, [], [], ValidDnsOverHttpsTemplate, []));
        Assert.Throws<ArgumentNullException>(() => DnsProfileValidator.Validate(ValidProfileId, ValidDisplayName, null!, [], ValidDnsOverHttpsTemplate, []));
        Assert.Throws<ArgumentNullException>(() => DnsProfileValidator.Validate(ValidProfileId, ValidDisplayName, [], null!, ValidDnsOverHttpsTemplate, []));
        Assert.Throws<ArgumentNullException>(() => DnsProfileValidator.Validate(ValidProfileId, ValidDisplayName, [], [], ValidDnsOverHttpsTemplate, null!));
        Assert.Throws<ArgumentNullException>(() => DnsProfileValidator.IsValidUserProfileId(null!));
    }

    // ---- Helpers --------------------------------------------------------------------

    /// <summary>
    /// Validates a provider whose every detail is valid unless a test overrides it, against
    /// the built-in profiles unless others are given. Leaving an address list out gives one
    /// valid address of that family; pass an empty list to give none.
    /// </summary>
    private static DnsProfileValidationResult Validate(
        string profileId = ValidProfileId,
        string? displayName = ValidDisplayName,
        IReadOnlyList<string?>? ipv4ResolverTexts = null,
        IReadOnlyList<string?>? ipv6ResolverTexts = null,
        string? dnsOverHttpsTemplate = ValidDnsOverHttpsTemplate,
        IReadOnlyList<DnsProfile>? existingProfiles = null)
    {
        return DnsProfileValidator.Validate(
            profileId,
            displayName,
            ipv4ResolverTexts ?? [ValidIpv4ResolverText],
            ipv6ResolverTexts ?? [ValidIpv6ResolverText],
            dnsOverHttpsTemplate,
            existingProfiles ?? DnsProfile.BuiltIn);
    }

    private static DnsProfile AssertAccepted(DnsProfileValidationResult validationResult)
    {
        // Problems are checked first so that a failure shows which problem was raised.
        Assert.Empty(validationResult.Problems);
        Assert.True(validationResult.IsValid);
        Assert.NotNull(validationResult.Profile);
        return validationResult.Profile;
    }

    private static void AssertRejected(DnsProfileValidationResult validationResult)
    {
        Assert.Null(validationResult.Profile);
        Assert.False(validationResult.IsValid);
        Assert.NotEmpty(validationResult.Problems);
        Assert.All(validationResult.Problems, AssertIsPlainLanguageSentence);
    }

    private static void AssertIsPlainLanguageSentence(string problem)
    {
        Assert.False(string.IsNullOrWhiteSpace(problem));
        Assert.EndsWith(".", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", problem, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(problem, character => char.IsControl(character));
    }

    private static DnsProfile CreateExistingUserProfile()
    {
        return AssertAccepted(DnsProfileValidator.Validate(
            "user-existing",
            "Existing provider",
            ["185.228.168.9"],
            ["2a0d:2a00:1::2"],
            "https://dns.existing-provider.example/dns-query",
            DnsProfile.BuiltIn));
    }

    private static string CreateDnsOverHttpsTemplateOfLength(int length)
    {
        const string TemplateStart = "https://dns.home-provider.example/";
        return TemplateStart + new string('q', length - TemplateStart.Length);
    }

    private static IPAddress[] ParseAddresses(params string[] addressTexts)
    {
        return addressTexts.Select(IPAddress.Parse).ToArray();
    }

    [Theory]
    [InlineData("Quad9\u200B")]
    [InlineData("\uFEFFQuad9")]
    [InlineData("Quad\uFF19")]
    [InlineData("Quad 9")]
    [InlineData("Quad9.")]
    [InlineData("quad-9")]
    [InlineData("A\u202EB")]
    [InlineData("A\u2028B")]
    public void NameThatLooksLikeAKnownProvider_OrHidesCharacters_IsRefused(string displayName)
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-lookalike", displayName, ["192.0.2.53"], [], "https://dns.example/dns-query", DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
        Assert.NotEmpty(result.Problems);
    }

    [Theory]
    [InlineData("https://@dns.example/q")]
    [InlineData("https://localhost/dns-query")]
    [InlineData("https://127.0.0.1/dns-query")]
    [InlineData("https://[::1]/dns-query")]
    [InlineData("https://dns.example/q\u200B")]
    [InlineData("https://dns.example:0/q")]
    [InlineData("https://dns.example/dns-query{?dns}")]
    [InlineData("https://dns.quad9.net/dns-query")]
    [InlineData("HTTPS://DNS.QUAD9.NET/dns-query")]
    [InlineData("https://cloudflare-dns.com/dns-query")]
    public void DnsOverHttpsAddressThatIsUnusableOrBelongsToAKnownProvider_IsRefused(string dnsOverHttpsTemplate)
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-template", "My provider", ["192.0.2.53"], [], dnsOverHttpsTemplate, DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
        Assert.NotEmpty(result.Problems);
    }

    [Theory]
    [InlineData("0.0.0.1", "")]
    [InlineData("169.254.1.1", "")]
    [InlineData("", "fe80::1")]
    [InlineData("", "fec0:0:0:ffff::4")]
    [InlineData("", "::9.9.9.9")]
    [InlineData("", "[2001:db8::53]")]
    [InlineData("", "[2001:db8::53]:443")]
    public void AddressThatCannotBeADnsServer_IsRefused(string ipv4ResolverText, string ipv6ResolverText)
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-address", "My provider", [ipv4ResolverText], [ipv6ResolverText], "https://dns.example/dns-query", DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
        Assert.NotEmpty(result.Problems);
    }

    [Fact]
    public void MissingNameAndMissingAddresses_AreBothReportedAtOnce()
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-empty", "", [], [], "https://dns.example/dns-query", DnsProfile.BuiltIn);

        Assert.Contains(result.Problems, problem => problem.Contains("name", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Problems, problem => problem.Contains("at least one DNS server address", StringComparison.Ordinal));
    }

    [Fact]
    public void AddressesOfTwoKnownProviders_AreBothReported()
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-two", "My provider", ["9.9.9.9", "1.1.1.1"], [], "https://dns.example/dns-query", DnsProfile.BuiltIn);

        Assert.Contains(result.Problems, problem => problem.Contains("Quad9", StringComparison.Ordinal));
        Assert.Contains(result.Problems, problem => problem.Contains("Cloudflare", StringComparison.Ordinal));
    }

    // ---- A well-known provider added as itself ------------------------------------------

    [Theory]
    [InlineData("Cloudflare", "1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "https://cloudflare-dns.com/dns-query")]
    [InlineData("Google Public DNS", "8.8.8.8", "8.8.4.4", "2001:4860:4860::8888", "https://dns.google/dns-query")]
    [InlineData("AdGuard", "94.140.14.14", "94.140.15.15", "2a10:50c0::ad1:ff", "https://dns.adguard-dns.com/dns-query")]
    public void AWellKnownProvider_CanBeAddedAsItself(string providerName, string firstIpv4, string secondIpv4, string ipv6, string dnsOverHttpsTemplate)
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-well-known", providerName, [firstIpv4, secondIpv4], [ipv6], dnsOverHttpsTemplate, DnsProfile.BuiltIn);

        Assert.Empty(result.Problems);
        Assert.NotNull(result.Profile);
        Assert.Equal(providerName, result.Profile.DisplayName);
        Assert.False(result.Profile.IsBuiltIn);
        Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, result.Profile.EncryptionBehavior);
    }

    [Fact]
    public void AWellKnownProvidersServers_CannotBeAddedUnderAnotherName()
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-well-known", "My fast DNS", ["1.1.1.1"], [], "https://cloudflare-dns.com/dns-query", DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
        Assert.Contains("These DNS servers belong to Cloudflare. Use the name Cloudflare.", result.Problems);
    }

    [Fact]
    public void AWellKnownProvidersServers_CannotBeAddedWithAnotherDnsOverHttpsAddress()
    {
        // Otherwise lookups shown as "Cloudflare" could be sent to someone else's server.
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-well-known", "Cloudflare", ["1.1.1.1"], [], "https://dns.example/dns-query", DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
        Assert.Contains("The DNS over HTTPS address of Cloudflare is https://cloudflare-dns.com/dns-query.", result.Problems);
    }

    [Fact]
    public void AWellKnownProvidersName_StillCannotBeGivenToOtherServers()
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-well-known", "Cloudflare", ["203.0.113.5"], [], "https://dns.example/dns-query", DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
    }

    [Fact]
    public void ServersOfTwoWellKnownProviders_CannotBeMixedInOneProvider()
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-well-known", "Cloudflare", ["1.1.1.1", "8.8.8.8"], [], "https://cloudflare-dns.com/dns-query", DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
    }

    [Fact]
    public void Quad9_WhichIsAlreadyOffered_CannotBeAddedAgain()
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-well-known", "Quad9", ["9.9.9.9"], [], "https://dns.quad9.net/dns-query", DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
    }

    [Fact]
    public void AWellKnownProvider_CannotBeAddedTwice()
    {
        DnsProfile cloudflare = DnsProfileValidator.Validate(
            "user-first", "Cloudflare", ["1.1.1.1"], [], "https://cloudflare-dns.com/dns-query", DnsProfile.BuiltIn).Profile!;

        DnsProfileValidationResult second = DnsProfileValidator.Validate(
            "user-second", "Cloudflare", ["1.0.0.1"], [], "https://cloudflare-dns.com/dns-query", [.. DnsProfile.BuiltIn, cloudflare]);

        Assert.Null(second.Profile);
    }

    [Theory]
    [InlineData("1.1.1.1", "Cloudflare")]
    [InlineData(" 1.0.0.1 ", "Cloudflare")]
    [InlineData("2606:4700:4700::1111", "Cloudflare")]
    [InlineData("8.8.4.4", "Google Public DNS")]
    [InlineData("2001:4860:4860::8844", "Google Public DNS")]
    [InlineData("94.140.15.15", "AdGuard")]
    [InlineData("2a10:50c0::ad2:ff", "AdGuard")]
    public void TheFormIsFilledIn_ForAnAddressOfAWellKnownProvider(string enteredText, string expectedProviderName)
    {
        Assert.Equal(expectedProviderName, DnsProfileValidator.FindWellKnownProviderForAddress(enteredText)?.ProviderName);
    }

    [Theory]
    [InlineData("9.9.9.9")]
    [InlineData("203.0.113.5")]
    [InlineData("1.1.1")]
    [InlineData("cloudflare")]
    [InlineData("")]
    [InlineData(null)]
    public void TheFormIsNotFilledIn_ForQuad9_ForOtherAddresses_OrForTextThatIsNotAnAddress(string? enteredText)
    {
        Assert.Null(DnsProfileValidator.FindWellKnownProviderForAddress(enteredText));
    }

    [Fact]
    public void Quad9WithoutMalwareBlocking_WhichIsAlreadyOffered_CannotBeAddedByHand()
    {
        DnsProfileValidationResult asItself = DnsProfileValidator.Validate(
            "user-quad9-unfiltered", "Quad9 (no malware blocking)", ["9.9.9.10", "149.112.112.10"], ["2620:fe::10", "2620:fe::fe:10"],
            "https://dns10.quad9.net/dns-query", DnsProfile.BuiltIn);
        DnsProfileValidationResult underAnotherName = DnsProfileValidator.Validate(
            "user-quad9-unfiltered", "Quad9 secure", ["9.9.9.10"], [], "https://dns10.quad9.net/dns-query", DnsProfile.BuiltIn);

        Assert.Null(asItself.Profile);
        Assert.Null(underAnotherName.Profile);
    }

    [Fact]
    public void Quad9WithoutMalwareBlocking_IsNotInTheListWindowsCarries()
    {
        // Otherwise a connection set to "use Windows' own list" for these servers would be
        // reported as encrypted when it is not.
        Assert.False(DnsProvider.Quad9WithoutMalwareBlocking.IsInWindowsKnownServerList);
    }

    [Theory]
    [InlineData("9.9.9.10")]
    [InlineData("149.112.112.10")]
    [InlineData("2620:fe::fe:10")]
    public void TheFormIsNotFilledIn_ForAnAddressOfQuad9WithoutMalwareBlocking_WhichIsAlreadyOffered(string enteredText)
    {
        Assert.Null(DnsProfileValidator.FindWellKnownProviderForAddress(enteredText));
    }

    [Theory]
    [InlineData("https://cloudflare-dns.com/dns-query", "Cloudflare")]
    [InlineData(" https://DNS.Google/dns-query ", "Google Public DNS")]
    [InlineData("https://dns.adguard-dns.com/dns-query", "AdGuard")]
    public void TheFormIsFilledIn_ForTheDnsOverHttpsAddressOfAWellKnownProvider(string enteredText, string expectedProviderName)
    {
        Assert.Equal(expectedProviderName, DnsProfileValidator.FindWellKnownProviderForDnsOverHttpsAddress(enteredText)?.ProviderName);
    }

    [Theory]
    [InlineData("https://dns.quad9.net/dns-query")]
    [InlineData("https://dns10.quad9.net/dns-query")]
    [InlineData("https://dns.example/dns-query")]
    [InlineData("cloudflare")]
    [InlineData("")]
    [InlineData(null)]
    public void TheFormIsNotFilledIn_ForQuad9sOwnDnsOverHttpsAddress_OrAnyOtherText(string? enteredText)
    {
        Assert.Null(DnsProfileValidator.FindWellKnownProviderForDnsOverHttpsAddress(enteredText));
    }

    // ---- Names that could pass for another provider (security review, Milestone 9) ------

    [Theory]
    [InlineData("Quad９")]            // full-width digit nine
    [InlineData("Quad9ㅤ")]           // invisible Hangul filler, which counts as a letter
    [InlineData("Ｃloudflare")]       // full-width C
    [InlineData("Quаd9")]            // Cyrillic a
    [InlineData("Home​DNS")]         // zero-width space
    [InlineData("Café DNS")]         // any letter outside plain English
    public void NameWithAnythingButPlainEnglishLettersDigitsAndAFewMarks_IsRejected(string displayName)
    {
        // The elevated helper is built without Unicode normalization, so lookalikes are
        // kept out by allowing only characters that have none.
        AssertRejected(Validate(displayName: displayName));
    }

    [Theory]
    [InlineData("Home DNS")]
    [InlineData("Office (2nd floor) - Smith & Co.")]
    [InlineData("Dad's server")]
    public void NameInPlainEnglishLettersDigitsAndTheAllowedMarks_IsAccepted(string displayName)
    {
        Assert.NotNull(Validate(displayName: displayName).Profile);
    }

    [Theory]
    [InlineData("Quad9 Secure")]
    [InlineData("My Cloudflare DNS")]
    [InlineData("Google DNS")]
    [InlineData("AdGuard Family")]
    [InlineData("quad-9 (recommended)")]
    public void NameThatContainsAWellKnownProvidersName_OnSomeoneElsesService_IsRejected(string displayName)
    {
        AssertRejected(Validate(displayName: displayName));
    }

    [Theory]
    [InlineData("Quad9 ECS", "9.9.9.11", "https://dns11.quad9.net/dns-query")]
    [InlineData("AdGuard Family", "94.140.14.15", "https://family.adguard-dns.com/dns-query")]
    public void AnotherServiceOfAWellKnownProvider_CanCarryThatProvidersName_BecauseItsAddressIsInTheProvidersDomain(
        string displayName, string ipv4Server, string dnsOverHttpsTemplate)
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-other-service", displayName, [ipv4Server], [], dnsOverHttpsTemplate, DnsProfile.BuiltIn);

        Assert.Empty(result.Problems);
        Assert.NotNull(result.Profile);
    }

    [Theory]
    [InlineData("https://dns.quad9.net.example.com/dns-query")]
    [InlineData("https://cloudflare-dns.com.evil.example/dns-query")]
    [InlineData("https://dns.google.example.org/dns-query")]
    public void DnsOverHttpsAddressThatOnlyLooksLikeAWellKnownProviders_IsRejected(string dnsOverHttpsTemplate)
    {
        AssertRejected(Validate(dnsOverHttpsTemplate: dnsOverHttpsTemplate));
    }

    [Theory]
    [InlineData("https://203.0.113.53/dns-query")]
    [InlineData("https://[2001:db8::53]/dns-query")]
    public void DnsOverHttpsAddressWithANumericAddressAsHost_IsRefused_BecauseWindowsDoesNotAcceptIt(string dnsOverHttpsTemplate)
    {
        DnsProfileValidationResult result = DnsProfileValidator.Validate(
            "user-numeric-host",
            "Numeric host",
            ["203.0.113.53"],
            [],
            dnsOverHttpsTemplate,
            DnsProfile.BuiltIn);

        Assert.Null(result.Profile);
        Assert.Contains(result.Problems, problem => problem.Contains("numeric address", StringComparison.Ordinal));
    }
}
