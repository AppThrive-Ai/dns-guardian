namespace DnsGuardian.Core.Connectivity;

/// <summary>
/// The connectivity level reported by Windows for the machine's Internet connection.
/// </summary>
/// <remarks>
/// These values mirror the Windows <c>NetworkConnectivityLevel</c> enumeration one to one.
/// DNS Guardian never computes this value itself: Windows is the only authority on
/// connectivity (PRD section 5). Only <see cref="InternetAccess"/> counts as normal
/// Internet access; every other level is presented to the user as "No Internet".
/// </remarks>
public enum WindowsConnectivityLevel
{
    /// <summary>Windows reports no connectivity.</summary>
    None = 0,

    /// <summary>Windows reports access to the local network only.</summary>
    LocalAccess = 1,

    /// <summary>
    /// Windows reports limited Internet access. This is the level Windows reports while a
    /// captive portal (hotel, airport, guest Wi-Fi sign-in) has not been completed.
    /// </summary>
    ConstrainedInternetAccess = 2,

    /// <summary>Windows reports normal Internet access.</summary>
    InternetAccess = 3,
}
