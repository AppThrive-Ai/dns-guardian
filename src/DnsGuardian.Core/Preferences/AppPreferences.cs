using System.Text.Json;
using System.Text.Json.Serialization;

namespace DnsGuardian.Core.Preferences;

/// <summary>The user's choices that DNS Guardian remembers between runs.</summary>
/// <remarks>
/// Preferences only decide what the app shows and offers. They never change DNS by
/// themselves, and nothing privileged reads them: any program running as the user can
/// edit the file.
/// </remarks>
public sealed record AppPreferences
{
    /// <summary>The preferences of a new installation.</summary>
    public static AppPreferences Default { get; } = new();

    /// <summary>
    /// True (the default): a notification is shown when DNS protection materially changes.
    /// False: the tray icon and the window still show every change, without notifications.
    /// </summary>
    public bool ShowNotifications { get; init; } = true;

    /// <summary>
    /// True once the introduction card on Home has been shown. It is shown once, also to
    /// someone who upgrades from a build that had no such card.
    /// </summary>
    public bool HasSeenIntroduction { get; init; }

    /// <summary>
    /// True once the card on Home that offered Start with Windows was shown, on a build
    /// that still made that offer (until 0.1.1206.0). Kept so that a PC on which the
    /// offer was answered, or left unanswered, keeps what was chosen there: on such a
    /// PC Start with Windows is not turned on by itself.
    /// </summary>
    public bool HasOfferedStartWithWindows { get; init; }

    /// <summary>
    /// True once the app has turned Start with Windows on by itself, or has found that
    /// it need not. It does so once, at its first start (owner, 2026-12-14): from then
    /// on the switch is the person's, in Preferences and in Windows.
    /// </summary>
    public bool HasSetStartWithWindowsOnce { get; init; }

    /// <summary>
    /// True once the notification "DNS Guardian is still running" has been asked for:
    /// the first time the window was closed while the app stayed in the notification
    /// area. It is said once.
    /// </summary>
    public bool HasSaidAppKeepsRunning { get; init; }

    /// <summary>
    /// The app's note of a change it made that was kept and can still be undone, or null.
    /// It decides only whether <c>Restore previous settings</c> is offered.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DnsGuardian.Core.DnsChange.KeptDnsChange? KeptChange { get; init; }

    /// <summary>
    /// True once <see cref="KeptChange"/> has been started. On a PC upgraded from a build
    /// that kept no such note it is started once from the change history.
    /// </summary>
    public bool IsKeptChangeNoteStarted { get; init; }

    /// <summary>
    /// The app's note of a change that has been applied and waits for its check, or null.
    /// Still there at a start, it means the app was ended during that wait, and History
    /// then says what became of the change. It never leads to a DNS change.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DnsGuardian.Core.DnsChange.DnsChangeAwaitingItsCheck? ChangeAwaitingItsCheck { get; init; }

    /// <summary>
    /// No longer used (owner's revision of 2026-12-08). It was the choice "Keep my DNS
    /// settings when DNS Guardian is closed": turned off, the app asked on exit whether
    /// to go back to automatic DNS and offered the provider again at the next start.
    /// Settings applied through DNS Guardian now always stay, like any Windows setting.
    /// </summary>
    /// <remarks>
    /// The file is read strictly, so a file from an earlier build would be rejected
    /// whole, and the person's other choices lost, if this name were unknown. It is
    /// therefore still read, then dropped: <see cref="AppPreferencesStore.Load"/> clears
    /// it, and a value that is null is not written. The same holds for the two retired
    /// values below.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? KeepDnsSettingsBetweenRuns { get; init; }

    /// <summary>
    /// No longer used. It was the provider last set through DNS Guardian, kept only to
    /// offer it again at the next start. See <see cref="KeepDnsSettingsBetweenRuns"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastAppliedProfileId { get; init; }

    /// <summary>
    /// No longer used. Preview builds 0.1.1077.0 to 0.1.1082.0 kept here whether Home
    /// should show "Restore previous settings". See <see cref="KeepDnsSettingsBetweenRuns"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? HasPreviousSettingsToRestore { get; init; }
}

/// <summary>Keeps <see cref="AppPreferences"/> in one small file in the app's own data folder.</summary>
public sealed class AppPreferencesStore
{
    private const int MaximumFileSizeInBytes = 16 * 1024;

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
    /// <see cref="AppPreferences.Default"/>.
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
            if (preferences is null
                || preferences.KeptChange is { AdapterIds: null or { Count: 0 or > DnsGuardian.Core.DnsChange.KeptDnsChange.MaximumAdapterCount } }
                || preferences.ChangeAwaitingItsCheck is { ProfileId.Length: > DnsGuardian.Core.DnsChange.DnsChangeAwaitingItsCheck.MaximumProfileIdLength })
            {
                return AppPreferences.Default;
            }

            // Values that are no longer used are read, so that the file is accepted, and
            // dropped here, so that the next save no longer writes them.
            return preferences with { KeepDnsSettingsBetweenRuns = null, LastAppliedProfileId = null, HasPreviousSettingsToRestore = null };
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
