using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The card after a kept Use Quad9 says its result in plain words on Home
/// (DNG-3, plain words): no protocol name, three short sentences. The exact protocol
/// stays on Details, which these tests do not touch.
/// </summary>
public sealed class KeptChangeCardWordsTests
{
    private const string KeptMessage = "Internet access works. Your previous settings are saved. This Windows setting stays if DNS Guardian is closed or removed.";

    private static Quad9TestReport Report(Quad9TestOutcome outcome, string? extraSentence = null)
    {
        string sentence = Quad9ProtocolTest.DescribeOutcome(outcome, null);
        return new Quad9TestReport(outcome, extraSentence is null ? sentence : $"{sentence} {extraSentence}", []);
    }

    [Theory]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsOverHttps)]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsOverTls)]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsCrypt)]
    public void WhenQuad9ReceivedTheLookupEncrypted_TheCardSaysSoInPlainWords(Quad9TestOutcome outcome)
    {
        Assert.Equal(
            "Quad9 answered, encrypted, and Internet access works. Your previous settings are saved. This Windows setting stays if DNS Guardian is closed or removed.",
            DnsChangeResultDescriber.DescribeKeptChangeAfterQuad9Test(KeptMessage, Report(outcome)));
    }

    [Fact]
    public void WhenARouterEncryptedTheLookup_TheCardKeepsThatSentenceAtItsEnd()
    {
        string message = DnsChangeResultDescriber.DescribeKeptChangeAfterQuad9Test(
            KeptMessage,
            Report(Quad9TestOutcome.AnsweredOverDnsOverHttps, Quad9ProtocolTest.EncryptedOnTheWaySentence));

        Assert.Equal(
            "Quad9 answered, encrypted, and Internet access works. Your previous settings are saved. This Windows setting stays if DNS Guardian is closed or removed. It left this PC without DNS encryption, so a device on the way, usually your router, passed it on.",
            message);
        Assert.DoesNotContain("HTTPS", message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenQuad9ReceivedAPlainLookup_TheTestSentenceStandsAfterTheKeptWords()
    {
        Assert.Equal(
            $"{KeptMessage} Quad9 answered, and received the lookup as plain DNS, without DNS encryption.",
            DnsChangeResultDescriber.DescribeKeptChangeAfterQuad9Test(KeptMessage, Report(Quad9TestOutcome.AnsweredOverPlainDns)));
    }
}
