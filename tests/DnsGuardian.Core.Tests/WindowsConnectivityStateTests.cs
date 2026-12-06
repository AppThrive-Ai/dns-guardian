using DnsGuardian.Core.Connectivity;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class WindowsConnectivityStateTests
{
    [Fact]
    public void WindowsInternetAccess_IsNormalInternetAccess()
    {
        WindowsConnectivityState state = new(WindowsConnectivityLevel.InternetAccess, DateTimeOffset.UtcNow);

        Assert.True(state.HasNormalInternetAccess);
    }

    [Theory]
    [InlineData(WindowsConnectivityLevel.None)]
    [InlineData(WindowsConnectivityLevel.LocalAccess)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess)]
    public void WindowsCaptiveLocalOrNoConnectivity_IsNotNormalInternetAccess(WindowsConnectivityLevel connectivityLevel)
    {
        WindowsConnectivityState state = new(connectivityLevel, DateTimeOffset.UtcNow);

        Assert.False(state.HasNormalInternetAccess);
    }
}
