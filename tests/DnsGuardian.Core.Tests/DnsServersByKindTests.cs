using System.Net;
using DnsGuardian.Core.Home;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// A connection's DNS servers as data are listed by kind, as Windows Settings does
/// (owner, 2026-12-10): a row "IPv4 DNS servers" and a row "IPv6 DNS servers", each with
/// its own addresses, the provider's name in parentheses when recognized, and how they
/// were set. A row is there only when that kind has servers.
/// </summary>
public sealed class DnsServersByKindTests
{
    private const string SetManually = "Set manually on this PC.";
    private const string ProvidedByTheNetwork = "Provided by the network.";

    [Fact]
    public void BothKindsFromOneProvider_AreTwoRows_EachNamingTheProvider()
    {
        List<HomeConnectionFact> rows = HomeDescriber.DescribeDnsServersByKind(
            [IPAddress.Parse("9.9.9.9"), IPAddress.Parse("149.112.112.112")],
            [IPAddress.Parse("2620:fe::fe"), IPAddress.Parse("2620:fe::9")],
            SetManually,
            SetManually);

        Assert.Equal(
            [
                new HomeConnectionFact("IPv4 DNS servers", "9.9.9.9 and 149.112.112.112 (Quad9). Set manually on this PC."),
                new HomeConnectionFact("IPv6 DNS servers", "2620:fe::fe and 2620:fe::9 (Quad9). Set manually on this PC."),
            ],
            rows);
    }

    [Fact]
    public void BothKindsFromTwoProviders_NameEachProviderOnItsOwnRow()
    {
        List<HomeConnectionFact> rows = HomeDescriber.DescribeDnsServersByKind(
            [IPAddress.Parse("1.1.1.1"), IPAddress.Parse("1.0.0.1")],
            [IPAddress.Parse("2620:fe::fe")],
            SetManually,
            SetManually);

        Assert.Equal(
            [
                new HomeConnectionFact("IPv4 DNS servers", "1.1.1.1 and 1.0.0.1 (Cloudflare). Set manually on this PC."),
                new HomeConnectionFact("IPv6 DNS servers", "2620:fe::fe (Quad9). Set manually on this PC."),
            ],
            rows);
    }

    [Fact]
    public void WithIpv4Only_ThereIsNoRowForIpv6()
    {
        List<HomeConnectionFact> rows = HomeDescriber.DescribeDnsServersByKind(
            [IPAddress.Parse("192.168.1.1")],
            [],
            ProvidedByTheNetwork,
            ProvidedByTheNetwork);

        // An address that is no provider's has no parentheses.
        Assert.Equal([new HomeConnectionFact("IPv4 DNS servers", "192.168.1.1. Provided by the network.")], rows);
    }

    [Fact]
    public void KindsSetDifferently_EachSayHowItWasSet_InPlaceOfOneSentenceForBoth()
    {
        List<HomeConnectionFact> rows = HomeDescriber.DescribeDnsServersByKind(
            [IPAddress.Parse("9.9.9.9")],
            [IPAddress.Parse("fd00::1")],
            SetManually,
            ProvidedByTheNetwork);

        Assert.Equal("9.9.9.9 (Quad9). Set manually on this PC.", rows[0].Value);
        Assert.Equal("fd00::1. Provided by the network.", rows[1].Value);
        Assert.DoesNotContain(rows, row => row.Value.Contains("IPv4:", StringComparison.Ordinal) || row.Value.Contains("IPv6:", StringComparison.Ordinal));
    }

    [Fact]
    public void TwoProvidersWithinOneKind_AreBothNamed_AndAnUnknownSourceIsNotSaid()
    {
        List<HomeConnectionFact> rows = HomeDescriber.DescribeDnsServersByKind(
            [IPAddress.Parse("9.9.9.9"), IPAddress.Parse("1.1.1.1")],
            [],
            string.Empty,
            string.Empty);

        Assert.Equal([new HomeConnectionFact("IPv4 DNS servers", "9.9.9.9 and 1.1.1.1 (Quad9 and Cloudflare).")], rows);
    }

    [Fact]
    public void WithoutAnyServer_ThereIsNoRowOfEitherKind()
    {
        Assert.Empty(HomeDescriber.DescribeDnsServersByKind([], [], SetManually, SetManually));
    }
}
