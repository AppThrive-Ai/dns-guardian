using DnsGuardian.Core.About;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Technical details names the components the app runs on, each with the version in
/// use, and says so plainly when a version could not be read.
/// </summary>
public sealed class ComponentsInUseTests
{
    [Fact]
    public void TheComponents_AreNamedInOrder_EachWithItsVersion()
    {
        ComponentInUse[] components =
        [
            new(".NET", "11.0.0"),
            new("Windows App SDK", "2.7.0"),
            new("Windows Community Toolkit", "8.3.261208"),
        ];

        Assert.Equal(
            "Components in use: .NET 11.0.0, Windows App SDK 2.7.0, Windows Community Toolkit 8.3.261208.",
            ComponentsInUse.Describe(components));
    }

    [Fact]
    public void TheRevisionOfTheSourceAfterAPlusSign_IsLeftOut()
    {
        ComponentInUse[] components = [new("Windows Community Toolkit", "8.3.261208+0a1b2c3d4e")];

        Assert.Equal("Components in use: Windows Community Toolkit 8.3.261208.", ComponentsInUse.Describe(components));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void AVersionThatCouldNotBeRead_IsSaidNotToBeReported_AndNeverGuessed(string? version)
    {
        ComponentInUse[] components = [new(".NET", "11.0.0"), new("Windows App SDK", version)];

        Assert.Equal(
            "Components in use: .NET 11.0.0, Windows App SDK (version not reported).",
            ComponentsInUse.Describe(components));
    }
}
