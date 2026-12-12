using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
using DnsGuardian.Windows.Security;

namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>
/// The helper's own note of whom it gave the permission to read DNS lookup events, kept
/// in the folder only administrators can change. PRIVILEGE: written by the elevated
/// helper only.
/// </summary>
/// <remarks>
/// Why a note is needed: Windows can only add an entry to the permissions of a tracing
/// identifier or remove them all. To take one person's entry away while another person
/// of the same PC keeps theirs, the helper removes all and gives the others theirs back,
/// and for that it must know who they are. The note holds account identifiers and
/// nothing else: no name of a person, no lookup.
/// </remarks>
internal sealed class DnsLookupEventPermissionRecord
{
    private const string RecordFileName = "dns-lookup-event-permission.json";

    /// <summary>More accounts than this are not kept; the file would not be one the helper wrote.</summary>
    private const int MaximumAccountCount = 64;

    private const int MaximumSizeInBytes = 16 * 1024;

    private readonly string directoryPath;

    /// <summary>The note in the product's folder under the machine-wide program data folder.</summary>
    internal DnsLookupEventPermissionRecord()
        : this(AdministratorOnlySnapshotFile.DefaultDirectoryPath)
    {
    }

    /// <summary>Test seam: keeps the note in the given folder.</summary>
    internal DnsLookupEventPermissionRecord(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        this.directoryPath = directoryPath;
    }

    private string RecordFilePath => Path.Combine(directoryPath, RecordFileName);

    /// <summary>
    /// The accounts noted. Empty when there is no note. Null when the folder or the file
    /// cannot be trusted or read, which must stop the caller from changing anything.
    /// </summary>
    internal IReadOnlyList<SecurityIdentifier>? TryLoad()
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

            FileInfo recordFile = new(RecordFilePath);
            if (!recordFile.Exists)
            {
                return [];
            }

            if (recordFile.Attributes.HasFlag(FileAttributes.ReparsePoint) || recordFile.Length > MaximumSizeInBytes)
            {
                return null;
            }

            RecordContent? content = JsonSerializer.Deserialize(File.ReadAllBytes(RecordFilePath), RecordJsonContext.Default.RecordContent);
            if (content?.AccountsAllowed is null || content.AccountsAllowed.Count > MaximumAccountCount)
            {
                return null;
            }

            List<SecurityIdentifier> accounts = [];
            foreach (string accountText in content.AccountsAllowed)
            {
                SecurityIdentifier account = new(accountText);
                if (!SignedInUserOfThisSession.IsAPersonsAccount(account))
                {
                    return null;
                }

                accounts.Add(account);
            }

            return accounts;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Writes the note, or removes the file when no account is left. False when that failed.</summary>
    internal bool TrySave(IReadOnlyCollection<SecurityIdentifier> accountsAllowed)
    {
        try
        {
            if (accountsAllowed.Count == 0)
            {
                File.Delete(RecordFilePath);
                return true;
            }

            if (!AdministratorOnlyLocation.TryCreateOrConfirm(directoryPath))
            {
                return false;
            }

            RecordContent content = new() { AccountsAllowed = accountsAllowed.Select(account => account.Value).ToList() };
            string temporaryFilePath = RecordFilePath + ".new";
            File.WriteAllBytes(temporaryFilePath, JsonSerializer.SerializeToUtf8Bytes(content, RecordJsonContext.Default.RecordContent));
            File.Move(temporaryFilePath, RecordFilePath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The file's content: the account identifiers, as text.</summary>
    internal sealed class RecordContent
    {
        /// <summary>Security identifiers of the accounts the permission was given to.</summary>
        public List<string>? AccountsAllowed { get; set; }
    }
}

/// <summary>Source-generated JSON for the note, so that the ahead-of-time compiled helper needs no reflection.</summary>
[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(DnsLookupEventPermissionRecord.RecordContent))]
internal sealed partial class RecordJsonContext : JsonSerializerContext;
