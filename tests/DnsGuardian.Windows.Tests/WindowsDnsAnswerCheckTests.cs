using DnsGuardian.Windows.DnsConfiguration;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The lookup itself needs a network and is not made in these tests. What is protected
/// here is which results count as "a DNS server answered".
/// </summary>
public sealed class WindowsDnsAnswerCheckTests
{
    [Theory]
    [InlineData(0u, "records were returned")]
    [InlineData(9003u, "a server said the name does not exist")]
    [InlineData(9501u, "a server said the name has no such record")]
    public void ResultsThatComeFromADnsServer_CountAsAnAnswer(uint dnsQueryResult, string meaning)
    {
        Assert.True(WindowsDnsAnswerCheck.IsAnAnswer(dnsQueryResult), meaning);
    }

    [Theory]
    [InlineData(1460u, "the lookup timed out")]
    [InlineData(9002u, "a server reported that it failed")]
    [InlineData(9005u, "a server refused the lookup")]
    [InlineData(9852u, "Windows has no DNS server to ask")]
    [InlineData(5u, "any other error")]
    public void EverythingElse_DoesNotCountAsAnAnswer(uint dnsQueryResult, string meaning)
    {
        Assert.False(WindowsDnsAnswerCheck.IsAnAnswer(dnsQueryResult), meaning);
    }

    [Fact]
    public async Task WithNoTimeLeft_NothingIsLookedUp_AndTheAnswerIsNo()
    {
        Assert.False(await new WindowsDnsAnswerCheck().DoesALookupGetAnAnswerAsync("dns.quad9.net", TimeSpan.Zero));
    }
}
