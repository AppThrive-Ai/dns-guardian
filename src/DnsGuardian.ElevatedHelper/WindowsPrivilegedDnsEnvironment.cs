using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Windows.Connectivity;
using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.Security;

namespace DnsGuardian.ElevatedHelper;

/// <summary>
/// The real <see cref="IPrivilegedDnsEnvironment"/>: Windows' adapters and DNS settings, and
/// the snapshot file in the administrator-only folder.
/// </summary>
internal sealed class WindowsPrivilegedDnsEnvironment : IPrivilegedDnsEnvironment
{
    private readonly AdministratorOnlySnapshotFile snapshotFile = new();

    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public string AppVersion { get; } = typeof(WindowsPrivilegedDnsEnvironment).Assembly.GetName().Version?.ToString() ?? "unknown";

    /// <inheritdoc />
    public IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters() => NetworkAdapterDnsReader.ReadAllAdapters();

    /// <inheritdoc />
    public AdapterDnsSettings? TryReadSettings(Guid adapterId, bool includeNetworkProfile) => WindowsAdapterDnsSettingsAccess.TryRead(adapterId, includeNetworkProfile);

    /// <inheritdoc />
    public string? TryWriteSettings(Guid adapterId, AdapterDnsSettings settings) => WindowsAdapterDnsSettingsAccess.TryWrite(adapterId, settings);

    /// <inheritdoc />
    public string? TryReadConnectedNetworkDigest(Guid adapterId) => WindowsConnectedNetwork.TryReadDigest(adapterId);

    /// <inheritdoc />
    public string? TryFindSavedNetworkName(string networkNameDigest) => WindowsConnectedNetwork.TryFindSavedName(networkNameDigest);

    /// <inheritdoc />
    public DnsSettingsSnapshot? TryLoadSnapshot() => snapshotFile.TryLoad();

    /// <inheritdoc />
    public bool TrySaveSnapshot(DnsSettingsSnapshot snapshot) => snapshotFile.TrySave(snapshot);
}
