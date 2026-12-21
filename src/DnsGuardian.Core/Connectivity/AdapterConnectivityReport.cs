namespace DnsGuardian.Core.Connectivity;

/// <summary>Whether Windows reports Internet access for one connection.</summary>
public enum AdapterInternetAccess
{
    /// <summary>Windows gave no answer for this adapter. Nothing is assumed either way.</summary>
    NotReported = 0,

    /// <summary>Windows reports normal Internet access through this connection.</summary>
    InternetAccess = 1,

    /// <summary>Windows reports the connection without Internet access: none, or the local network only.</summary>
    NoInternetAccess = 2,

    /// <summary>Windows reports limited Internet access, as on a network that asks for sign-in first.</summary>
    LimitedInternetAccess = 3,
}

/// <summary>
/// What Windows' own connectivity report says about one adapter. Relayed, never tested
/// for (AGENTS.md, "Core rule").
/// </summary>
/// <param name="AdapterId">The adapter's interface GUID.</param>
/// <param name="ConnectivityLevel">The level Windows reports for the connection on that adapter.</param>
/// <param name="IsPreferredForInternet">
/// True for the adapter of the connection Windows currently uses for Internet traffic
/// when several could carry it. At most one adapter has it.
/// </param>
/// <param name="NetworkNameDigest">
/// A digest of the saved name of the network on that adapter (<see cref="Connectivity.NetworkNameDigest"/>),
/// or null when Windows gives none. Used only to tell Wi-Fi networks apart; the name
/// itself is never kept.
/// </param>
public sealed record AdapterConnectivityReport(
    Guid AdapterId,
    WindowsConnectivityLevel ConnectivityLevel,
    bool IsPreferredForInternet,
    string? NetworkNameDigest = null);
