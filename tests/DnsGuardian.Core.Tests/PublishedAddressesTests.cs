using DnsGuardian.Core.About;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The About block links only to fixed https addresses, and says "not published yet"
/// for a document that has none.
/// </summary>
public sealed class PublishedAddressesTests
{
    [Fact]
    public void TheAboutBlock_NamesTheFourDocuments_InOrder()
    {
        Assert.Equal(
            ["Privacy policy", "Terms of use", "License agreement", "Source code"],
            PublishedAddresses.All.Select(publishedAddress => publishedAddress.Name));
    }

    [Fact]
    public void WhenEveryDocumentHasAnHttpsAddress_NoneIsReportedAsNotPublished()
    {
        PublishedAddress[] allPublished =
        [
            new("Privacy policy", "https://example.org/privacy"),
            new("Terms of use", "https://example.org/terms"),
        ];

        Assert.Empty(PublishedAddresses.FindNotPublished(allPublished));
        Assert.Equal(new Uri("https://example.org/privacy"), PublishedAddresses.FindLink(allPublished[0]));
    }

    [Fact]
    public void ADocumentWithoutAnAddress_IsReportedByName()
    {
        PublishedAddress[] oneMissing =
        [
            new("Privacy policy", "https://example.org/privacy"),
            new("Terms of use", string.Empty),
        ];

        Assert.Equal(["Terms of use"], PublishedAddresses.FindNotPublished(oneMissing));
        Assert.Null(PublishedAddresses.FindLink(oneMissing[1]));
    }

    [Theory]
    [InlineData("http://example.org/privacy")]
    [InlineData("file:///C:/Windows/notepad.exe")]
    [InlineData("ms-settings:network")]
    [InlineData("example.org/privacy")]
    [InlineData("   ")]
    public void AnythingButAnAbsoluteHttpsAddress_IsNotALink(string address)
    {
        Assert.Null(PublishedAddresses.FindLink(new PublishedAddress("Privacy policy", address)));
    }

    [Fact]
    public void EveryAddressTheAppShips_IsInTheAppThriveOrganizationsRepository()
    {
        Assert.All(
            PublishedAddresses.All,
            publishedAddress => Assert.StartsWith(
                "https://github.com/AppThrive-Ai/dns-guardian",
                publishedAddress.Address,
                StringComparison.Ordinal));
    }

    [Fact]
    public void EveryAddressTheAppShips_IsAnHttpsLink()
    {
        Assert.Empty(PublishedAddresses.FindNotPublished(PublishedAddresses.All));
    }
}
