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
/// The profiles DNS Guardian can set: the two Quad9 services, and nothing else.
/// </summary>
public sealed class DnsProfileTests
{
    // ---- The built-in profile ------------------------------------------------------

    [Fact]
    public void BuiltIn_StartsWithQuad9_TheRecommendedProfile()
    {
        DnsProfile firstBuiltInProfile = DnsProfile.BuiltIn[0];

        Assert.Same(DnsProfile.Quad9Secure, firstBuiltInProfile);
        Assert.Equal("Quad9", firstBuiltInProfile.DisplayName);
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
    public void Quad9WithoutMalwareBlocking_IsOfferedSecond_AndItsNameAndTextSayWhatIsMissing()
    {
        DnsProfile profile = DnsProfile.Quad9WithoutMalwareBlocking;

        Assert.Equal([DnsProfile.Quad9Secure, profile], DnsProfile.BuiltIn);
        Assert.Contains("no malware blocking", profile.DisplayName, StringComparison.Ordinal);
        Assert.Contains("that this service does not block any websites", profile.FilteringDescription, StringComparison.Ordinal);
        Assert.StartsWith("Quad9 states that", profile.FilteringDescription, StringComparison.Ordinal);
        Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, profile.EncryptionBehavior);
        Assert.Equal("https://dns10.quad9.net/dns-query", profile.DnsOverHttpsTemplate);
        Assert.Equal(["9.9.9.10", "149.112.112.10"], profile.Ipv4Resolvers.Select(address => address.ToString()));
        Assert.Equal(["2620:fe::10", "2620:fe::fe:10"], profile.Ipv6Resolvers.Select(address => address.ToString()));
        Assert.Empty(profile.AllResolvers.Intersect(DnsProfile.Quad9Secure.AllResolvers));
    }

    private static IPAddress[] ParseAddresses(params string[] addressTexts)
    {
        return addressTexts.Select(IPAddress.Parse).ToArray();
    }
}
