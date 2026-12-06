using System.Text.Json;
using System.Text.Json.Serialization;

namespace DnsGuardian.Core.Profiles;

/// <summary>What was read from the file of user-added providers.</summary>
/// <param name="Profiles">The providers that passed every check.</param>
/// <param name="Problem">A plain-language note when the file, or some entries in it, could not be used; otherwise null.</param>
public sealed record UserDnsProfileLoadResult(IReadOnlyList<DnsProfile> Profiles, string? Problem);

/// <summary>
/// Keeps the DNS providers the user added, in one small file in the app's own data folder.
/// </summary>
/// <remarks>
/// <para>
/// The file holds only what the user typed: a name, server addresses, and a DNS-over-HTTPS
/// address. No browsing data, no DNS lookups (PRD section 25).
/// </para>
/// <para>
/// The file is untrusted when read back: any program running as the user can edit it. Every
/// entry goes through <see cref="DnsProfileValidator"/> again, and entries that fail are
/// left out. The elevated helper never reads the app's copy of this file. It keeps its own
/// list of confirmed providers in the same format, in a folder only administrators can
/// change (docs/security-model.md).
/// </para>
/// </remarks>
public sealed class UserDnsProfileStore
{
    /// <summary>The most user-added providers kept.</summary>
    public const int MaximumProfileCount = 20;

    /// <summary>The largest file read. A real file is far smaller.</summary>
    public const int MaximumFileSizeInBytes = 64 * 1024;

    private const int CurrentFormatVersion = 1;
    private const string UnreadableFileProblem = "The list of providers you added could not be read, so none of them are shown.";

    private readonly string filePath;

    /// <summary>Creates a store that keeps its file at the given path.</summary>
    /// <param name="filePath">The full path of the file. Its folder must exist.</param>
    public UserDnsProfileStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        this.filePath = filePath;
    }

    /// <summary>Reads the user-added providers. Never throws for a missing or damaged file.</summary>
    public UserDnsProfileLoadResult Load()
    {
        StoredProfileFile? storedFile;
        try
        {
            FileInfo fileInformation = new(filePath);
            if (!fileInformation.Exists)
            {
                return new UserDnsProfileLoadResult([], null);
            }

            if (fileInformation.Length > MaximumFileSizeInBytes)
            {
                return ReportUnreadableFile();
            }

            // A text editor may have saved the file with a byte order mark, which is not
            // part of the JSON.
            ReadOnlySpan<byte> fileBytes = File.ReadAllBytes(filePath);
            ReadOnlySpan<byte> utf8ByteOrderMark = [0xEF, 0xBB, 0xBF];
            if (fileBytes.StartsWith(utf8ByteOrderMark))
            {
                fileBytes = fileBytes[utf8ByteOrderMark.Length..];
            }

            storedFile = JsonSerializer.Deserialize(fileBytes, UserDnsProfileJsonContext.Default.StoredProfileFile);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return ReportUnreadableFile();
        }

        if (storedFile is null || storedFile.FormatVersion != CurrentFormatVersion)
        {
            return ReportUnreadableFile();
        }

        List<DnsProfile> acceptedProfiles = [];
        int rejectedEntryCount = 0;

        foreach (StoredProfile? storedProfile in storedFile.Profiles.Take(MaximumProfileCount))
        {
            // The strict settings refuse null members, but not a null entry in the list.
            if (storedProfile is null)
            {
                rejectedEntryCount++;
                continue;
            }

            DnsProfileValidationResult validationResult = DnsProfileValidator.Validate(
                storedProfile.ProfileId,
                storedProfile.DisplayName,
                storedProfile.Ipv4Resolvers,
                storedProfile.Ipv6Resolvers,
                storedProfile.DnsOverHttpsTemplate,
                [.. DnsProfile.BuiltIn, .. acceptedProfiles]);

            if (validationResult.Profile is null)
            {
                rejectedEntryCount++;
            }
            else
            {
                acceptedProfiles.Add(validationResult.Profile);
            }
        }

        int entryCountOverLimit = Math.Max(0, storedFile.Profiles.Count - MaximumProfileCount);

        List<string> problems = [];
        if (rejectedEntryCount > 0)
        {
            problems.Add($"{rejectedEntryCount} saved provider(s) had details that are not valid and were left out.");
        }

        if (entryCountOverLimit > 0)
        {
            problems.Add($"Only {MaximumProfileCount} providers are kept, so {entryCountOverLimit} more were left out.");
        }

        return new UserDnsProfileLoadResult(acceptedProfiles, problems.Count == 0 ? null : string.Join(" ", problems));
    }

    /// <summary>
    /// Reports a file that could not be used at all, after setting a copy of it aside. The
    /// next save replaces the file, and the copy lets the user recover what they had typed.
    /// </summary>
    private UserDnsProfileLoadResult ReportUnreadableFile()
    {
        try
        {
            File.Copy(filePath, filePath + ".unreadable", overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Keeping the copy is a courtesy. Failing to make it must not stop the app.
        }

        return new UserDnsProfileLoadResult([], UnreadableFileProblem);
    }

    /// <summary>Replaces the saved list with the given user-added providers.</summary>
    /// <exception cref="ArgumentException">The list holds a built-in profile or too many profiles.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    public void Save(IReadOnlyList<DnsProfile> userProfiles)
    {
        ArgumentNullException.ThrowIfNull(userProfiles);

        if (userProfiles.Any(profile => profile.IsBuiltIn))
        {
            throw new ArgumentException("Built-in profiles are not saved.", nameof(userProfiles));
        }

        if (userProfiles.Count > MaximumProfileCount)
        {
            throw new ArgumentException("There are too many profiles.", nameof(userProfiles));
        }

        StoredProfileFile storedFile = new(
            CurrentFormatVersion,
            userProfiles.Select(profile => new StoredProfile(
                profile.ProfileId,
                profile.DisplayName,
                profile.Ipv4Resolvers.Select(address => address.ToString()).ToList(),
                profile.Ipv6Resolvers.Select(address => address.ToString()).ToList(),
                profile.DnsOverHttpsTemplate)).ToList());

        // Written beside the real file and then moved over it, so a crash part-way through
        // leaves the old list rather than half a file.
        string temporaryFilePath = filePath + ".new";
        File.WriteAllBytes(temporaryFilePath, JsonSerializer.SerializeToUtf8Bytes(storedFile, UserDnsProfileJsonContext.Default.StoredProfileFile));
        File.Move(temporaryFilePath, filePath, overwrite: true);
    }
}

/// <summary>The saved file: a format version and the user-added providers.</summary>
internal sealed record StoredProfileFile(int FormatVersion, List<StoredProfile> Profiles);

/// <summary>One saved provider, exactly as text. Checked by <see cref="DnsProfileValidator"/> when read.</summary>
internal sealed record StoredProfile(
    string ProfileId,
    string DisplayName,
    List<string> Ipv4Resolvers,
    List<string> Ipv6Resolvers,
    string DnsOverHttpsTemplate);

/// <summary>
/// Strict JSON settings for the saved file: unknown, duplicate, missing, and null members
/// are all rejected, so a damaged or edited file is refused as a whole rather than half-read.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(StoredProfileFile))]
internal sealed partial class UserDnsProfileJsonContext : JsonSerializerContext
{
}
