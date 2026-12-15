using DnsGuardian.Core.DnsChange;

namespace DnsGuardian.Windows.Security;

/// <summary>
/// Keeps the elevated helper's rollback snapshot in a file only administrators can change.
/// </summary>
/// <remarks>
/// <para>
/// SECURITY BOUNDARY: "restore previous settings" writes whatever this file holds to the
/// network adapters, with administrator rights. The file therefore lives in a folder that
/// passes <see cref="AdministratorOnlyLocation.IsChangeableOnlyByAdministrators"/>, checked
/// on every use, and is never read from the user's profile. With Windows Administrator
/// Protection the helper runs as a different account from the user, which is a second reason
/// it cannot use per-user storage.
/// </para>
/// <para>
/// The file holds adapter names, DNS server addresses and DNS-over-HTTPS addresses. Nothing
/// about lookups or websites.
/// </para>
/// </remarks>
public sealed class AdministratorOnlySnapshotFile
{
    private const string SnapshotFileName = "previous-dns-settings.json";

    private readonly string directoryPath;

    /// <summary>Creates a store in DNS Guardian's folder under the computer-wide program data folder.</summary>
    public AdministratorOnlySnapshotFile()
        : this(DefaultDirectoryPath)
    {
    }

    /// <summary>
    /// Returns the path of the product's data folder when that folder exists and is not one
    /// only administrators can change, and null otherwise. The elevated helper refuses every
    /// DNS change while this is so, because it will not keep rollback state in a folder
    /// someone else controls. Reads only; needs no administrator rights.
    /// </summary>
    /// <remarks>
    /// Null when the folder is missing: the helper then creates it, protected. This is for
    /// telling the user how to recover; it decides nothing about what is trusted.
    /// </remarks>
    public static string? FindDataFolderTheHelperWillNotUse()
    {
        return IsExistingFolderNotProtected(DefaultDirectoryPath) ? DefaultDirectoryPath : null;
    }

    internal static bool IsExistingFolderNotProtected(string directoryPath)
    {
        try
        {
            return Directory.Exists(directoryPath) && !AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(directoryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Not being able to look is not evidence that the folder is the problem.
            return false;
        }
    }

    /// <summary>
    /// The folder where the helper keeps the saved previous settings, for the app to
    /// show. Reading the path touches nothing.
    /// </summary>
    public static string DataFolderPath => DefaultDirectoryPath;

    /// <summary>The product's folder under the machine-wide program data folder.</summary>
    internal static string DefaultDirectoryPath => Path.Combine(
        // Asked of Windows directly. An environment variable could be set by the
        // unelevated program that started the helper.
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "AppThrive DNS Guardian");

    /// <summary>Test seam: keeps the file in the given folder.</summary>
    internal AdministratorOnlySnapshotFile(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        this.directoryPath = directoryPath;
    }

    private string SnapshotFilePath => Path.Combine(directoryPath, SnapshotFileName);

    /// <summary>
    /// Reads the snapshot.
    /// </summary>
    /// <returns>
    /// The snapshot; an empty one when none has been saved; or null when the folder or the
    /// file cannot be trusted or read. Null must stop the caller from changing anything.
    /// </returns>
    public DnsSettingsSnapshot? TryLoad()
    {
        try
        {
            if (!Directory.Exists(directoryPath))
            {
                return DnsSettingsSnapshot.Empty;
            }

            if (!AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(directoryPath))
            {
                return null;
            }

            FileInfo snapshotFile = new(SnapshotFilePath);
            if (!snapshotFile.Exists)
            {
                return DnsSettingsSnapshot.Empty;
            }

            if (snapshotFile.Attributes.HasFlag(FileAttributes.ReparsePoint) || snapshotFile.Length > DnsSettingsSnapshotSerializer.MaximumSizeInBytes)
            {
                return null;
            }

            return DnsSettingsSnapshotSerializer.TryDeserialize(File.ReadAllBytes(SnapshotFilePath));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Saves the snapshot, replacing the previous one. PRIVILEGE: requires administrator rights.
    /// </summary>
    /// <returns>True when the snapshot is safely on disk. False must stop the caller from changing DNS.</returns>
    public bool TrySave(DnsSettingsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        try
        {
            if (!AdministratorOnlyLocation.TryCreateOrConfirm(directoryPath))
            {
                return false;
            }

            // Written beside the real file and then moved over it, so that a failure part
            // way through never leaves a half-written snapshot.
            string temporaryFilePath = SnapshotFilePath + ".new";
            byte[] snapshotBytes = DnsSettingsSnapshotSerializer.Serialize(snapshot);
            using (FileStream temporaryFile = new(temporaryFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                temporaryFile.Write(snapshotBytes);
                temporaryFile.Flush(flushToDisk: true);
            }

            File.Move(temporaryFilePath, SnapshotFilePath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
