using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The status shows who answers lookups when DNS is not secured. The text must stand on its
/// own there, and must never name a provider that the settings do not show: behind a
/// router the provider is unknown, and the text says "usually your router" instead.
/// </summary>
public sealed class WhoAnswersStatusTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 6, 18, 0, 0, TimeSpan.Zero);

    private static string ExplainWhoAnswersFor(params string[] ipv4DnsServers)
    {
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: ipv4DnsServers.Select(IPAddress.Parse).ToList());
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            [new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))],
            DnsOverHttpsSystemPolicy.NotConfigured);

        return DnsExplainer.ExplainWhoAnswers(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn));
    }

    [Fact]
    public void RouterAddress_IsDescribedAsTheLocalNetwork_AndNoProviderIsNamed()
    {
        string text = ExplainWhoAnswersFor("192.168.1.1");

        Assert.StartsWith("Your DNS settings point to 192.168.1.1 on your local network. That is usually your router", text, StringComparison.Ordinal);
        Assert.All(DnsProvider.BuiltIn, provider => Assert.DoesNotContain(provider.ProviderName, text, StringComparison.Ordinal));
    }

    [Fact]
    public void RecognizedProviderWithoutEncryption_IsNamed()
    {
        Assert.Equal("Your DNS settings point to Google Public DNS.", ExplainWhoAnswersFor("8.8.8.8"));
    }

    [Fact]
    public void OtherPublicAddress_IsSaidToBeUnrecognized_NotUnsafe()
    {
        string text = ExplainWhoAnswersFor("208.67.222.222");

        Assert.StartsWith("Your DNS settings point to 208.67.222.222, which DNS Guardian does not recognize. That does not mean it is unsafe", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RecognizedProviderAndRouterTogether_ReadAsOneText()
    {
        string text = ExplainWhoAnswersFor("8.8.8.8", "192.168.1.1");

        Assert.StartsWith("Your DNS settings point to Google Public DNS. They also point to 192.168.1.1 on your local network.", text, StringComparison.Ordinal);
    }
}
