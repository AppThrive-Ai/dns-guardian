namespace DnsGuardian.Core.Connectivity;

/// <summary>
/// One observation of the connectivity state reported by Windows.
/// </summary>
/// <param name="ConnectivityLevel">The level Windows reported.</param>
/// <param name="ObservedAtUtc">When DNS Guardian read the value from Windows.</param>
public sealed record WindowsConnectivityState(
    WindowsConnectivityLevel ConnectivityLevel,
    DateTimeOffset ObservedAtUtc)
{
    /// <summary>
    /// True only when Windows reports normal Internet access. Constrained (captive portal)
    /// and local-only connectivity are deliberately not treated as Internet access.
    /// </summary>
    public bool HasNormalInternetAccess => ConnectivityLevel == WindowsConnectivityLevel.InternetAccess;
}
