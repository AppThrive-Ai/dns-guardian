using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>
/// A name-resolution rule for particular names as History keeps it when the rule appears
/// or goes (owner, 2026-12-11): its names, its DNS servers and where Windows kept it.
/// </summary>
/// <remarks>
/// <para>
/// Settings only: the names are those a rule is for, not names that were looked up. Only
/// a rule whose DNS servers are not reached through a VPN or virtual network is ever
/// recorded like this; the names of a rule that leads to a VPN are never kept
/// (docs/privacy.md). Who made the rule is not known and is not recorded.
/// </para>
/// <para>
/// This record is only ever shown and compared. Nothing sets a rule or DNS from it.
/// </para>
/// </remarks>
/// <param name="Names">The names the rule is for, as Windows holds them, in order. Those that did not fit are counted in <see cref="NumberOfNamesNotKept"/>.</param>
/// <param name="DnsServers">The DNS servers the rule sends those names to, as text, in order.</param>
/// <param name="IsSetByPolicy">True for a rule from the place Windows keeps rules set by policy, false for one set on this PC.</param>
/// <param name="IsStoredUnderWindowsOwnLabel">True when the rule's stored name starts with Windows' own label. A label, not proof (<see cref="NameResolutionRule.IsStoredUnderWindowsOwnLabel"/>).</param>
public sealed record RecordedNameResolutionRule(
    IReadOnlyList<string> Names,
    IReadOnlyList<string> DnsServers,
    bool IsSetByPolicy,
    bool IsStoredUnderWindowsOwnLabel)
{
    /// <summary>The longest name kept. A DNS name is at most 253 characters, so nothing that can match a lookup is cut.</summary>
    public const int MaximumNameLength = 255;

    /// <summary>The most DNS servers kept for one rule.</summary>
    public const int MaximumServerCount = 16;

    /// <summary>The most names shown in a sentence; the opened row lists them all.</summary>
    private const int MostNamesInASentence = 3;

    /// <summary>The longest a name is in a sentence; the opened row shows it whole.</summary>
    private const int LongestNameInASentence = 60;

    /// <summary>
    /// How many of the rule's names were not kept, because the names of one reading
    /// would otherwise have passed <see cref="RememberedNameResolutionRule.MaximumNamesKept"/>.
    /// The row says so, so that a cut list is never taken for the whole.
    /// </summary>
    public int NumberOfNamesNotKept { get; init; }

    /// <summary>
    /// Records a rule, with at most the given number of its names.
    /// </summary>
    /// <param name="rule">The rule as Windows holds it.</param>
    /// <param name="mostNamesToKeep">How many names may still be kept in this reading.</param>
    public static RecordedNameResolutionRule From(NameResolutionRule rule, int mostNamesToKeep)
    {
        ArgumentNullException.ThrowIfNull(rule);

        List<string> namesKept = rule.Names
            .Take(Math.Max(0, mostNamesToKeep))
            .Select(name => name.Length <= MaximumNameLength ? name : name[..MaximumNameLength])
            .ToList();
        return new RecordedNameResolutionRule(
            namesKept,
            rule.DnsServers.Take(MaximumServerCount).Select(serverAddress => serverAddress.ToString()).ToList(),
            rule.IsSetByPolicy,
            rule.IsStoredUnderWindowsOwnLabel)
        {
            NumberOfNamesNotKept = rule.Names.Count - namesKept.Count,
        };
    }

    /// <summary>The names as Details shows them: without the leading dot Windows holds a suffix with.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> NamesToShow => Names.Select(name => name.TrimStart('.')).Where(name => name.Length > 0).ToList();

    /// <summary>
    /// The names for a sentence: the first few, shortened when very long, and how many
    /// more there are.
    /// </summary>
    public string DescribeNamesInASentence()
    {
        IReadOnlyList<string> names = NamesToShow;
        List<string> firstNames = names
            .Take(MostNamesInASentence)
            .Select(name => name.Length <= LongestNameInASentence ? name : name[..LongestNameInASentence] + "…")
            .ToList();
        int numberOfFurtherNames = names.Count - firstNames.Count + NumberOfNamesNotKept;
        if (firstNames.Count == 0)
        {
            return numberOfFurtherNames == 1 ? "1 name" : $"{numberOfFurtherNames} names";
        }

        if (numberOfFurtherNames > 0)
        {
            return $"{string.Join(", ", firstNames)} and {numberOfFurtherNames} more";
        }

        return firstNames.Count == 1
            ? firstNames[0]
            : $"{string.Join(", ", firstNames.Take(firstNames.Count - 1))} and {firstNames[^1]}";
    }

    /// <summary>Every name that was kept, for the opened row, and how many were not kept.</summary>
    public string DescribeAllNames()
    {
        string names = string.Join(", ", NamesToShow);
        if (NumberOfNamesNotKept == 0)
        {
            return names;
        }

        string notKept = NumberOfNamesNotKept == 1 ? "1 more name that was not kept" : $"{NumberOfNamesNotKept} more names that were not kept";
        return names.Length == 0 ? notKept : $"{names}, and {notKept}";
    }

    /// <summary>Where the rule sends lookups, in the words Home and Details use.</summary>
    public string DescribeWhereItSendsLookups()
    {
        List<IPAddress> servers = [];
        foreach (string serverAddress in DnsServers)
        {
            if (IPAddress.TryParse(serverAddress, out IPAddress? address))
            {
                servers.Add(address);
            }
        }

        return NameResolutionRule.DescribeWhereLookupsAreSent(servers);
    }

    /// <summary>Compares every member, the names and the DNS servers item by item.</summary>
    public bool Equals(RecordedNameResolutionRule? other)
    {
        return other is not null
            && Names.SequenceEqual(other.Names, StringComparer.Ordinal)
            && DnsServers.SequenceEqual(other.DnsServers, StringComparer.Ordinal)
            && IsSetByPolicy == other.IsSetByPolicy
            && IsStoredUnderWindowsOwnLabel == other.IsStoredUnderWindowsOwnLabel
            && NumberOfNamesNotKept == other.NumberOfNamesNotKept;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(Names.Count, DnsServers.Count, IsSetByPolicy, IsStoredUnderWindowsOwnLabel, NumberOfNamesNotKept);
    }

    /// <summary>Where Windows kept the rule, in the words Details uses.</summary>
    public string DescribeWhereItIsSet()
    {
        // The rules recorded here are for particular names, so the label counts as on
        // Details whenever the rule is not from policy.
        return NameResolutionRule.DescribeWhereItIsSet(IsSetByPolicy, IsStoredUnderWindowsOwnLabel && !IsSetByPolicy);
    }
}

/// <summary>
/// A name-resolution rule for particular names as it is remembered between readings, so
/// that its appearing and its going can be told apart from a rule that only changed
/// which adapter reaches its DNS servers.
/// </summary>
/// <remarks>
/// A rule that leads to a VPN or virtual network is remembered by a one-way digest of
/// its content alone: its names are not kept (docs/privacy.md). Without it, a rule a
/// VPN left behind would be recorded as new the moment the VPN disconnects, which would
/// be false.
/// </remarks>
/// <param name="ContentKey">A SHA-256 digest of the rule's names, DNS servers and where it is kept, as hexadecimal text. What the rule is told apart by.</param>
/// <param name="Content">The rule, for the entry written when it goes; null while its DNS servers are reached through a VPN or virtual network.</param>
public sealed record RememberedNameResolutionRule(string ContentKey, RecordedNameResolutionRule? Content)
{
    /// <summary>The most rules remembered: as many as are read from Windows at most.</summary>
    public const int MaximumCount = 500;

    /// <summary>
    /// The most names kept of one reading's rules. Far more than a PC is expected to
    /// hold. It bounds the file, so that rules with very many names cannot make it too
    /// large to be read again, which would lose the whole history.
    /// </summary>
    public const int MaximumNamesKept = 2000;

    /// <summary>The length of a content key: 32 bytes as hexadecimal text.</summary>
    public const int ContentKeyLength = 64;

    /// <summary>
    /// The rules for particular names in a reading, in a fixed order, each with its
    /// content when its DNS servers are not reached through a VPN or virtual network.
    /// </summary>
    public static IReadOnlyList<RememberedNameResolutionRule> From(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        HashSet<NameResolutionRule> rulesNotThroughAVpn = new(observation.RulesForSomeNamesNotThroughAVpn, ReferenceEqualityComparer.Instance);
        int namesLeftToKeep = MaximumNamesKept;
        List<RememberedNameResolutionRule> remembered = [];
        foreach ((NameResolutionRule rule, string contentKey) in observation.NameResolutionRules
            .Where(rule => !rule.AppliesToEveryName && rule.DnsServers.Count > 0)
            .Select(rule => (rule, contentKey: ComposeContentKey(rule)))
            .DistinctBy(ruleAndKey => ruleAndKey.contentKey)
            .OrderBy(ruleAndKey => ruleAndKey.contentKey, StringComparer.Ordinal)
            .Take(MaximumCount))
        {
            RecordedNameResolutionRule? content = null;
            if (rulesNotThroughAVpn.Contains(rule))
            {
                content = RecordedNameResolutionRule.From(rule, namesLeftToKeep);
                namesLeftToKeep -= content.Names.Count;
            }

            remembered.Add(new RememberedNameResolutionRule(contentKey, content));
        }

        return remembered;
    }

    /// <summary>True when both lists hold the same rules, each with or without its content as in the other.</summary>
    public static bool AreTheSame(IReadOnlyList<RememberedNameResolutionRule> first, IReadOnlyList<RememberedNameResolutionRule> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return first.Select(rule => (rule.ContentKey, rule.Content is null))
            .SequenceEqual(second.Select(rule => (rule.ContentKey, rule.Content is null)));
    }

    private static string ComposeContentKey(NameResolutionRule rule)
    {
        // Every name and every server, not only those kept, so that two rules that
        // differ beyond what is kept are still told apart.
        StringBuilder content = new();
        content.Append(rule.IsSetByPolicy ? "policy" : "local").Append('\n');
        content.Append(rule.IsStoredUnderWindowsOwnLabel ? "label" : "no label").Append('\n');
        foreach (string name in rule.Names)
        {
            content.Append(name).Append('\n');
        }

        content.Append('\n');
        foreach (IPAddress serverAddress in rule.DnsServers)
        {
            content.Append(serverAddress).Append(';');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content.ToString())));
    }
}
