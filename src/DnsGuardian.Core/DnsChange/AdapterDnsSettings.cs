using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// The DNS settings a person can set on one network adapter: the manually entered servers
/// for IPv4 and IPv6, and the DNS-over-HTTPS setting of each.
/// </summary>
/// <remarks>
/// <para>
/// This is both what DNS Guardian writes to an adapter and what it captures before a change
/// so the change can be undone. An empty server list means the adapter takes its DNS servers
/// from the network for that address family.
/// </para>
/// <para>
/// Windows holds a second list for a Wi-Fi adapter: the one of the network it is connected
/// to, kept with that network's profile. The adapter's own list is for every network and,
/// while it is set, Windows uses it instead. <see cref="NetworkProfile"/> is that second
/// list. It is null for an adapter whose network setting DNS Guardian does not manage
/// (wired connections), which means "not read, not written".
/// </para>
/// </remarks>
/// <param name="Ipv4Servers">The manually entered IPv4 DNS servers, in order. Empty means automatic.</param>
/// <param name="Ipv6Servers">The manually entered IPv6 DNS servers, in order. Empty means automatic.</param>
/// <param name="DnsOverHttpsServerSettings">The DNS-over-HTTPS setting of each server that has one.</param>
/// <param name="DesignatedResolverDiscovery">
/// The adapter's DDR setting. Null when Windows reports none, which is the case on a Windows
/// version without DDR: nothing is then written or restored for it.
/// </param>
public sealed record AdapterDnsSettings(
    IReadOnlyList<IPAddress> Ipv4Servers,
    IReadOnlyList<IPAddress> Ipv6Servers,
    IReadOnlyList<DnsOverHttpsServerSetting> DnsOverHttpsServerSettings,
    DesignatedResolverDiscoverySetting? DesignatedResolverDiscovery = null)
{
    /// <summary>The most servers accepted for one address family. Windows Settings offers two.</summary>
    public const int MaximumServersPerAddressFamily = 8;

    /// <summary>The longest DNS-over-HTTPS address accepted.</summary>
    public const int MaximumTemplateLength = 512;

    /// <summary>The adapter takes its DNS servers from the network, for IPv4 and IPv6.</summary>
    public static AdapterDnsSettings Automatic { get; } = new([], [], []);

    /// <summary>
    /// The adapter takes its DNS servers from the network and Windows is set to discover an
    /// encrypted service for them (DDR), with no fallback to unencrypted DNS. This is what
    /// "Use Windows Defaults" sets. It is never combined with servers DNS Guardian chose.
    /// </summary>
    public static AdapterDnsSettings AutomaticWithDesignatedResolverDiscovery { get; } =
        new([], [], [], DesignatedResolverDiscoverySetting.OnWithoutFallback);

    /// <summary>
    /// The settings that put a profile into effect: its servers, each reached through the
    /// profile's DNS-over-HTTPS address. Falling back to unencrypted DNS is allowed only when
    /// the profile says encryption is merely preferred.
    /// </summary>
    public static AdapterDnsSettings ForProfile(DnsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        bool allowsFallbackToPlaintext = profile.EncryptionBehavior == ProfileEncryptionBehavior.EncryptionPreferred;
        List<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings = profile.AllResolvers
            .Select(serverAddress => new DnsOverHttpsServerSetting(
                serverAddress,
                profile.DnsOverHttpsTemplate,
                UsesWindowsKnownServerTemplate: false,
                allowsFallbackToPlaintext))
            .ToList();

        return new AdapterDnsSettings(profile.Ipv4Resolvers, profile.Ipv6Resolvers, dnsOverHttpsServerSettings);
    }

    /// <summary>The servers of one address family.</summary>
    public IReadOnlyList<IPAddress> GetServers(AddressFamily addressFamily)
    {
        return addressFamily == AddressFamily.InterNetworkV6 ? Ipv6Servers : Ipv4Servers;
    }

    /// <summary>
    /// True when both describe the same configuration: the same servers in the same order,
    /// the same DNS-over-HTTPS setting for each server, and the same DDR setting (both
    /// without one counts as the same).
    /// </summary>
    public bool HasSameSettingsAs(AdapterDnsSettings? other)
    {
        if (other is null)
        {
            return false;
        }

        bool haveSameNetworkPart = NetworkProfile is null
            ? other.NetworkProfile is null
            : NetworkProfile.HasSameSettingsAs(other.NetworkProfile);

        return Ipv4Servers.SequenceEqual(other.Ipv4Servers)
            && Ipv6Servers.SequenceEqual(other.Ipv6Servers)
            && HasSameDnsOverHttpsSettingsAs(other)
            && Equals(DesignatedResolverDiscovery, other.DesignatedResolverDiscovery);
    }

    /// <summary>
    /// Returns null when the settings are well formed and may be written to an adapter,
    /// otherwise what is wrong with them.
    /// </summary>
    /// <remarks>
    /// SECURITY: the elevated helper calls this before every write, including when the
    /// settings come from its own snapshot file, so that a malformed value never reaches
    /// Windows.
    /// </remarks>
    public string? FindProblem()
    {
        if (NetworkProfile is not null)
        {
            if (NetworkProfile.NetworkProfile is not null)
            {
                return "The settings of a network have a network part of their own.";
            }

            string? networkProblem = NetworkProfile.FindProblem();
            if (networkProblem is not null)
            {
                return networkProblem;
            }
        }

        string? serverProblem =
            FindServerListProblem(Ipv4Servers, AddressFamily.InterNetwork)
            ?? FindServerListProblem(Ipv6Servers, AddressFamily.InterNetworkV6);
        if (serverProblem is not null)
        {
            return serverProblem;
        }

        if (DesignatedResolverDiscovery is { HasUnrecognizedFlags: true })
        {
            return "The DDR setting has a flag DNS Guardian does not know.";
        }

        HashSet<IPAddress> serversWithSetting = [];
        foreach (DnsOverHttpsServerSetting setting in DnsOverHttpsServerSettings)
        {
            if (setting is null || setting.ServerAddress is null)
            {
                return "A DNS-over-HTTPS setting is missing its server.";
            }

            if (!Ipv4Servers.Contains(setting.ServerAddress) && !Ipv6Servers.Contains(setting.ServerAddress))
            {
                return "A DNS-over-HTTPS setting refers to a server that is not in the list.";
            }

            if (!serversWithSetting.Add(setting.ServerAddress))
            {
                return "A server has more than one DNS-over-HTTPS setting.";
            }

            string? templateProblem = FindTemplateProblem(setting);
            if (templateProblem is not null)
            {
                return templateProblem;
            }
        }

        return null;
    }

    private bool HasSameDnsOverHttpsSettingsAs(AdapterDnsSettings other)
    {
        if (DnsOverHttpsServerSettings.Count != other.DnsOverHttpsServerSettings.Count)
        {
            return false;
        }

        foreach (DnsOverHttpsServerSetting setting in DnsOverHttpsServerSettings)
        {
            DnsOverHttpsServerSetting? otherSetting = other.DnsOverHttpsServerSettings
                .FirstOrDefault(candidate => candidate.ServerAddress.Equals(setting.ServerAddress));

            if (otherSetting is null
                || otherSetting.UsesWindowsKnownServerTemplate != setting.UsesWindowsKnownServerTemplate
                || otherSetting.AllowsFallbackToPlaintext != setting.AllowsFallbackToPlaintext)
            {
                return false;
            }

            // With Windows' own known-server list in use there is no address of ours to
            // compare. Otherwise the address must match; host names are not case-sensitive.
            if (!setting.UsesWindowsKnownServerTemplate
                && !string.Equals(setting.DnsOverHttpsTemplate, otherSetting.DnsOverHttpsTemplate, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static string? FindServerListProblem(IReadOnlyList<IPAddress> servers, AddressFamily expectedAddressFamily)
    {
        if (servers.Count > MaximumServersPerAddressFamily)
        {
            return "There are too many DNS servers.";
        }

        if (servers.Any(server => server is null || server.AddressFamily != expectedAddressFamily))
        {
            return "A DNS server address is of the wrong kind.";
        }

        if (servers.Distinct().Count() != servers.Count)
        {
            return "A DNS server is listed twice.";
        }

        return null;
    }

    private static string? FindTemplateProblem(DnsOverHttpsServerSetting setting)
    {
        if (setting.UsesWindowsKnownServerTemplate)
        {
            // Windows requires that no address is given when its own list is used.
            return setting.DnsOverHttpsTemplate is null
                ? null
                : "A DNS-over-HTTPS setting names an address although it uses Windows' own list.";
        }

        string? template = setting.DnsOverHttpsTemplate;
        if (string.IsNullOrEmpty(template) || template.Length > MaximumTemplateLength)
        {
            return "A DNS-over-HTTPS address is missing or too long.";
        }

        // Printable ASCII only: no spaces, control characters, or lookalike letters.
        if (template.Any(character => character <= ' ' || character > '~'))
        {
            return "A DNS-over-HTTPS address contains characters that are not allowed.";
        }

        if (!Uri.TryCreate(template, UriKind.Absolute, out Uri? templateUri) || templateUri.Scheme != Uri.UriSchemeHttps)
        {
            return "A DNS-over-HTTPS address is not an https address.";
        }

        return null;
    }
}
