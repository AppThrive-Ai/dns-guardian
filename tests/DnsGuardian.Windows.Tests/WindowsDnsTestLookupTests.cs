using System.Net;
using DnsGuardian.Core.Quad9Test;
using DnsGuardian.Windows.DnsConfiguration;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The parts of the test lookup that can be tested without a lookup leaving the PC: the
/// reverse name is built from the address alone, of Akamai's reply only the record
/// labelled "ns" is copied out, and no lookup is made without time to wait for it.
/// </summary>
public sealed class WindowsDnsTestLookupTests
{
    [Theory]
    [InlineData("9.9.9.9", "9.9.9.9.in-addr.arpa.")]
    [InlineData("203.0.113.53", "53.113.0.203.in-addr.arpa.")]
    [InlineData("2620:fe::fe", "e.f.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.e.f.0.0.0.2.6.2.ip6.arpa.")]
    public void TheReverseLookupName_IsBuiltFromTheAddressAlone(string address, string expectedName)
    {
        Assert.Equal(expectedName, WindowsDnsTestLookup.ComposeReverseLookupName(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("ns", true)]
    [InlineData("ecs", false)]
    [InlineData("ip", false)]
    [InlineData("NS", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OfAkamaisReply_OnlyTheRecordLabelledNs_IsCopiedOut(string? firstString, bool isCopiedOut)
    {
        Assert.Equal(isCopiedOut, WindowsDnsTestLookup.IsRecordWanted(firstString, Quad9ProtocolTest.AkamaiLabelOfTheDnsServiceAddress));
    }

    [Fact]
    public void OfQuad9sReply_EveryTextRecordIsRead()
    {
        Assert.True(WindowsDnsTestLookup.IsRecordWanted("doh", onlyRecordsLabelled: null));
    }

    [Fact]
    public async Task WithoutTimeToWait_NoLookupIsMade_AndThereIsNoResult()
    {
        WindowsDnsTestLookup lookup = new();

        Assert.Equal(DnsTestLookupOutcome.NoReply, (await lookup.LookUpTextAsync(FixedTestLookupName.Quad9ProtocolTest, TimeSpan.Zero)).Outcome);
        Assert.Null(await lookup.LookUpReverseNameAsync(IPAddress.Parse("203.0.113.53"), TimeSpan.Zero));
    }
}
