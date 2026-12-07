using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Windows.Security;

/// <summary>
/// Keeps the user-added providers an administrator has confirmed on this PC, in a folder
/// only administrators and Windows can change.
/// </summary>
/// <remarks>
/// SECURITY: the elevated helper applies a provider from this file without asking again, so
/// the file is trusted only inside a folder that passes
/// <see cref="AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(string)"/>, and
/// every entry still goes through <see cref="DnsProfileValidator"/> when read. The folder is
/// created by the helper with a protected access list and is never repaired: a folder that
/// already exists with weaker access is refused. The file holds provider names, server
/// addresses and DNS-over-HTTPS addresses only.
/// </remarks>
public sealed class AdministratorOnlyApprovedProviderFile
{
    private const string ApprovedProvidersFileName = "confirmed-dns-providers.json";

    private readonly string directoryPath;

    /// <summary>Uses the product's folder under the machine-wide program data folder.</summary>
    public AdministratorOnlyApprovedProviderFile()
        : this(AdministratorOnlySnapshotFile.DefaultDirectoryPath)
    {
    }

    /// <summary>Uses the given folder. For tests.</summary>
    internal AdministratorOnlyApprovedProviderFile(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        this.directoryPath = directoryPath;
    }

    private string ApprovedProvidersFilePath => Path.Combine(directoryPath, ApprovedProvidersFileName);

    /// <summary>
    /// Loads the confirmed providers. Returns an empty list when nothing was confirmed yet
    /// or the file's content is unusable (the administrator is then simply asked again),
    /// and null when the folder or file cannot be trusted.
    /// </summary>
    public IReadOnlyList<DnsProfile>? TryLoad()
    {
        try
        {
            if (!Directory.Exists(directoryPath))
            {
                return [];
            }

            if (!AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(directoryPath))
            {
                return null;
            }

            FileInfo approvedProvidersFile = new(ApprovedProvidersFilePath);
            if (!approvedProvidersFile.Exists)
            {
                return [];
            }

            if (approvedProvidersFile.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }

            return new UserDnsProfileStore(ApprovedProvidersFilePath).Load().Profiles;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Stores the confirmed providers. Returns false when they are not safely on disk.
    /// Requires administrator rights.
    /// </summary>
    public bool TrySave(IReadOnlyList<DnsProfile> approvedProfiles)
    {
        ArgumentNullException.ThrowIfNull(approvedProfiles);

        try
        {
            if (!AdministratorOnlyLocation.TryCreateOrConfirm(directoryPath))
            {
                return false;
            }

            new UserDnsProfileStore(ApprovedProvidersFilePath).Save(approvedProfiles);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}
