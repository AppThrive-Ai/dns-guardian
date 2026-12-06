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
}
