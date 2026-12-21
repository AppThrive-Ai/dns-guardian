using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>What DNS Guardian can say about who changed DNS settings (PRD section 14B).</summary>
/// <remarks>
/// Windows does not tell an app which program changed DNS settings, so there is no value
/// here that names a program. <see cref="Unknown"/> is a normal answer, not a failure.
/// </remarks>
public enum DnsChangeAttribution
{
    /// <summary>The settings changed and nothing reliable says what changed them.</summary>
    Unknown = 0,

    /// <summary>
    /// The change was seen at the end of a change DNS Guardian itself made at the user's
    /// request, on a connection DNS Guardian changes.
    /// </summary>
    DnsGuardian = 1,

    /// <summary>
    /// The servers were supplied by the network before and after, so the network supplied
    /// different ones, as happens when joining another network. No program is implied.
    /// </summary>
    NetworkContext = 2,

    /// <summary>
    /// Not a change that was seen: a note that DNS Guardian made a change at the user's
    /// request and put the previous settings back, because the connection stopped
    /// working or the provider did not answer. The settings before and after are the
    /// same, so nothing would otherwise show that it happened.
    /// </summary>
    DnsGuardianPutBack = 3,

    /// <summary>
    /// Not a change that was seen: a note that DNS Guardian made a change at the user's
    /// request, was ended before it had checked the change, and found at its next start
    /// that the change was not in place. The elevated helper puts an unchecked change
    /// back by itself while it runs; the app did not see it do so, and the entry does
    /// not say that it did (<see cref="DnsGuardian.Core.DnsChange.DnsChangeAwaitingItsCheck"/>).
    /// </summary>
    DnsGuardianNotKept = 4,
}

/// <summary>One DNS server as recorded in the change history.</summary>
/// <param name="ServerAddress">The server address as text.</param>
/// <param name="EncryptionConfiguration">How Windows was configured to protect lookups sent to it.</param>
/// <param name="DnsOverHttpsTemplate">The DNS-over-HTTPS address set for it, or null when none was set.</param>
public sealed record RecordedDnsServer(
    string ServerAddress,
    DnsServerEncryptionConfiguration EncryptionConfiguration,
    string? DnsOverHttpsTemplate);

/// <summary>
/// The DNS configuration of one adapter as DNS Guardian last saw it, kept for comparison
/// and for the change history.
/// </summary>
/// <remarks>
/// Configuration only: an adapter, its DNS server addresses and their encryption settings.
/// Never DNS lookups, websites, or the names of networks (PRD section 23). This record is
/// only ever shown and compared. Nothing sets DNS from it.
/// </remarks>
/// <param name="AdapterId">The adapter's interface GUID: its stable identity.</param>
/// <param name="AdapterDisplayName">The connection name at the time, for display only.</param>
/// <param name="Ipv4Servers">The IPv4 DNS servers, in the order Windows uses them.</param>
/// <param name="Ipv6Servers">The IPv6 DNS servers, in order, without the Windows placeholder addresses.</param>
/// <param name="Ipv4DnsServerSource">Whether the IPv4 servers were set manually or supplied by the network.</param>
/// <param name="Ipv6DnsServerSource">Whether the IPv6 servers were set manually or supplied by the network.</param>
public sealed record RecordedAdapterDnsConfiguration(
    Guid AdapterId,
    string AdapterDisplayName,
    IReadOnlyList<RecordedDnsServer> Ipv4Servers,
    IReadOnlyList<RecordedDnsServer> Ipv6Servers,
    DnsServerSource Ipv4DnsServerSource,
    DnsServerSource Ipv6DnsServerSource)
{
    /// <summary>The longest text kept for a name or a DNS-over-HTTPS address.</summary>
    public const int MaximumTextLength = 512;

    /// <summary>
    /// True when the adapter was a VPN or virtual network when this was recorded. A DNS
    /// server at a private address on such an adapter is the far end of the tunnel, not
    /// the person's router, and History must not call it that. False in entries recorded
    /// before this was kept. Not part of what is compared: it is not a DNS setting.
    /// </summary>
    public bool IsVpnOrVirtualNetwork { get; init; }

    /// <summary>
    /// A digest (<see cref="Connectivity.NetworkNameDigest"/>) of the Wi-Fi network the
    /// adapter was on, or null for a wired adapter, when Windows gave no name, and in
    /// entries recorded before this was kept. It tells moving to another network from
    /// changing settings: Quad9 is set for one Wi-Fi network, so the adapter's reading
    /// differs between networks without anyone having changed a setting. Never the name.
    /// </summary>
    public string? NetworkNameDigest { get; init; }

    /// <summary>
    /// True when both records name a network and it is not the same one: the adapter moved
    /// to another network. Its different reading is then the network's, not a change.
    /// </summary>
    public bool IsOnAnotherNetworkThan(RecordedAdapterDnsConfiguration previous)
    {
        ArgumentNullException.ThrowIfNull(previous);

        return NetworkNameDigest is not null
            && previous.NetworkNameDigest is not null
            && NetworkNameDigest != previous.NetworkNameDigest;
    }

    /// <summary>True when the adapter has at least one DNS server.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasDnsServers => Ipv4Servers.Count > 0 || Ipv6Servers.Count > 0;

    /// <summary>Records what was observed for one adapter.</summary>
    public static RecordedAdapterDnsConfiguration FromObservedAdapter(ObservedNetworkAdapter observedAdapter)
    {
        ArgumentNullException.ThrowIfNull(observedAdapter);

        return new RecordedAdapterDnsConfiguration(
            observedAdapter.Configuration.AdapterId,
            Truncate(observedAdapter.Configuration.AdapterDisplayName),
            RecordServers(observedAdapter, AddressFamily.InterNetwork),
            RecordServers(observedAdapter, AddressFamily.InterNetworkV6),
            observedAdapter.Configuration.Ipv4DnsServerSource,
            observedAdapter.Configuration.Ipv6DnsServerSource)
        {
            IsVpnOrVirtualNetwork = observedAdapter.Assessment.Category is Adapters.AdapterCategory.VpnOrTunnel or Adapters.AdapterCategory.Virtual,
            NetworkNameDigest = observedAdapter.Assessment.Category == Adapters.AdapterCategory.PhysicalWifi ? observedAdapter.NetworkNameDigest : null,
        };
    }

    /// <summary>
    /// True when the other record has the same DNS servers, encryption settings and
    /// sources. The connection name is not part of the DNS configuration. A source Windows
    /// could not report is not counted as a difference, because it says nothing either way.
    /// </summary>
    public bool HasSameDnsConfigurationAs(RecordedAdapterDnsConfiguration other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return Ipv4Servers.SequenceEqual(other.Ipv4Servers)
            && Ipv6Servers.SequenceEqual(other.Ipv6Servers)
            && !IsSourceDifferent(Ipv4DnsServerSource, other.Ipv4DnsServerSource)
            && !IsSourceDifferent(Ipv6DnsServerSource, other.Ipv6DnsServerSource);
    }

    /// <summary>Compares every member, including the server lists item by item.</summary>
    public bool Equals(RecordedAdapterDnsConfiguration? other)
    {
        return other is not null
            && AdapterId == other.AdapterId
            && AdapterDisplayName == other.AdapterDisplayName
            && Ipv4Servers.SequenceEqual(other.Ipv4Servers)
            && Ipv6Servers.SequenceEqual(other.Ipv6Servers)
            && Ipv4DnsServerSource == other.Ipv4DnsServerSource
            && Ipv6DnsServerSource == other.Ipv6DnsServerSource
            && NetworkNameDigest == other.NetworkNameDigest;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(AdapterId, AdapterDisplayName, Ipv4Servers.Count, Ipv6Servers.Count, Ipv4DnsServerSource, Ipv6DnsServerSource);
    }

    internal static bool IsSourceDifferent(DnsServerSource firstSource, DnsServerSource secondSource)
    {
        return firstSource != secondSource
            && firstSource != DnsServerSource.Unknown
            && secondSource != DnsServerSource.Unknown;
    }

    private static List<RecordedDnsServer> RecordServers(ObservedNetworkAdapter observedAdapter, AddressFamily addressFamily)
    {
        List<RecordedDnsServer> recordedServers = [];
        foreach (ObservedDnsServer observedServer in observedAdapter.GetDnsServers(addressFamily))
        {
            // The placeholder addresses are not servers anyone configured. Windows adds and
            // removes them by itself, which is not a change worth recording.
            if (observedServer.IsWindowsPlaceholderAddress)
            {
                continue;
            }

            string? dnsOverHttpsTemplate = observedAdapter.Configuration.DnsOverHttpsServerSettings
                .Where(setting => setting.ServerAddress.Equals(observedServer.ServerAddress))
                .Select(setting => setting.DnsOverHttpsTemplate)
                .FirstOrDefault(template => !string.IsNullOrWhiteSpace(template));

            recordedServers.Add(new RecordedDnsServer(
                observedServer.ServerAddress.ToString(),
                observedServer.EncryptionConfiguration,
                dnsOverHttpsTemplate is null ? null : Truncate(dnsOverHttpsTemplate)));
        }

        return recordedServers;
    }

    private static string Truncate(string text)
    {
        return text.Length <= MaximumTextLength ? text : text[..MaximumTextLength];
    }
}

/// <summary>
/// One observed change of an adapter's DNS configuration (PRD section 14B). An entry of the
/// local change history.
/// </summary>
/// <param name="ObservedAtUtc">When DNS Guardian saw the new configuration. The change happened at or before this time.</param>
/// <param name="PreviousConfiguration">What the adapter had when last seen, or null for an adapter DNS Guardian had not seen before.</param>
/// <param name="NewConfiguration">What the adapter has now. Carries the adapter's identity and name.</param>
/// <param name="Trigger">Why DNS Guardian looked when it saw the change.</param>
/// <param name="Attribution">What can reliably be said about who made the change.</param>
public sealed record DnsConfigurationChangeEvent(
    DateTimeOffset ObservedAtUtc,
    RecordedAdapterDnsConfiguration? PreviousConfiguration,
    RecordedAdapterDnsConfiguration NewConfiguration,
    ObservationTrigger Trigger,
    DnsChangeAttribution Attribution)
{
    /// <summary>The identity that stands for "the rule for every name" in an entry about it. It is no adapter's.</summary>
    public static readonly Guid RuleForEveryNameId = Guid.Parse("52756c65-466f-7245-7665-72794e616d65");

    /// <summary>The identity that stands for "name-resolution rules for particular names" in an entry about them. It is no adapter's.</summary>
    public static readonly Guid RulesForSomeNamesId = Guid.Parse("52756c65-7346-6f72-536f-6d654e616d65");

    /// <summary>What such an entry has in place of a connection's name: the heading these rules have on Details.</summary>
    public const string RulesForSomeNamesTitle = "Name-resolution rules";

    /// <summary>The longest note kept.</summary>
    public const int MaximumRuleNoteLength = 512;

    /// <summary>
    /// Set for an entry that is not about an adapter but about the name-resolution rule
    /// for every name: what happened, in the words of the notification (request 12).
    /// Also set, as what the row says, for an entry about a VPN asked for some names
    /// and for one about rules for particular names. Null for every other entry. The
    /// DNS servers of the rule for every name stand where an adapter's would. The
    /// origin of such a change is always unknown: which program sets a rule is not
    /// known and never guessed.
    /// </summary>
    public string? RuleNote { get; init; }

    /// <summary>
    /// Set, with <see cref="RuleNote"/>, for an entry about a VPN or virtual network
    /// that started or stopped being asked for some names: how many names the rules
    /// send to it now, 0 when it stopped. Null for every other entry. The names
    /// themselves are never kept.
    /// </summary>
    public int? NumberOfNamesAskedFor { get; init; }

    /// <summary>
    /// Set, with <see cref="RuleNote"/>, for an entry about name-resolution rules for
    /// particular names that lead to no VPN (owner, 2026-12-11): the rules that were
    /// not there at the reading before, each with its names and DNS servers. Empty for
    /// every other entry.
    /// </summary>
    public IReadOnlyList<RecordedNameResolutionRule> RulesThatAppeared { get; init; } = [];

    /// <summary>The rules that were there at the reading before and are gone, each with its names and DNS servers.</summary>
    public IReadOnlyList<RecordedNameResolutionRule> RulesThatAreGone { get; init; } = [];

    /// <summary>True for an entry about name-resolution rules for particular names.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsAboutRulesForSomeNames => RulesThatAppeared.Count > 0 || RulesThatAreGone.Count > 0;

    /// <summary>Compares every member, the lists of rules item by item, so that an entry read back from the file equals the one saved.</summary>
    public bool Equals(DnsConfigurationChangeEvent? other)
    {
        return other is not null
            && ObservedAtUtc == other.ObservedAtUtc
            && Equals(PreviousConfiguration, other.PreviousConfiguration)
            && NewConfiguration.Equals(other.NewConfiguration)
            && Trigger == other.Trigger
            && Attribution == other.Attribution
            && RuleNote == other.RuleNote
            && NumberOfNamesAskedFor == other.NumberOfNamesAskedFor
            && RulesThatAppeared.SequenceEqual(other.RulesThatAppeared)
            && RulesThatAreGone.SequenceEqual(other.RulesThatAreGone);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(ObservedAtUtc, NewConfiguration, Trigger, Attribution, RuleNote, NumberOfNamesAskedFor, RulesThatAppeared.Count, RulesThatAreGone.Count);
    }

    /// <summary>How many names this entry keeps, for the bound on the whole history.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int NumberOfNamesKept => RulesThatAppeared.Sum(rule => rule.Names.Count) + RulesThatAreGone.Sum(rule => rule.Names.Count);

    /// <summary>
    /// Compares the name-resolution rules for particular names now with those last
    /// seen and gives the history entry for those that appeared and those that are
    /// gone, or null when there is neither (owner, 2026-12-11).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A rule is recorded with its names and DNS servers only when those servers are
    /// not reached through a VPN or virtual network; the rest have the entry "is now
    /// asked for some names", which holds a count. A rule that is still there and only
    /// changed which adapter reaches its servers neither appeared nor is gone.
    /// </para>
    /// <para>
    /// This only records: no notification is raised for it, the state does not follow
    /// from it, and finding a change never causes one. Who made a rule is not known.
    /// </para>
    /// </remarks>
    /// <param name="rememberedBefore">The rules at the reading before.</param>
    /// <param name="rememberedNow">The rules now (<see cref="RememberedNameResolutionRule.From"/>).</param>
    /// <param name="observation">What Windows reports now: the time and why it was read.</param>
    public static DnsConfigurationChangeEvent? ForRulesForSomeNames(
        IReadOnlyList<RememberedNameResolutionRule> rememberedBefore,
        IReadOnlyList<RememberedNameResolutionRule> rememberedNow,
        DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(rememberedBefore);
        ArgumentNullException.ThrowIfNull(rememberedNow);
        ArgumentNullException.ThrowIfNull(observation);

        HashSet<string> keysBefore = rememberedBefore.Select(rule => rule.ContentKey).ToHashSet(StringComparer.Ordinal);
        HashSet<string> keysNow = rememberedNow.Select(rule => rule.ContentKey).ToHashSet(StringComparer.Ordinal);
        List<RecordedNameResolutionRule> appeared = rememberedNow
            .Where(rule => rule.Content is not null && !keysBefore.Contains(rule.ContentKey))
            .Select(rule => rule.Content!)
            .ToList();
        List<RecordedNameResolutionRule> gone = rememberedBefore
            .Where(rule => rule.Content is not null && !keysNow.Contains(rule.ContentKey))
            .Select(rule => rule.Content!)
            .ToList();
        if (appeared.Count == 0 && gone.Count == 0)
        {
            return null;
        }

        // No DNS server stands where an adapter's would: the rules carry their own.
        // The same record before and after, so that an entry found at the first
        // reading after the start says it came about while the app was not running.
        RecordedAdapterDnsConfiguration rulesInPlaceOfAConnection = new(
            RulesForSomeNamesId,
            RulesForSomeNamesTitle,
            [],
            [],
            DnsServerSource.Unknown,
            DnsServerSource.Unknown);
        return new DnsConfigurationChangeEvent(
            observation.ObservedAtUtc,
            rulesInPlaceOfAConnection,
            rulesInPlaceOfAConnection,
            observation.Trigger,
            DnsChangeAttribution.Unknown)
        {
            RuleNote = DescribeRulesForSomeNames(appeared, gone),
            RulesThatAppeared = appeared,
            RulesThatAreGone = gone,
        };
    }

    /// <summary>
    /// What the entry says: of one rule, its names and where it sends them; of several,
    /// how many. The opened row lists every rule.
    /// </summary>
    public static string DescribeRulesForSomeNames(IReadOnlyList<RecordedNameResolutionRule> appeared, IReadOnlyList<RecordedNameResolutionRule> gone)
    {
        ArgumentNullException.ThrowIfNull(appeared);
        ArgumentNullException.ThrowIfNull(gone);

        if (appeared.Count == 1 && gone.Count == 0)
        {
            return $"A rule on this PC now sends lookups of {appeared[0].DescribeNamesInASentence()} to {appeared[0].DescribeWhereItSendsLookups()}. DNS Guardian did not set it.";
        }

        if (appeared.Count == 0 && gone.Count == 1)
        {
            return $"The rule that sent lookups of {gone[0].DescribeNamesInASentence()} to {gone[0].DescribeWhereItSendsLookups()} is gone.";
        }

        if (gone.Count == 0)
        {
            return $"{appeared.Count} rules for particular names appeared on this PC. DNS Guardian did not set them.";
        }

        if (appeared.Count == 0)
        {
            return $"{gone.Count} rules for particular names are gone.";
        }

        string rulesThatAppeared = appeared.Count == 1 ? "1 rule for particular names appeared" : $"{appeared.Count} rules for particular names appeared";
        string rulesThatAreGone = gone.Count == 1 ? "1 is gone" : $"{gone.Count} are gone";
        return $"{rulesThatAppeared} on this PC and {rulesThatAreGone}. DNS Guardian did not set them.";
    }

    /// <summary>
    /// Compares the rule for every name now with what was last seen and gives the
    /// history entry for its appearing, changing or going, or null when it is as before.
    /// This only records. Finding a change never causes one.
    /// </summary>
    /// <param name="serversBefore">The rule's DNS servers as last seen, joined with "|", or null when there was no such rule.</param>
    /// <param name="whereItSentBefore">Where it sent lookups then, in Home's words, or null.</param>
    /// <param name="observation">What Windows reports now.</param>
    public static DnsConfigurationChangeEvent? ForRuleForEveryName(string? serversBefore, string? whereItSentBefore, DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        NameResolutionRule? ruleNow = observation.RuleForEveryNameNotThroughAVpn;
        string? serversNow = ComposeRuleServersKey(ruleNow);
        if (string.Equals(serversBefore, serversNow, StringComparison.Ordinal))
        {
            return null;
        }

        string note = ruleNow is null ? DescribeRuleGone(whereItSentBefore)
            : serversBefore is null ? DescribeRuleAppeared(ruleNow.DescribeWhereItSendsLookups())
            : DescribeRuleChanged(ruleNow.DescribeWhereItSendsLookups());

        return new DnsConfigurationChangeEvent(
            observation.ObservedAtUtc,
            serversBefore is null ? null : RecordRuleServers(serversBefore.Split('|')),
            RecordRuleServers(ruleNow?.DnsServers.Select(serverAddress => serverAddress.ToString()) ?? []),
            observation.Trigger,
            DnsChangeAttribution.Unknown)
        {
            RuleNote = note,
        };
    }

    /// <summary>
    /// Compares which VPNs or virtual networks name-resolution rules send some names to
    /// with what was last seen, and gives a history entry for each that started or
    /// stopped being asked (owner, 2026-12-10). The entry holds the adapter's name and
    /// how many names, never a name itself, and no DNS server. This only records: no
    /// notification is raised for it, and finding a change never causes one.
    /// </summary>
    /// <param name="askedBefore">Those asked for some names at the observation before.</param>
    /// <param name="observation">What Windows reports now.</param>
    public static IReadOnlyList<DnsConfigurationChangeEvent> ForVpnsAskedForSomeNames(IReadOnlyList<VpnAskedForSomeNames> askedBefore, DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(askedBefore);
        ArgumentNullException.ThrowIfNull(observation);

        IReadOnlyList<VpnAskedForSomeNames> askedNow = VpnAskedForSomeNames.From(observation);
        List<DnsConfigurationChangeEvent> entries = [];
        foreach (VpnAskedForSomeNames started in askedNow.Where(now => askedBefore.All(before => before.AdapterId != now.AdapterId)))
        {
            string names = started.NumberOfNames == 1 ? "1 name" : $"{started.NumberOfNames} names";
            entries.Add(CreateEntryAboutSomeNames(started, observation, $"{Quote(started.AdapterName)} is now asked for {names} by name-resolution rules."));
        }

        foreach (VpnAskedForSomeNames stopped in askedBefore.Where(before => askedNow.All(now => now.AdapterId != before.AdapterId)))
        {
            entries.Add(CreateEntryAboutSomeNames(stopped with { NumberOfNames = 0 }, observation, $"{Quote(stopped.AdapterName)} is no longer asked for some names by name-resolution rules."));
        }

        return entries;
    }

    private static DnsConfigurationChangeEvent CreateEntryAboutSomeNames(VpnAskedForSomeNames vpn, DnsObservation observation, string note)
    {
        // No DNS server and no name is recorded: the adapter's identity and name only.
        return new DnsConfigurationChangeEvent(
            observation.ObservedAtUtc,
            PreviousConfiguration: null,
            new RecordedAdapterDnsConfiguration(vpn.AdapterId, vpn.AdapterName, [], [], DnsServerSource.Unknown, DnsServerSource.Unknown)
            {
                IsVpnOrVirtualNetwork = true,
            },
            observation.Trigger,
            DnsChangeAttribution.Unknown)
        {
            RuleNote = note,
            NumberOfNamesAskedFor = vpn.NumberOfNames,
        };
    }

    private static string Quote(string text) => '"' + text + '"';

    /// <summary>The rule's DNS servers as one text to compare, or null without a rule.</summary>
    public static string? ComposeRuleServersKey(NameResolutionRule? rule)
    {
        return rule is null ? null : string.Join("|", rule.DnsServers.Take(MaximumRuleServerCount).Select(serverAddress => serverAddress.ToString()));
    }

    /// <summary>What is said when a rule for every name appears.</summary>
    public static string DescribeRuleAppeared(string whereItSends) =>
        $"A rule on this PC now sends every lookup to {whereItSends} first. DNS Guardian did not set it.";

    /// <summary>What is said when its DNS servers change.</summary>
    public static string DescribeRuleChanged(string whereItSends) =>
        $"The rule for every name now sends lookups to {whereItSends}.";

    /// <summary>What is said when it is gone.</summary>
    public static string DescribeRuleGone(string? whereItSent) =>
        whereItSent is null ? "The rule for every name is gone." : $"The rule that sent every lookup to {whereItSent} is gone.";

    private const int MaximumRuleServerCount = 8;

    private static RecordedAdapterDnsConfiguration RecordRuleServers(IEnumerable<string> serverAddresses)
    {
        List<System.Net.IPAddress> addresses = [];
        foreach (string serverAddress in serverAddresses.Take(MaximumRuleServerCount))
        {
            if (System.Net.IPAddress.TryParse(serverAddress, out System.Net.IPAddress? address))
            {
                addresses.Add(address);
            }
        }

        // No encryption setting is read for a rule's servers, so none is recorded.
        List<RecordedDnsServer> Record(AddressFamily family) => addresses
            .Where(address => address.AddressFamily == family)
            .Select(address => new RecordedDnsServer(address.ToString(), DnsServerEncryptionConfiguration.NotConfigured, null))
            .ToList();

        return new RecordedAdapterDnsConfiguration(
            RuleForEveryNameId,
            Home.HomeRuleCard.RuleForEveryNameTitle,
            Record(AddressFamily.InterNetwork),
            Record(AddressFamily.InterNetworkV6),
            DnsServerSource.Unknown,
            DnsServerSource.Unknown);
    }
}

/// <summary>
/// A VPN or virtual network that name-resolution rules send some names to, as it is
/// remembered between observations: which adapter and how many names. Never a name.
/// </summary>
/// <param name="AdapterId">The adapter's interface GUID.</param>
/// <param name="AdapterName">The adapter's name, for the entry written when it stops.</param>
/// <param name="NumberOfNames">How many names the rules send to it.</param>
public sealed record VpnAskedForSomeNames(Guid AdapterId, string AdapterName, int NumberOfNames)
{
    /// <summary>The most remembered. More VPNs at once than this are not expected; the rest are left out.</summary>
    public const int MaximumCount = 16;

    /// <summary>Those that rules send some names to in an observation, whether or not one of them is also asked first.</summary>
    public static IReadOnlyList<VpnAskedForSomeNames> From(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        return observation.VpnOrVirtualNetworksWithACard
            .Select(adapter => new VpnAskedForSomeNames(
                adapter.Configuration.AdapterId,
                adapter.Configuration.AdapterDisplayName,
                observation.GetNamesAskedThrough(adapter).Count))
            .Where(vpn => vpn.NumberOfNames > 0)
            .OrderBy(vpn => vpn.AdapterId)
            .Take(MaximumCount)
            .ToList();
    }
}
