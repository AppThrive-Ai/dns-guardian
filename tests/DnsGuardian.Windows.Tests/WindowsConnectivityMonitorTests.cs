using DnsGuardian.Core.Connectivity;
using DnsGuardian.Windows.Connectivity;
using Windows.Networking.Connectivity;
using Xunit;

namespace DnsGuardian.Windows.Tests;

public sealed class WindowsConnectivityMonitorTests(ITestOutputHelper testOutput)
{
    [Fact]
    public void ReadingConnectivity_ReturnsTheStateWindowsReports()
    {
        using WindowsConnectivityMonitor monitor = new();

        WindowsConnectivityState state = monitor.ReadCurrentConnectivityState();

        testOutput.WriteLine($"Windows reports connectivity level: {state.ConnectivityLevel}");
        Assert.True(Enum.IsDefined(state.ConnectivityLevel));
    }

    [Theory]
    [InlineData(NetworkConnectivityLevel.None, WindowsConnectivityLevel.None)]
    [InlineData(NetworkConnectivityLevel.LocalAccess, WindowsConnectivityLevel.LocalAccess)]
    [InlineData(NetworkConnectivityLevel.ConstrainedInternetAccess, WindowsConnectivityLevel.ConstrainedInternetAccess)]
    [InlineData(NetworkConnectivityLevel.InternetAccess, WindowsConnectivityLevel.InternetAccess)]
    public void EachWindowsConnectivityLevel_IsPreservedExactly(NetworkConnectivityLevel windowsLevel, WindowsConnectivityLevel expectedLevel)
    {
        Assert.Equal(expectedLevel, WindowsConnectivityMonitor.ConvertConnectivityLevel(windowsLevel));
    }

    [Fact]
    public void ConnectivityLevelWindowsAddsInTheFuture_IsNeverTreatedAsInternetAccess()
    {
        const NetworkConnectivityLevel unrecognizedLevel = (NetworkConnectivityLevel)999;

        Assert.Equal(WindowsConnectivityLevel.None, WindowsConnectivityMonitor.ConvertConnectivityLevel(unrecognizedLevel));
    }
}
