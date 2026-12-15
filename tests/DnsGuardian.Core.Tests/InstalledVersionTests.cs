using DnsGuardian.Core.About;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The About card names the installed version with all four parts, as Windows shows
/// it under Installed apps, so a person can say exactly which build they have.
/// </summary>
public sealed class InstalledVersionTests
{
    [Fact]
    public void TheVersion_IsShownWithAllFourParts()
    {
        Assert.Equal("Version 0.1.1169.0", InstalledVersion.Describe(0, 1, 1169, 0));
    }

    [Fact]
    public void APartThatIsZero_IsStillShown()
    {
        Assert.Equal("Version 1.0.0.0", InstalledVersion.Describe(1, 0, 0, 0));
    }
}
