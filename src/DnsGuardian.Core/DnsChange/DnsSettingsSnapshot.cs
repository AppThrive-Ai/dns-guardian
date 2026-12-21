using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// The DNS settings one adapter had immediately before DNS Guardian changed them
/// (PRD section 20).
/// </summary>
/// <param name="AdapterId">The adapter's interface GUID: its stable identity.</param>
/// <param name="AdapterDisplayName">The connection name at the time, for display only.</param>
/// <param name="AdapterDescription">The hardware description at the time, for display only.</param>
/// <param name="SettingsBeforeChange">What the adapter was set to.</param>
/// <param name="CapturedAtUtc">When the settings were captured.</param>
/// <param name="CapturedByAppVersion">The DNS Guardian version that captured them.</param>
public sealed record AdapterDnsSnapshot(
    Guid AdapterId,
    string AdapterDisplayName,
    string AdapterDescription,
    AdapterDnsSettings SettingsBeforeChange,
    DateTimeOffset CapturedAtUtc,
    string CapturedByAppVersion)
{
    /// <summary>
    /// A digest (<see cref="Connectivity.NetworkNameDigest"/>) of the Wi-Fi network that was
    /// connected when the network part of <see cref="SettingsBeforeChange"/> was read, or null
    /// for a wired adapter and when Windows gave no name. The network part is put back only
    /// while that network is connected: written to another one it would overwrite that
    /// network's own setting, of which no copy is kept. Never the name itself.
    /// </summary>
    public string? NetworkNameDigest { get; init; }
}

/// <summary>
/// The "previous settings" DNS Guardian can put back: for each adapter it changed, what the
/// adapter was set to before the most recent change.
/// </summary>
/// <remarks>
/// Holds configuration only: adapter names, server addresses, and DNS-over-HTTPS addresses.
/// Never DNS lookups or websites visited (PRD section 23).
/// </remarks>
/// <param name="Adapters">One entry per adapter, at most <see cref="MaximumAdapterCount"/>.</param>
public sealed record DnsSettingsSnapshot(IReadOnlyList<AdapterDnsSnapshot> Adapters)
{
    /// <summary>The most adapters kept. A PC has one or two Wi-Fi or Ethernet adapters.</summary>
    public const int MaximumAdapterCount = 16;

    /// <summary>Nothing to put back.</summary>
    public static DnsSettingsSnapshot Empty { get; } = new([]);

    /// <summary>
    /// Returns a snapshot in which the given entries replace any existing entry for the same
    /// adapter. Entries for other adapters are kept. When the limit is exceeded the oldest
    /// of those other entries are dropped; the given entries never are.
    /// </summary>
    public DnsSettingsSnapshot WithReplaced(IReadOnlyList<AdapterDnsSnapshot> newerEntries)
    {
        ArgumentNullException.ThrowIfNull(newerEntries);

        HashSet<Guid> replacedAdapterIds = newerEntries.Select(entry => entry.AdapterId).ToHashSet();

        // The given entries are always kept, whatever their timestamps say: they are the
        // rollback state of the change about to be made. Only older entries of other
        // adapters give way when the limit is reached.
        List<AdapterDnsSnapshot> mergedEntries = newerEntries
            .Concat(Adapters
                .Where(entry => !replacedAdapterIds.Contains(entry.AdapterId))
                .OrderByDescending(entry => entry.CapturedAtUtc))
            .Take(MaximumAdapterCount)
            .ToList();

        return new DnsSettingsSnapshot(mergedEntries);
    }

    /// <summary>Returns a snapshot without the entries of the given adapters.</summary>
    public DnsSettingsSnapshot Without(IReadOnlyCollection<Guid> adapterIds)
    {
        ArgumentNullException.ThrowIfNull(adapterIds);
        return new DnsSettingsSnapshot(Adapters.Where(entry => !adapterIds.Contains(entry.AdapterId)).ToList());
    }
}

/// <summary>
/// Turns a <see cref="DnsSettingsSnapshot"/> into the bytes kept on disk and back.
/// </summary>
/// <remarks>
/// SECURITY: the elevated helper restores DNS settings from these bytes. Reading is strict:
/// unknown or missing members, a wrong format version, too many entries, or any entry whose
/// settings fail <see cref="AdapterDnsSettings.FindProblem"/> make the whole file unusable.
/// A file that cannot be trusted completely is not used at all.
/// </remarks>
public static class DnsSettingsSnapshotSerializer
{
    /// <summary>The largest snapshot accepted. A real one is a few hundred bytes per adapter.</summary>
    public const int MaximumSizeInBytes = 64 * 1024;

    // Format 1 holds only the adapter's own settings. Format 2 adds the setting Windows keeps
    // for the connected Wi-Fi network. A file is written as format 1 when no entry has a
    // network part, so a PC without a per-network change keeps a file an earlier build reads.
    private const int FormatWithoutNetworkPart = 1;
    private const int FormatWithNetworkPart = 2;
    private const int MaximumTextLength = 256;

    /// <summary>Writes a snapshot as UTF-8 JSON.</summary>
    public static byte[] Serialize(DnsSettingsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        bool hasNetworkPart = snapshot.Adapters.Any(adapter => adapter.SettingsBeforeChange.NetworkProfile is not null);
        StoredSnapshotFile storedFile = new(
            hasNetworkPart ? FormatWithNetworkPart : FormatWithoutNetworkPart,
            snapshot.Adapters.Select(ToStoredAdapter).ToList());

        return JsonSerializer.SerializeToUtf8Bytes(storedFile, DnsSettingsSnapshotJsonContext.Default.StoredSnapshotFile);
    }

    /// <summary>Reads a snapshot. Returns null when the bytes are not a snapshot that can be trusted completely.</summary>
    public static DnsSettingsSnapshot? TryDeserialize(ReadOnlySpan<byte> snapshotBytes)
    {
        if (snapshotBytes.IsEmpty || snapshotBytes.Length > MaximumSizeInBytes)
        {
            return null;
        }

        StoredSnapshotFile? storedFile;
        try
        {
            storedFile = JsonSerializer.Deserialize(snapshotBytes, DnsSettingsSnapshotJsonContext.Default.StoredSnapshotFile);
        }
        catch (JsonException)
        {
            return null;
        }

        if (storedFile is null
            || (storedFile.FormatVersion != FormatWithoutNetworkPart && storedFile.FormatVersion != FormatWithNetworkPart)
            || storedFile.Adapters is null
            || storedFile.Adapters.Count > DnsSettingsSnapshot.MaximumAdapterCount)
        {
            return null;
        }

        List<AdapterDnsSnapshot> adapters = [];
        foreach (StoredAdapterSnapshot? storedAdapter in storedFile.Adapters)
        {
            AdapterDnsSnapshot? adapter = TryReadAdapter(storedAdapter, storedFile.FormatVersion);
            if (adapter is null || adapters.Any(existing => existing.AdapterId == adapter.AdapterId))
            {
                return null;
            }

            adapters.Add(adapter);
        }

        return new DnsSettingsSnapshot(adapters);
    }

    private static StoredAdapterSnapshot ToStoredAdapter(AdapterDnsSnapshot adapter)
    {
        return new StoredAdapterSnapshot(
            adapter.AdapterId,
            Truncate(adapter.AdapterDisplayName),
            Truncate(adapter.AdapterDescription),
            adapter.SettingsBeforeChange.Ipv4Servers.Select(server => server.ToString()).ToList(),
            adapter.SettingsBeforeChange.Ipv6Servers.Select(server => server.ToString()).ToList(),
            ToStoredDnsOverHttpsSettings(adapter.SettingsBeforeChange),
            adapter.CapturedAtUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            Truncate(adapter.CapturedByAppVersion))
        {
            NetworkNameDigest = adapter.SettingsBeforeChange.NetworkProfile is null ? null : adapter.NetworkNameDigest,
            NetworkProfile = adapter.SettingsBeforeChange.NetworkProfile is { } network
                ? new StoredNetworkPart(
                    network.Ipv4Servers.Select(server => server.ToString()).ToList(),
                    network.Ipv6Servers.Select(server => server.ToString()).ToList(),
                    ToStoredDnsOverHttpsSettings(network))
                : null,
        };
    }

    private static List<StoredDnsOverHttpsSetting> ToStoredDnsOverHttpsSettings(AdapterDnsSettings settings)
    {
        return settings.DnsOverHttpsServerSettings
            .Select(setting => new StoredDnsOverHttpsSetting(
                setting.ServerAddress.ToString(),
                setting.DnsOverHttpsTemplate,
                setting.UsesWindowsKnownServerTemplate,
                setting.AllowsFallbackToPlaintext))
            .ToList();
    }

    private static AdapterDnsSnapshot? TryReadAdapter(StoredAdapterSnapshot? storedAdapter, int formatVersion)
    {
        if (storedAdapter is null
            || storedAdapter.AdapterId == Guid.Empty
            || storedAdapter.AdapterDisplayName is null || storedAdapter.AdapterDisplayName.Length > MaximumTextLength
            || storedAdapter.AdapterDescription is null || storedAdapter.AdapterDescription.Length > MaximumTextLength
            || storedAdapter.CapturedByAppVersion is null || storedAdapter.CapturedByAppVersion.Length > MaximumTextLength
            || storedAdapter.Ipv4Servers is null
            || storedAdapter.Ipv6Servers is null
            || storedAdapter.DnsOverHttpsServerSettings is null)
        {
            return null;
        }

        if (!DateTimeOffset.TryParseExact(
                storedAdapter.CapturedAtUtc,
                "O",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out DateTimeOffset capturedAtUtc))
        {
            return null;
        }

        AdapterDnsSettings? settings = TryReadSettings(
            storedAdapter.Ipv4Servers,
            storedAdapter.Ipv6Servers,
            storedAdapter.DnsOverHttpsServerSettings);
        if (settings is null)
        {
            return null;
        }

        if (storedAdapter.NetworkProfile is not null)
        {
            // A network part in a format 1 file cannot have been written by any build.
            if (formatVersion < FormatWithNetworkPart)
            {
                return null;
            }

            AdapterDnsSettings? networkSettings = TryReadSettings(
                storedAdapter.NetworkProfile.Ipv4Servers,
                storedAdapter.NetworkProfile.Ipv6Servers,
                storedAdapter.NetworkProfile.DnsOverHttpsServerSettings);
            if (networkSettings is null)
            {
                return null;
            }

            settings = settings with { NetworkProfile = networkSettings };
            if (settings.FindProblem() is not null)
            {
                return null;
            }
        }

        // A digest says which network the network part belongs to, so it exists only with one.
        if (storedAdapter.NetworkNameDigest is not null
            && (storedAdapter.NetworkProfile is null || !Connectivity.NetworkNameDigest.IsDigest(storedAdapter.NetworkNameDigest)))
        {
            return null;
        }

        return new AdapterDnsSnapshot(
            storedAdapter.AdapterId,
            storedAdapter.AdapterDisplayName,
            storedAdapter.AdapterDescription,
            settings,
            capturedAtUtc,
            storedAdapter.CapturedByAppVersion)
        {
            NetworkNameDigest = storedAdapter.NetworkNameDigest,
        };
    }

    private static AdapterDnsSettings? TryReadSettings(
        List<string>? ipv4ServerTexts,
        List<string>? ipv6ServerTexts,
        List<StoredDnsOverHttpsSetting>? storedDnsOverHttpsSettings)
    {
        if (ipv4ServerTexts is null || ipv6ServerTexts is null || storedDnsOverHttpsSettings is null)
        {
            return null;
        }

        List<IPAddress>? ipv4Servers = TryParseAddresses(ipv4ServerTexts);
        List<IPAddress>? ipv6Servers = TryParseAddresses(ipv6ServerTexts);
        if (ipv4Servers is null || ipv6Servers is null)
        {
            return null;
        }

        List<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings = [];
        foreach (StoredDnsOverHttpsSetting? storedSetting in storedDnsOverHttpsSettings)
        {
            if (storedSetting is null || !TryParseAddress(storedSetting.ServerAddress, out IPAddress? serverAddress))
            {
                return null;
            }

            dnsOverHttpsServerSettings.Add(new DnsOverHttpsServerSetting(
                serverAddress,
                storedSetting.DnsOverHttpsTemplate,
                storedSetting.UsesWindowsKnownServerTemplate,
                storedSetting.AllowsFallbackToPlaintext));
        }

        AdapterDnsSettings settings = new(ipv4Servers, ipv6Servers, dnsOverHttpsServerSettings);
        return settings.FindProblem() is null ? settings : null;
    }

    private static List<IPAddress>? TryParseAddresses(List<string> addressTexts)
    {
        List<IPAddress> addresses = [];
        foreach (string? addressText in addressTexts)
        {
            if (!TryParseAddress(addressText, out IPAddress? address))
            {
                return null;
            }

            addresses.Add(address);
        }

        return addresses;
    }

    /// <summary>
    /// Accepts only an address in the exact form DNS Guardian writes, so that text such as
    /// "9.9.9.9 extra" or a short form such as "9.9" can never become a server address.
    /// </summary>
    private static bool TryParseAddress(string? addressText, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPAddress? address)
    {
        address = null;
        if (addressText is null || addressText.Length > 64 || !IPAddress.TryParse(addressText, out IPAddress? parsedAddress))
        {
            return false;
        }

        if (!string.Equals(parsedAddress.ToString(), addressText, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        address = parsedAddress;
        return true;
    }

    private static string Truncate(string text)
    {
        return text.Length <= MaximumTextLength ? text : text[..MaximumTextLength];
    }
}

/// <summary>The on-disk form of a snapshot.</summary>
internal sealed record StoredSnapshotFile(int FormatVersion, List<StoredAdapterSnapshot> Adapters);

/// <summary>The on-disk form of one adapter's entry.</summary>
internal sealed record StoredAdapterSnapshot(
    Guid AdapterId,
    string AdapterDisplayName,
    string AdapterDescription,
    List<string> Ipv4Servers,
    List<string> Ipv6Servers,
    List<StoredDnsOverHttpsSetting> DnsOverHttpsServerSettings,
    string CapturedAtUtc,
    string CapturedByAppVersion)
{
    /// <summary>The connected network's own setting; absent for a wired adapter and in format 1.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StoredNetworkPart? NetworkProfile { get; init; }

    /// <summary>Digest of the network that part belongs to; absent when none was known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NetworkNameDigest { get; init; }
}

/// <summary>The on-disk form of the setting Windows keeps for the connected Wi-Fi network.</summary>
internal sealed record StoredNetworkPart(
    List<string> Ipv4Servers,
    List<string> Ipv6Servers,
    List<StoredDnsOverHttpsSetting> DnsOverHttpsServerSettings);

/// <summary>The on-disk form of one DNS-over-HTTPS setting.</summary>
internal sealed record StoredDnsOverHttpsSetting(
    string ServerAddress,
    string? DnsOverHttpsTemplate,
    bool UsesWindowsKnownServerTemplate,
    bool AllowsFallbackToPlaintext);

/// <summary>Source-generated JSON metadata for the snapshot file: no reflection, strict reading.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(StoredSnapshotFile))]
internal sealed partial class DnsSettingsSnapshotJsonContext : JsonSerializerContext
{
}
