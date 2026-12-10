using DnsGuardian.Core.Quad9Test;
using DnsGuardian.Windows.DnsConfiguration;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The parts of the test lookups that can be tested without a lookup leaving the PC:
/// the answer of a DNS service that names itself is read strictly, and no lookup is made
/// without time to wait for it.
/// </summary>
public sealed class WindowsDnsTestLookupTests
{
    // The data of one answer as Windows handed it back on the owner's PC on 2026-12-10
    // (shortened after the name): priority 1, then "dns.quad9.net", then parameters.
    private static readonly byte[] AnswerNamingQuad9 =
    [
        0x00, 0x01,
        0x03, (byte)'d', (byte)'n', (byte)'s',
        0x05, (byte)'q', (byte)'u', (byte)'a', (byte)'d', (byte)'9',
        0x03, (byte)'n', (byte)'e', (byte)'t',
        0x00,
        0x00, 0x01, 0x00, 0x06, 0x02, 0x68, 0x33, 0x02, 0x68, 0x32,
    ];

    [Fact]
    public void TheTargetNameOfAnAnswer_IsRead_AndEverythingAfterItIsIgnored()
    {
        Assert.Equal("dns.quad9.net", WindowsDnsTestLookup.ReadServiceBindingTargetName(AnswerNamingQuad9));
    }

    [Fact]
    public void AnAnswerInAnyOtherForm_IsIgnored_NeverGuessedAt()
    {
        // Too short; the root name, which names nothing; a label that runs past the end;
        // a compression pointer; a label too long; a character no host name holds.
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([]));
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([0x00, 0x01]));
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([0x00, 0x01, 0x00]));
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([0x00, 0x01, 0x05, (byte)'a', (byte)'b']));
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([0x00, 0x01, 0xC0, 0x0C]));
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([0x00, 0x01, 0x40, .. new byte[64], 0x00]));
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([0x00, 0x01, 0x03, (byte)'a', (byte)' ', (byte)'b', 0x00]));
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName([0x00, 0x01, 0x03, (byte)'a', (byte)'<', (byte)'b', 0x00]));

        // The name without its ending zero byte.
        Assert.Null(WindowsDnsTestLookup.ReadServiceBindingTargetName(AnswerNamingQuad9.AsSpan(0, 15)));
    }

    [Fact]
    public async Task WithoutTimeToWait_NoLookupIsMade_AndThereIsNoResult()
    {
        WindowsDnsTestLookup lookup = new();

        Assert.Equal(DnsTestLookupOutcome.NoReply, (await lookup.LookUpQuad9TestTextAsync(TimeSpan.Zero)).Outcome);
        Assert.Empty(await lookup.LookUpNamesTheDnsServiceGivesItselfAsync(TimeSpan.Zero));
    }
}
