namespace DnsGuardian.Core.DnsConfiguration;

/// <summary>
/// For whom the DNS servers Windows uses on an adapter were set by hand: every network the
/// adapter connects to, or only the network it is connected to now.
/// </summary>
/// <remarks>
/// Windows keeps a Wi-Fi adapter's servers in two places: the adapter's own list, which
/// holds for every network and which Windows uses while it is set, and a list kept with the
/// connected network's profile. Which one is in use decides what changing it would affect.
/// </remarks>
public enum ManualSettingScope
{
    /// <summary>Nothing was set by hand: the network supplies the servers, or Windows did not say.</summary>
    NotSet = 0,

    /// <summary>The adapter's own list is set. It holds for every network the adapter connects to.</summary>
    AllNetworks = 1,

    /// <summary>Only the connected network's own list is set. Other networks use their own DNS.</summary>
    ConnectedNetworkOnly = 2,
}
