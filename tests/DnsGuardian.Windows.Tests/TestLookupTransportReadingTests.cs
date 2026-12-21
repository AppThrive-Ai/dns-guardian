using DnsGuardian.Core.Quad9Test;
using DnsGuardian.Windows.DnsConfiguration;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The reply bytes below were read from Windows' DnsQueryRaw for Quad9's test name on a
/// disposable Windows 11 machine (build 26300), by the measurement script kept with the
/// task's evidence. The words expected are typed here, not computed by the code under test.
/// Source: the approved plan's check "read how the test lookup left" (DNG-117).
/// </summary>
public sealed class TestLookupTransportReadingTests
{
    // Quad9 at 9.9.9.11 with DDR off and a plain request: Windows said protocol 1 (UDP).
    private const string PlainReplyHex =
        "527D818000010001000000000570726F746F026F6E057175616439036E65740000100001C00C001000010000003C000908646F35332D756470";

    // Quad9 at 9.9.9.9, which Windows upgrades by itself: protocol 3 (DNS over HTTPS).
    private const string EncryptedReplyHex =
        "EE70818000010001000000010570726F746F026F6E057175616439036E65740000100001C00C001000010000003C000403646F6800002904D0000000000000";

    [Fact]
    public void ARealPlainReply_IsReadAsTheTextOnTheRecord()
    {
        DnsTestLookupResult result = DnsWireMessageReader.ReadTextReply(Convert.FromHexString(PlainReplyHex));

        Assert.Equal(DnsTestLookupOutcome.Answered, result.Outcome);
        Assert.Equal("do53-udp", Assert.Single(Assert.Single(result.Records)));
    }

    [Fact]
    public void ARealReplyWithAnExtraSection_IsReadAsTheTextOnTheRecord()
    {
        DnsTestLookupResult result = DnsWireMessageReader.ReadTextReply(Convert.FromHexString(EncryptedReplyHex));

        Assert.Equal(DnsTestLookupOutcome.Answered, result.Outcome);
        Assert.Equal("doh", Assert.Single(Assert.Single(result.Records)));
    }

    [Fact]
    public void AReplyCutShort_IsNoReply()
    {
        byte[] cutShort = Convert.FromHexString(PlainReplyHex)[..40];

        Assert.Equal(DnsTestLookupOutcome.NoReply, DnsWireMessageReader.ReadTextReply(cutShort).Outcome);
    }

    [Fact]
    public void ANameError_IsNameDoesNotExist()
    {
        byte[] nameError = Convert.FromHexString(PlainReplyHex);
        nameError[3] = 0x83;

        Assert.Equal(DnsTestLookupOutcome.NameDoesNotExist, DnsWireMessageReader.ReadTextReply(nameError).Outcome);
    }

    [Theory]
    [InlineData(1u, LookupTransport.PlainUdp)]
    [InlineData(2u, LookupTransport.PlainTcp)]
    [InlineData(3u, LookupTransport.DnsOverHttps)]
    [InlineData(4u, LookupTransport.DnsOverTls)]
    [InlineData(0u, LookupTransport.NotReported)]
    [InlineData(5u, LookupTransport.NotReported)] // an answer made inside Windows: no lookup left the PC
    [InlineData(99u, LookupTransport.NotReported)]
    public void TheProtocolWindowsReports_IsMappedToTheTransport(uint protocol, LookupTransport expected)
    {
        Assert.Equal(expected, RawDnsTextLookup.ReadTransport(protocol));
    }
}
