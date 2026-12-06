using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Profiles;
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
    private readonly AdministratorOnlyApprovedProviderFile confirmedProviderFile = new();

    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public string AppVersion { get; } = typeof(WindowsPrivilegedDnsEnvironment).Assembly.GetName().Version?.ToString() ?? "unknown";

    /// <inheritdoc />
    public IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters() => NetworkAdapterDnsReader.ReadAllAdapters();

    /// <inheritdoc />
    public AdapterDnsSettings? TryReadSettings(Guid adapterId) => WindowsAdapterDnsSettingsAccess.TryRead(adapterId);

    /// <inheritdoc />
    public string? TryWriteSettings(Guid adapterId, AdapterDnsSettings settings) => WindowsAdapterDnsSettingsAccess.TryWrite(adapterId, settings);

    /// <inheritdoc />
    public IReadOnlyList<DnsProfile>? TryLoadConfirmedUserProfiles() => confirmedProviderFile.TryLoad();

    /// <inheritdoc />
    public bool TrySaveConfirmedUserProfiles(IReadOnlyList<DnsProfile> confirmedProfiles) => confirmedProviderFile.TrySave(confirmedProfiles);

    /// <inheritdoc />
    public bool AskAdministratorToConfirm(DnsProfile profile) => AdministratorConfirmationWindow.AskToApprove(profile);

    /// <inheritdoc />
    public DnsSettingsSnapshot? TryLoadSnapshot() => snapshotFile.TryLoad();

    /// <inheritdoc />
    public bool TrySaveSnapshot(DnsSettingsSnapshot snapshot) => snapshotFile.TrySave(snapshot);
}
