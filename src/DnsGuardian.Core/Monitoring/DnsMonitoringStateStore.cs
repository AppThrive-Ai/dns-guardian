using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>Keeps <see cref="DnsMonitoringState"/> in one file in the app's own data folder.</summary>
/// <remarks>
/// The file is only ever shown and compared. Nothing sets DNS from it and nothing privileged
/// reads it, so a program running as the user that edits it can at worst cause a wrong
/// history entry or notification. A file that is damaged in any way is not used at all.
/// </remarks>
public sealed class DnsMonitoringStateStore
{
    // Large enough for a history at every one of its bounds, with the names of
    // name-resolution rules it keeps since 2026-12-11 (DnsMonitoringState
    // .MaximumNamesKeptInHistory names of at most 255 characters, about 6 MB). A file
    // larger than this was not written by this app and is not read.
    private const int MaximumFileSizeInBytes = 16 * 1024 * 1024;
    private const int MaximumServerCountPerFamily = 16;
    private const int MaximumProviderTextLength = 2048;

    private readonly string filePath;

    /// <summary>Creates a store that keeps its file at the given path.</summary>
    /// <param name="filePath">The full path of the file. Its folder must exist.</param>
    public DnsMonitoringStateStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        this.filePath = filePath;
    }

    /// <summary>
    /// Reads what was remembered. A missing, damaged or oversized file gives
    /// <see cref="DnsMonitoringState.Empty"/>: DNS Guardian then starts noticing changes
    /// from now on.
    /// </summary>
    public DnsMonitoringState Load()
    {
        try
        {
            FileInfo fileInformation = new(filePath);
            if (!fileInformation.Exists || fileInformation.Length > MaximumFileSizeInBytes)
            {
                return DnsMonitoringState.Empty;
            }

            DnsMonitoringState? state = JsonSerializer.Deserialize(File.ReadAllBytes(filePath), DnsMonitoringStateJsonContext.Default.DnsMonitoringState);
            return state is not null && IsUsable(state) ? state : DnsMonitoringState.Empty;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return DnsMonitoringState.Empty;
        }
    }

    /// <summary>Saves what is remembered. Returns false when the file could not be written.</summary>
    public bool TrySave(DnsMonitoringState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        try
        {
            string temporaryFilePath = filePath + ".new";
            File.WriteAllBytes(temporaryFilePath, JsonSerializer.SerializeToUtf8Bytes(state, DnsMonitoringStateJsonContext.Default.DnsMonitoringState));
            File.Move(temporaryFilePath, filePath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsUsable(DnsMonitoringState state)
    {
        return state.LastObservedAdapters.Count <= DnsConfigurationDriftDetector.MaximumRememberedAdapterCount
            && state.RecentChanges.Count <= DnsMonitoringState.MaximumChangeCount
            && (state.LastStateWithInternet is null || Enum.IsDefined(state.LastStateWithInternet.Value))
            && state.LastProviderKey is null or { Length: <= MaximumProviderTextLength }
            && state.LastProviderDescription is null or { Length: <= MaximumProviderTextLength }
            && state.LastDnsServerKey is null or { Length: <= MaximumProviderTextLength }
            && state.LastRuleForEveryNameServers is null or { Length: <= MaximumProviderTextLength }
            && state.LastRuleForEveryNameDescription is null or { Length: <= MaximumProviderTextLength }
            && state.LastVpnsAskedForSomeNames is { Count: <= VpnAskedForSomeNames.MaximumCount }
            && state.LastVpnsAskedForSomeNames.All(vpn =>
                vpn is { NumberOfNames: >= 0, AdapterName.Length: <= RecordedAdapterDnsConfiguration.MaximumTextLength }
                && vpn.AdapterId != Guid.Empty)
            && state.SeenWifiNetworkDigests is { Count: <= DnsMonitoringState.MaximumWifiNetworksRemembered }
            && state.SeenWifiNetworkDigests.All(NetworkNameDigest.IsDigest)
            && state.LastObservedAdapters.All(IsUsable)
            && state.LastRulesForSomeNames is { Count: <= RememberedNameResolutionRule.MaximumCount }
            && state.LastRulesForSomeNames.All(rule =>
                rule is { ContentKey.Length: RememberedNameResolutionRule.ContentKeyLength }
                && (rule.Content is null || IsUsable(rule.Content)))
            && state.LastRulesForSomeNames.Sum(rule => rule.Content?.Names.Count ?? 0) <= RememberedNameResolutionRule.MaximumNamesKept
            && state.RecentChanges.Sum(change => change is null ? 0 : CountNames(change.RulesThatAppeared) + CountNames(change.RulesThatAreGone)) <= DnsMonitoringState.MaximumNamesKeptInHistory
            && state.RecentChanges.All(change =>
                change is not null
                && AreUsable(change.RulesThatAppeared)
                && AreUsable(change.RulesThatAreGone)
                && Enum.IsDefined(change.Trigger)
                && Enum.IsDefined(change.Attribution)
                && change.RuleNote is null or { Length: <= DnsConfigurationChangeEvent.MaximumRuleNoteLength }
                && change.NumberOfNamesAskedFor is null or >= 0
                && (change.PreviousConfiguration is null || IsUsable(change.PreviousConfiguration))
                && IsUsable(change.NewConfiguration));
    }

    private static bool IsUsable(RecordedAdapterDnsConfiguration? adapter)
    {
        return adapter is not null
            && adapter.AdapterId != Guid.Empty
            && adapter.AdapterDisplayName.Length <= RecordedAdapterDnsConfiguration.MaximumTextLength
            && (adapter.NetworkNameDigest is null || NetworkNameDigest.IsDigest(adapter.NetworkNameDigest))
            && Enum.IsDefined(adapter.Ipv4DnsServerSource)
            && Enum.IsDefined(adapter.Ipv6DnsServerSource)
            && AreUsable(adapter.Ipv4Servers)
            && AreUsable(adapter.Ipv6Servers);
    }

    private static int CountNames(IReadOnlyList<RecordedNameResolutionRule>? rules)
    {
        return rules?.Sum(rule => rule?.Names?.Count ?? 0) ?? 0;
    }

    private static bool AreUsable(IReadOnlyList<RecordedNameResolutionRule>? rules)
    {
        return rules is { Count: <= RememberedNameResolutionRule.MaximumCount }
            && rules.All(IsUsable)
            && CountNames(rules) <= RememberedNameResolutionRule.MaximumNamesKept;
    }

    private static bool IsUsable(RecordedNameResolutionRule? rule)
    {
        return rule is { Names: not null, DnsServers: not null, NumberOfNamesNotKept: >= 0 }
            && rule.Names.Count <= RememberedNameResolutionRule.MaximumNamesKept
            && rule.Names.All(name => name is { Length: <= RecordedNameResolutionRule.MaximumNameLength })
            && rule.DnsServers.Count <= RecordedNameResolutionRule.MaximumServerCount
            && rule.DnsServers.All(serverAddress => serverAddress is { Length: <= 64 } && IPAddress.TryParse(serverAddress, out _));
    }

    private static bool AreUsable(IReadOnlyList<RecordedDnsServer> servers)
    {
        return servers.Count <= MaximumServerCountPerFamily
            && servers.All(server =>
                server is not null
                && server.ServerAddress.Length <= 64
                && IPAddress.TryParse(server.ServerAddress, out _)
                && Enum.IsDefined(server.EncryptionConfiguration)
                && server.DnsOverHttpsTemplate is null or { Length: <= RecordedAdapterDnsConfiguration.MaximumTextLength });
    }
}

/// <summary>Strict JSON settings for the monitoring file.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(DnsMonitoringState))]
internal sealed partial class DnsMonitoringStateJsonContext : JsonSerializerContext
{
}
