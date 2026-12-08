using System.Text.Json;
using System.Text.Json.Serialization;
using DnsGuardian.Core.Monitoring;

namespace DnsGuardian.Core.Preferences;

/// <summary>The user's choices that DNS Guardian remembers between runs.</summary>
/// <remarks>
/// Preferences only decide what the app offers. They never change DNS by themselves, and
/// nothing privileged reads them: any program running as the user can edit the file.
/// </remarks>
/// <param name="KeepDnsSettingsBetweenRuns">
/// True (the default): DNS settings applied through DNS Guardian stay in place when the app
/// is closed and across restarts, like any Windows setting, and the app never asks about
/// them. False: when the user exits, the app offers to return to automatic DNS, and when it
/// next starts it offers to set the provider again. Each accepted offer is an ordinary,
/// explicit change with a Windows approval prompt.
/// </param>
/// <param name="LastAppliedProfileId">
/// The identifier of the provider the user last set through DNS Guardian, or null when
/// there is none or the user has since gone back to other settings.
/// </param>
public sealed record AppPreferences(bool KeepDnsSettingsBetweenRuns, string? LastAppliedProfileId)
{
    /// <summary>The preferences of a new installation.</summary>
    /// <remarks>A new installation has changed nothing, so its record of previous settings starts as "no".</remarks>
    public static AppPreferences Default { get; } = new(KeepDnsSettingsBetweenRuns: true, LastAppliedProfileId: null) { HasPreviousSettingsToRestore = false };

    /// <summary>
    /// True (the default): a notification is shown when DNS protection materially changes.
    /// False: the tray icon and the window still show every change, without notifications.
    /// </summary>
    /// <remarks>
    /// A property with a default rather than a constructor parameter, so that a preferences
    /// file written before this setting existed is still read.
    /// </remarks>
    public bool ShowNotifications { get; init; } = true;

    /// <summary>
    /// True when DNS Guardian last changed DNS settings through "Use Quad9" or "Use
    /// automatic DNS" and has not restored the previous settings since. Home shows
    /// "Restore previous settings" only then.
    /// </summary>
    /// <remarks>
    /// The app cannot look for the saved settings themselves: they are in a folder only
    /// administrators can read. This is the app's own record of what it did, and decides
    /// only whether a button is shown. The elevated helper never reads it.
    /// Null means the record was never started: the file was written before this
    /// setting existed. <see cref="WithRestoreRecordStarted"/> starts it.
    /// </remarks>
    public bool? HasPreviousSettingsToRestore { get; init; }

    /// <summary>
    /// True once the introduction card on Home has been shown. It is shown once, also to
    /// someone who upgrades from a build that had no such card.
    /// </summary>
    public bool HasSeenIntroduction { get; init; }

    /// <summary>
    /// Starts the record of previous settings when there is none yet, from the app's own
    /// history: "yes" when the most recent change in the history was made by DNS
    /// Guardian, otherwise "no". A record that exists is never changed here.
    /// </summary>
    /// <param name="mostRecentChange">The most recent change in the history, or null when the history is empty.</param>
    public AppPreferences WithRestoreRecordStarted(DnsConfigurationChangeEvent? mostRecentChange)
    {
        return HasPreviousSettingsToRestore is not null
            ? this
            : this with { HasPreviousSettingsToRestore = mostRecentChange?.Attribution == DnsChangeAttribution.DnsGuardian };
    }
}

/// <summary>Keeps <see cref="AppPreferences"/> in one small file in the app's own data folder.</summary>
public sealed class AppPreferencesStore
{
    private const int MaximumFileSizeInBytes = 16 * 1024;
    private const int MaximumProfileIdLength = 64;

    private readonly string filePath;

    /// <summary>Creates a store that keeps its file at the given path.</summary>
    /// <param name="filePath">The full path of the file. Its folder must exist.</param>
    public AppPreferencesStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        this.filePath = filePath;
    }

    /// <summary>
    /// Reads the preferences. A missing, damaged or oversized file gives
    /// <see cref="AppPreferences.Default"/>, which changes nothing and offers nothing.
    /// </summary>
    public AppPreferences Load()
    {
        try
        {
            FileInfo fileInformation = new(filePath);
            if (!fileInformation.Exists || fileInformation.Length > MaximumFileSizeInBytes)
            {
                return AppPreferences.Default;
            }

            AppPreferences? preferences = JsonSerializer.Deserialize(File.ReadAllBytes(filePath), AppPreferencesJsonContext.Default.AppPreferences);
            if (preferences is null || preferences.LastAppliedProfileId is { Length: 0 or > MaximumProfileIdLength })
            {
                return AppPreferences.Default;
            }

            return preferences;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return AppPreferences.Default;
        }
    }

    /// <summary>Saves the preferences. Returns false when the file could not be written.</summary>
    public bool TrySave(AppPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        try
        {
            string temporaryFilePath = filePath + ".new";
            File.WriteAllBytes(temporaryFilePath, JsonSerializer.SerializeToUtf8Bytes(preferences, AppPreferencesJsonContext.Default.AppPreferences));
            File.Move(temporaryFilePath, filePath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>Strict JSON settings for the preferences file.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(AppPreferences))]
internal sealed partial class AppPreferencesJsonContext : JsonSerializerContext
{
}
