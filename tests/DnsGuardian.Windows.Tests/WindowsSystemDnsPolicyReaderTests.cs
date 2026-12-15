using System.Net;
using DnsGuardian.Core.Observation;
using DnsGuardian.Windows.DnsConfiguration;
using Xunit;

namespace DnsGuardian.Windows.Tests;

public sealed class WindowsSystemDnsPolicyReaderTests(ITestOutputHelper testOutput)
{
    [Fact]
    public void AbsentPolicyValue_MeansNoPolicyIsConfigured()
    {
        Assert.Equal(DnsOverHttpsSystemPolicy.NotConfigured, WindowsSystemDnsPolicyReader.InterpretPolicyValue(null));
    }

    [Theory]
    [InlineData(1, DnsOverHttpsSystemPolicy.Prohibited)]
    [InlineData(2, DnsOverHttpsSystemPolicy.Allowed)]
    [InlineData(3, DnsOverHttpsSystemPolicy.Required)]
    public void DocumentedPolicyValues_AreInterpretedAsThePolicyDefinesThem(int storedValue, DnsOverHttpsSystemPolicy expectedPolicy)
    {
        Assert.Equal(expectedPolicy, WindowsSystemDnsPolicyReader.InterpretPolicyValue(storedValue));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(99)]
    [InlineData(-1)]
    public void UndocumentedNumbers_AreNotUnderstoodRatherThanGuessed(int storedValue)
    {
        Assert.Equal(DnsOverHttpsSystemPolicy.NotUnderstood, WindowsSystemDnsPolicyReader.InterpretPolicyValue(storedValue));
    }

    [Fact]
    public void ValuesOfAnotherRegistryType_AreNotUnderstoodEvenWhenTheyLookLikeADocumentedNumber()
    {
        // The policy is defined as a 32-bit number. A value someone stored as text, as a
        // 64-bit number, or as binary data is not that policy, and Windows' own reading of
        // it is unknown. Reporting "Allowed" for the text "2" would be a guess.
        Assert.Equal(DnsOverHttpsSystemPolicy.NotUnderstood, WindowsSystemDnsPolicyReader.InterpretPolicyValue("2"));
        Assert.Equal(DnsOverHttpsSystemPolicy.NotUnderstood, WindowsSystemDnsPolicyReader.InterpretPolicyValue("allow"));
        Assert.Equal(DnsOverHttpsSystemPolicy.NotUnderstood, WindowsSystemDnsPolicyReader.InterpretPolicyValue(string.Empty));
        Assert.Equal(DnsOverHttpsSystemPolicy.NotUnderstood, WindowsSystemDnsPolicyReader.InterpretPolicyValue(2L));
        Assert.Equal(DnsOverHttpsSystemPolicy.NotUnderstood, WindowsSystemDnsPolicyReader.InterpretPolicyValue(new byte[] { 2, 0, 0, 0 }));
    }

    [Fact]
    public void ReadingThePolicyOnThisComputer_SucceedsWithoutElevation()
    {
        // Reads the real registry of the machine the tests run on. Which value comes back
        // depends on that machine, so only "it is one of the defined values" is asserted.
        DnsOverHttpsSystemPolicy systemPolicy = new WindowsSystemDnsPolicyReader().ReadDnsOverHttpsSystemPolicy();

        testOutput.WriteLine($"DNS over HTTPS system policy on this computer: {systemPolicy}");

        Assert.True(Enum.IsDefined(systemPolicy), $"'{systemPolicy}' is not a defined policy value.");
    }

    // ---- Name-resolution rules (request 10, part A) ------------------------------------

    private static readonly Guid TunnelAdapterId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly string[] TwoRuleNames = [".ts.net", ".100.100.in-addr.arpa"];

    [Fact]
    public void ARule_IsReadWithItsNamesItsServersAndTheAdapterThatReachesThem()
    {
        NameResolutionRule? rule = WindowsSystemDnsPolicyReader.InterpretRule(
            TwoRuleNames,
            "100.100.100.100;fd7a:115c:a1e0::53",
            address => address.Equals(IPAddress.Parse("100.100.100.100")) ? TunnelAdapterId : null);

        Assert.NotNull(rule);
        Assert.Equal([".ts.net", ".100.100.in-addr.arpa"], rule.Names);
        Assert.Equal([IPAddress.Parse("100.100.100.100"), IPAddress.Parse("fd7a:115c:a1e0::53")], rule.DnsServers);
        Assert.Equal(TunnelAdapterId, rule.AdapterIdThatReachesItsServers);
        Assert.False(rule.AppliesToEveryName);
    }

    [Fact]
    public void ARuleForEveryName_IsRecognized_AlsoWhenItsNameIsStoredAsOneString()
    {
        NameResolutionRule? rule = WindowsSystemDnsPolicyReader.InterpretRule(".", "10.8.0.1", _ => null);

        Assert.NotNull(rule);
        Assert.True(rule.AppliesToEveryName);
        Assert.Null(rule.AdapterIdThatReachesItsServers);
    }

    [Theory]
    [InlineData(null, "10.8.0.1")]
    [InlineData(".example.net", null)]
    [InlineData(".example.net", "")]
    [InlineData(".example.net", "not an address")]
    [InlineData(".example.net", 7)]
    public void ARuleWithoutNamesOrWithoutAnAddressThatParses_IsLeftOut_NotGuessed(object? namesValue, object? dnsServersValue)
    {
        Assert.Null(WindowsSystemDnsPolicyReader.InterpretRule(namesValue, dnsServersValue, _ => TunnelAdapterId));
    }

    [Fact]
    public void ReadingTheRulesOfThisPc_Answers_AndEveryRuleReturnedNamesServers()
    {
        IReadOnlyList<NameResolutionRule> rules = new WindowsSystemDnsPolicyReader().ReadNameResolutionRules();

        // Counts only: the names are this PC's settings and stay out of the test log.
        testOutput.WriteLine($"rules={rules.Count} names={rules.Sum(rule => rule.Names.Count)} tiedToAnAdapter={rules.Count(rule => rule.AdapterIdThatReachesItsServers is not null)}");
        Assert.All(rules, rule =>
        {
            Assert.NotEmpty(rule.Names);
            Assert.NotEmpty(rule.DnsServers);
        });
    }
}
