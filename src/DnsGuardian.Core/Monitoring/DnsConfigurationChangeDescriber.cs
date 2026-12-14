using System.Net;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>How the settings a change led to are set up, for the icon of a History row.</summary>
public enum RecordedEncryptionLevel
{
    /// <summary>Every DNS server requires encryption.</summary>
    EncryptionRequired = 0,

    /// <summary>Encrypted, but at least one server allows a fallback to unencrypted DNS.</summary>
    FallbackAllowed = 1,

    /// <summary>At least one server is not set up to be encrypted, or there is no server.</summary>
    NotEncrypted = 2,
}

/// <summary>
/// A connection's DNS servers of one kind in an opened History row: "IPv4 DNS servers"
/// or "IPv6 DNS servers", as Windows Settings names them.
/// </summary>
/// <param name="Label">The kind: "IPv4 DNS servers" or "IPv6 DNS servers".</param>
/// <param name="Text">
/// The addresses of that kind, the provider's name in parentheses when the addresses
/// are a provider's DNS Guardian knows, and how they were set when Windows said, such
/// as "9.9.9.9 and 149.112.112.112 (Quad9) · set on this PC".
/// </param>
public sealed record DnsServersOfOneKind(string Label, string Text);

/// <summary>
/// One row of the History page (owner decision 90): who answered before and after in a
/// few words, and behind it the addresses and settings.
/// </summary>
/// <param name="AnsweredBefore">Who answered lookups before, such as "Your router"; "First seen" for a connection not seen before.</param>
/// <param name="AnswersAfter">Who answers lookups after the change, such as "Quad9".</param>
/// <param name="ConnectionAndOrigin">The connection and what is known of who made the change, such as "Wi-Fi · origin unknown".</param>
/// <param name="LevelAfter">How the settings after the change are set up.</param>
/// <param name="AddressesBefore">The DNS server addresses before, or null for a connection not seen before.</param>
/// <param name="SettingsBefore">Encryption and source before, such as "No encryption · provided by the network", or null.</param>
/// <param name="AddressesAfter">The DNS server addresses after.</param>
/// <param name="SettingsAfter">Encryption and source after.</param>
/// <param name="DnsOverHttpsAddressesBefore">The DNS over HTTPS addresses set before, or null when none was set.</param>
/// <param name="DnsOverHttpsAddressesAfter">The DNS over HTTPS addresses set after, or null when none is set.</param>
public sealed record DnsChangeListRow(
    string AnsweredBefore,
    string AnswersAfter,
    string ConnectionAndOrigin,
    RecordedEncryptionLevel LevelAfter,
    string? AddressesBefore,
    string? SettingsBefore,
    string AddressesAfter,
    string SettingsAfter,
    string? DnsOverHttpsAddressesBefore = null,
    string? DnsOverHttpsAddressesAfter = null)
{
    /// <summary>
    /// The servers before the change by kind (owner, 2026-12-10), shown in place of
    /// <see cref="AddressesBefore"/> when it is not empty. Only a kind that had servers
    /// has an entry. Empty for a row that is not about a connection's server list.
    /// </summary>
    public IReadOnlyList<DnsServersOfOneKind> ServersBefore { get; init; } = [];

    /// <summary>The servers after the change by kind, shown in place of <see cref="AddressesAfter"/> when it is not empty.</summary>
    public IReadOnlyList<DnsServersOfOneKind> ServersAfter { get; init; } = [];

    /// <summary>
    /// What the row says in place of "<c>before</c> → <c>after</c>", or null for an
    /// ordinary change. Set for a change DNS Guardian made and put back.
    /// </summary>
    public string? Headline { get; init; }

    /// <summary>
    /// For a row about name-resolution rules for particular names (owner, 2026-12-11):
    /// every rule that appeared or is gone, shown in the opened row in place of "From"
    /// and "To". Empty for every other row.
    /// </summary>
    public IReadOnlyList<RuleInChangeListRow> Rules { get; init; } = [];

    /// <summary>
    /// True when the row's mark judges nothing: the settings after the change are those
    /// of a VPN or virtual network for which Windows holds no required encryption.
    /// Lookups to its DNS server may be encrypted by the tunnel itself, which DNS
    /// Guardian cannot see, so the row carries the sign for information, as the
    /// connection's card on Home and Details does (owner, 2026-12-10).
    /// </summary>
    public bool IsMarkNeutral { get; init; }

    /// <summary>
    /// The value of the row "Which program" in the opened row, for a change DNS Guardian
    /// did not make; null for its own changes, which need no such row.
    /// </summary>
    public string? WhichProgram { get; init; }

    /// <summary>
    /// What happened, in a sentence or two, shown in the opened row under its own label,
    /// or null. Set for a change that was not kept because the app was ended before its
    /// check: the row's two lines alone would not say why.
    /// </summary>
    public string? WhatHappened { get; init; }

    /// <summary>
    /// The row with its full detail, for a screen reader, which reads the same whether
    /// the row is open or not.
    /// </summary>
    public string SpokenSentence
    {
        get
        {
            // A headline that is a sentence of its own ends with its full stop, and
            // no comma follows it (build 0.1.1147.0 said "… did not set it., Name-…").
            string origin = SayWithCommas(ConnectionAndOrigin);
            // A connection seen for the first time has no "before": "Ethernet, first
            // seen: Your router." It was "First seen to Your router, Ethernet, first
            // seen.", which said "first seen" twice and "to" of nothing.
            string summary = Headline is null
                ? AddressesBefore is null ? $"{origin}: {AnswersAfter}." : $"{AnsweredBefore} to {AnswersAfter}, {origin}."
                : Headline.EndsWith('.') ? $"{Headline} {origin}."
                : $"{Headline}, {origin}.";

            // Rules can have very many names, so the row's own name does not repeat
            // them: the opened row's lines are read one by one instead.
            if (Rules.Count > 0)
            {
                return $"{summary} {SettingsAfter}";
            }

            string before = AddressesBefore is null
                ? string.Empty
                : EndWithOneFullStop($" From {SayServers(ServersBefore, AddressesBefore)}, {SayWithCommas(SettingsBefore ?? string.Empty)}{SayDnsOverHttpsAddresses(DnsOverHttpsAddressesBefore)}");
            string whatHappened = WhatHappened is null ? string.Empty : $" {WhatHappened}";

            // A connection first seen changed from nothing, so its servers are listed
            // plainly: "To IPv4 DNS servers: …" said "to" of nothing (acceptance run on
            // build 0.1.1169.0, point FU). Every other row tells of a change, and keeps
            // "To", also where what was there before is not listed.
            bool isConnectionFirstSeen = Headline is null && AddressesBefore is null;
            string to = isConnectionFirstSeen ? string.Empty : "To ";
            return summary + before + EndWithOneFullStop($" {to}{SayServers(ServersAfter, AddressesAfter)}, {SayWithCommas(SettingsAfter)}{SayDnsOverHttpsAddresses(DnsOverHttpsAddressesAfter)}") + whatHappened;
        }
    }

    /// <summary>Some settings are sentences that end with their own full stop; no second one is added.</summary>
    private static string EndWithOneFullStop(string text)
    {
        return text.EndsWith('.') ? text : $"{text}.";
    }

    /// <summary>The servers by kind when the row has them, as the opened row shows them; otherwise the one text.</summary>
    private static string SayServers(IReadOnlyList<DnsServersOfOneKind> serversByKind, string addresses)
    {
        return serversByKind.Count == 0
            ? addresses
            : string.Join("; ", serversByKind.Select(servers => $"{servers.Label}: {SayWithCommas(servers.Text)}"));
    }

    private static string SayDnsOverHttpsAddresses(string? addresses)
    {
        return addresses is null ? string.Empty : $", {addresses}";
    }

    private static string SayWithCommas(string text)
    {
        return text.Replace(" · ", ", ", StringComparison.Ordinal);
    }
}

/// <summary>
/// One name-resolution rule in an opened History row: whether it appeared or is gone,
/// all of its names, its DNS servers and where Windows kept it.
/// </summary>
/// <param name="Label">"Appeared" or "Gone".</param>
/// <param name="Names">Every name that was kept, and how many were not.</param>
/// <param name="DnsServers">The rule's DNS servers.</param>
/// <param name="WhereItIsSet">Where Windows kept the rule, in Details' words. Never who made it.</param>
public sealed record RuleInChangeListRow(string Label, string Names, string DnsServers, string WhereItIsSet)
{
    /// <summary>What the rule's label is in the opened row when it was not there before.</summary>
    public const string AppearedLabel = "Appeared";

    /// <summary>What the rule's label is in the opened row when it is no longer there.</summary>
    public const string GoneLabel = "Gone";
}

/// <summary>Turns an entry of the change history into plain-language text.</summary>
/// <remarks>
/// Wording rules: the text reports configuration, and says who made a change only as far as
/// DNS Guardian knows. It never names or hints at a program.
/// </remarks>
public static class DnsConfigurationChangeDescriber
{
    /// <summary>Describes what changed, without the time.</summary>
    public static string DescribeChange(DnsConfigurationChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return $"{DescribeWhatChanged(change)} {DescribeAttribution(change.Attribution)}";
    }

    /// <summary>Describes the settings before and after, without saying who made the change.</summary>
    public static string DescribeWhatChanged(DnsConfigurationChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);

        string adapterName = change.NewConfiguration.AdapterDisplayName;
        return change.PreviousConfiguration is null
            ? $"{adapterName}: a connection DNS Guardian had not seen before is using {DescribeConfiguration(change.NewConfiguration)}."
            : $"{adapterName}: DNS changed from {DescribeConfiguration(change.PreviousConfiguration)} to {DescribeConfiguration(change.NewConfiguration)}.";
    }

    /// <summary>
    /// One row of the History page. Who answered is said as on Home: a provider DNS
    /// Guardian knows by name, the router or a server on the network, or not recognized.
    /// The row never says a program made the change.
    /// </summary>
    /// <param name="change">The recorded change.</param>
    /// <param name="recognizedProviders">The providers DNS Guardian knows by name.</param>
    /// <param name="isOrganizationLikely">
    /// True when an organization likely runs this PC. A DNS server at a private address is
    /// then called "a server on your network", not "your router".
    /// </param>
    public static DnsChangeListRow DescribeForList(
        DnsConfigurationChangeEvent change,
        IReadOnlyList<DnsProvider> recognizedProviders,
        bool isOrganizationLikely)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(recognizedProviders);

        // Rules for particular names that lead to no VPN appeared or are gone: the row
        // says so, and opened it lists every rule with all of its names and its DNS
        // servers (owner, 2026-12-11). Its mark judges nothing.
        if (change.IsAboutRulesForSomeNames)
        {
            List<RuleInChangeListRow> rules =
            [
                .. change.RulesThatAppeared.Select(rule => DescribeRuleForList(RuleInChangeListRow.AppearedLabel, rule)),
                .. change.RulesThatAreGone.Select(rule => DescribeRuleForList(RuleInChangeListRow.GoneLabel, rule)),
            ];
            return new DnsChangeListRow(
                AnsweredBefore: string.Empty,
                AnswersAfter: string.Empty,
                $"{change.NewConfiguration.AdapterDisplayName} · {DescribeHowItCameAbout(change)}",
                RecordedEncryptionLevel.NotEncrypted,
                AddressesBefore: null,
                SettingsBefore: null,
                rules.Count == 1 ? "1 rule" : $"{rules.Count} rules",
                "The opened row lists each rule's names and DNS servers.")
            {
                Headline = change.RuleNote,
                IsMarkNeutral = true,
                Rules = rules,

                // A rule is never DNS Guardian's own doing, so the opened row says, as
                // for any change made outside the app, that the program is not known.
                WhichProgram = WhichProgramIsNotKnown,
            };
        }

        // The rule for every name appeared, changed or is gone: the row says so in the
        // notification's words. Its mark judges nothing, and its origin is never known.
        // A VPN that started or stopped being asked for some names: the row says so,
        // with how many names and never one of them. No DNS server is shown for it.
        if (change.RuleNote is not null && change.NumberOfNamesAskedFor is int numberOfNames)
        {
            return new DnsChangeListRow(
                AnsweredBefore: string.Empty,
                AnswersAfter: string.Empty,
                $"{change.NewConfiguration.AdapterDisplayName} · {DescribeHowItCameAbout(change)}",
                RecordedEncryptionLevel.NotEncrypted,
                AddressesBefore: null,
                SettingsBefore: null,
                numberOfNames switch
                {
                    0 => "No names",
                    1 => "1 name",
                    _ => $"{numberOfNames} names",
                },
                "Sent to it by name-resolution rules. Which names is shown on Details, not kept here.")
            {
                Headline = change.RuleNote,
                IsMarkNeutral = true,

                // A rule is never DNS Guardian's own doing, so the opened row says, as
                // for any change made outside the app, that the program is not known.
                WhichProgram = WhichProgramIsNotKnown,
            };
        }

        if (change.RuleNote is not null)
        {
            return new DnsChangeListRow(
                AnsweredBefore: string.Empty,
                AnswersAfter: string.Empty,
                $"{change.NewConfiguration.AdapterDisplayName} · {DescribeHowItCameAbout(change)}",
                RecordedEncryptionLevel.NotEncrypted,
                change.PreviousConfiguration is null ? null : DescribeAddresses(change.PreviousConfiguration),
                change.PreviousConfiguration is null ? null : "The rule's DNS servers",
                DescribeAddresses(change.NewConfiguration),
                change.NewConfiguration.HasDnsServers ? "The rule's DNS servers" : "No rule for every name")
            {
                Headline = change.RuleNote,
                IsMarkNeutral = true,

                // A rule is never DNS Guardian's own doing, so the opened row says, as
                // for any change made outside the app, that the program is not known.
                WhichProgram = WhichProgramIsNotKnown,
            };
        }

        // A change DNS Guardian made and put back: the settings are as before, so the row
        // says what happened in the result card's words, and shows the settings in place.
        if (change.Attribution == DnsChangeAttribution.DnsGuardianPutBack)
        {
            return new DnsChangeListRow(
                AnsweredBefore: string.Empty,
                AnswersAfter: string.Empty,
                $"{change.NewConfiguration.AdapterDisplayName} · put back by DNS Guardian",
                DescribeLevel(change.NewConfiguration),
                AddressesBefore: null,
                SettingsBefore: null,
                DescribeAddresses(change.NewConfiguration),
                DescribeEncryption(change.NewConfiguration),
                DnsOverHttpsAddressesBefore: null,
                DescribeDnsOverHttpsAddresses(change.NewConfiguration))
            {
                Headline = DnsGuardian.Core.DnsChange.DnsChangeCoordinator.ChangeWasUndoneTitle,
                ServersAfter = DescribeServersByKind(change.NewConfiguration, recognizedProviders),
            };
        }

        // A change DNS Guardian made and was ended before it had checked: the row says
        // that it was not kept, and shows the settings found at the next start.
        if (change.Attribution == DnsChangeAttribution.DnsGuardianNotKept)
        {
            return new DnsChangeListRow(
                AnsweredBefore: string.Empty,
                AnswersAfter: string.Empty,
                $"{change.NewConfiguration.AdapterDisplayName} · {NotKeptByDnsGuardian}",
                DescribeLevel(change.NewConfiguration),
                AddressesBefore: null,
                SettingsBefore: null,
                DescribeAddresses(change.NewConfiguration),
                DescribeEncryption(change.NewConfiguration),
                DnsOverHttpsAddressesBefore: null,
                DescribeDnsOverHttpsAddresses(change.NewConfiguration))
            {
                Headline = ChangeWasNotKeptTitle,
                ServersAfter = DescribeServersByKind(change.NewConfiguration, recognizedProviders),
                WhatHappened = DescribeAttribution(change.Attribution),
            };
        }

        string origin = DescribeHowItCameAbout(change);

        return new DnsChangeListRow(
            change.PreviousConfiguration is null ? "First seen" : DescribeWhoAnswers(change.PreviousConfiguration, recognizedProviders, isOrganizationLikely),
            DescribeWhoAnswers(change.NewConfiguration, recognizedProviders, isOrganizationLikely),
            $"{change.NewConfiguration.AdapterDisplayName} · {origin}",
            DescribeLevel(change.NewConfiguration),
            change.PreviousConfiguration is null ? null : DescribeAddresses(change.PreviousConfiguration),
            change.PreviousConfiguration is null ? null : DescribeEncryption(change.PreviousConfiguration),
            DescribeAddresses(change.NewConfiguration),
            DescribeEncryption(change.NewConfiguration),
            change.PreviousConfiguration is null ? null : DescribeDnsOverHttpsAddresses(change.PreviousConfiguration),
            DescribeDnsOverHttpsAddresses(change.NewConfiguration))
        {
            IsMarkNeutral = change.NewConfiguration.IsVpnOrVirtualNetwork
                && DescribeLevel(change.NewConfiguration) != RecordedEncryptionLevel.EncryptionRequired,
            WhichProgram = change.Attribution == DnsChangeAttribution.DnsGuardian ? null : WhichProgramIsNotKnown,
            ServersBefore = change.PreviousConfiguration is null ? [] : DescribeServersByKind(change.PreviousConfiguration, recognizedProviders),
            ServersAfter = DescribeServersByKind(change.NewConfiguration, recognizedProviders),
        };
    }

    private static RuleInChangeListRow DescribeRuleForList(string label, RecordedNameResolutionRule rule)
    {
        return new RuleInChangeListRow(label, rule.DescribeAllNames(), string.Join(", ", rule.DnsServers), rule.DescribeWhereItIsSet());
    }

    /// <summary>
    /// What the opened row says under "Which program" for a change DNS Guardian did not
    /// make. No program is ever named or guessed (AGENTS.md, attribution rule).
    /// </summary>
    public const string WhichProgramIsNotKnown = "Not known. DNS Guardian cannot tell which program changes DNS settings.";

    /// <summary>What is added when the change was found at the first reading after the app started.</summary>
    public const string WhileNotRunning = "while DNS Guardian was not running";

    /// <summary>
    /// Says how a change came about, as far as the connection's settings before and
    /// after show it (request 14): whether the servers are set on this PC or handed out
    /// by the network, and whether DNS Guardian was running. In place of "origin
    /// unknown", which was true of the program but read as if nothing were known.
    /// </summary>
    /// <remarks>
    /// Worked out from what is already recorded; nothing new is read from the PC. "On
    /// this PC" means that a person or a program with administrator rights changed
    /// Windows' setting. It does not say which: no program is named or guessed, and
    /// nothing is inferred from what happened at the same time. Whether a policy set
    /// the servers is not recorded for a connection, so it is never said here.
    /// </remarks>
    public static string DescribeHowItCameAbout(DnsConfigurationChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);

        string how = DescribeKindOfChange(change);

        // Found at the first reading after the start: it happened before DNS Guardian
        // was running. Not said of DNS Guardian's own changes or of a first sighting.
        bool wasFoundAtTheStart = change.Trigger == ObservationTrigger.Startup
            && change.Attribution is DnsChangeAttribution.Unknown or DnsChangeAttribution.NetworkContext
            && change.PreviousConfiguration is not null;
        return wasFoundAtTheStart ? $"{how}, {WhileNotRunning}" : how;
    }

    private static string DescribeKindOfChange(DnsConfigurationChangeEvent change)
    {
        const string howIsNotKnown = "how it changed is not known";
        if (change.Attribution == DnsChangeAttribution.DnsGuardian)
        {
            return "by DNS Guardian, at your request";
        }

        if (change.Attribution == DnsChangeAttribution.DnsGuardianPutBack)
        {
            return "put back by DNS Guardian";
        }

        if (change.Attribution == DnsChangeAttribution.DnsGuardianNotKept)
        {
            return NotKeptByDnsGuardian;
        }

        // The rule for every name: where it is kept is not recorded, and who set it is
        // never known.
        if (change.RuleNote is not null)
        {
            return howIsNotKnown;
        }

        if (change.PreviousConfiguration is null)
        {
            return "first seen";
        }

        RecordedAdapterDnsConfiguration before = change.PreviousConfiguration;
        RecordedAdapterDnsConfiguration after = change.NewConfiguration;
        bool? wereSetOnThisPc = IsSetOnThisPc(before);
        bool? areSetOnThisPc = IsSetOnThisPc(after);
        if (wereSetOnThisPc is null || areSetOnThisPc is null)
        {
            return howIsNotKnown;
        }

        const string outsideDnsGuardian = "on this PC, outside DNS Guardian";
        if (wereSetOnThisPc.Value && !areSetOnThisPc.Value)
        {
            return $"switched to automatic {outsideDnsGuardian}";
        }

        if (!wereSetOnThisPc.Value && areSetOnThisPc.Value)
        {
            return $"set {outsideDnsGuardian}";
        }

        bool areTheAddressesTheSame = GetServers(before).Select(server => server.ServerAddress)
            .SequenceEqual(GetServers(after).Select(server => server.ServerAddress), StringComparer.Ordinal);
        if (areSetOnThisPc.Value)
        {
            return areTheAddressesTheSame
                ? $"encryption setting changed {outsideDnsGuardian}"
                : $"changed {outsideDnsGuardian}";
        }

        // From the network before and after. Different addresses come from the network;
        // the same addresses with another encryption setting are an edit on this PC.
        return areTheAddressesTheSame
            ? $"encryption setting changed {outsideDnsGuardian}"
            : "changed by the network";
    }

    /// <summary>
    /// True when a connection's DNS servers are set on this PC, false when the network
    /// hands them out, null when Windows did not say for a family that has servers.
    /// </summary>
    private static bool? IsSetOnThisPc(RecordedAdapterDnsConfiguration configuration)
    {
        List<DnsConfiguration.DnsServerSource> sources = [];
        if (configuration.Ipv4Servers.Count > 0 || configuration.Ipv6Servers.Count == 0)
        {
            sources.Add(configuration.Ipv4DnsServerSource);
        }

        if (configuration.Ipv6Servers.Count > 0)
        {
            sources.Add(configuration.Ipv6DnsServerSource);
        }

        if (sources.Contains(DnsConfiguration.DnsServerSource.ManuallyConfigured))
        {
            return true;
        }

        return sources.All(source => source == DnsConfiguration.DnsServerSource.AutomaticFromNetwork) ? false : null;
    }

    /// <summary>What a History row says in place of "before → after" for a change that was not kept.</summary>
    public const string ChangeWasNotKeptTitle = "The change was not kept";

    private const string NotKeptByDnsGuardian = "not kept, DNS Guardian was ended before its check";

    /// <summary>Says what is known about who made a change.</summary>
    public static string DescribeAttribution(DnsChangeAttribution attribution)
    {
        return attribution switch
        {
            DnsChangeAttribution.DnsGuardian =>
                "Changed by DNS Guardian, at your request.",
            DnsChangeAttribution.NetworkContext =>
                "The network supplied different DNS servers, as happens when you join another network.",
            DnsChangeAttribution.DnsGuardianPutBack =>
                "DNS Guardian made a change at your request and put the previous settings back.",
            DnsChangeAttribution.DnsGuardianNotKept =>
                "DNS Guardian made a change at your request and was ended before it could check that the Internet still works. The change is not in place: these are the settings found when DNS Guardian next started.",
            _ =>
                "What made this change is not known. Windows does not tell apps which program changes DNS settings.",
        };
    }

    private static List<RecordedDnsServer> GetServers(RecordedAdapterDnsConfiguration configuration)
    {
        return [.. configuration.Ipv4Servers, .. configuration.Ipv6Servers];
    }

    private static string DescribeWhoAnswers(
        RecordedAdapterDnsConfiguration configuration,
        IReadOnlyList<DnsProvider> recognizedProviders,
        bool isOrganizationLikely)
    {
        List<RecordedDnsServer> servers = GetServers(configuration);
        if (servers.Count == 0)
        {
            return "No DNS servers";
        }

        List<string> labels = [];
        bool isAnyServerOnTheLocalNetwork = false;
        bool isAnyServerNotRecognized = false;
        bool isAnyServerOfAVpnOrVirtualNetwork = false;
        foreach (RecordedDnsServer server in servers)
        {
            // The history file can be edited by any program running as the user, so an
            // address that does not parse is simply not recognized.
            bool isAddress = IPAddress.TryParse(server.ServerAddress, out IPAddress? serverAddress);
            string? providerName = isAddress
                ? recognizedProviders.FirstOrDefault(provider => provider.ServerAddresses.Contains(serverAddress!))?.ProviderName
                : null;

            if (providerName is not null)
            {
                if (!labels.Contains(providerName, StringComparer.Ordinal))
                {
                    labels.Add(providerName);
                }
            }
            else if (configuration.IsVpnOrVirtualNetwork)
            {
                // Whatever a VPN or virtual network uses that is not a provider known by
                // name is its own DNS, in the words Home and Details use. A private
                // address there is the far end of the tunnel, not the person's router.
                isAnyServerOfAVpnOrVirtualNetwork = true;
            }
            else if (isAddress && DnsExplainer.IsLocalNetworkAddress(serverAddress!))
            {
                isAnyServerOnTheLocalNetwork = true;
            }
            else
            {
                isAnyServerNotRecognized = true;
            }
        }

        if (isAnyServerOnTheLocalNetwork)
        {
            labels.Add(isOrganizationLikely ? "a server on your network" : "your router");
        }

        if (isAnyServerNotRecognized)
        {
            labels.Add(labels.Count == 0 ? "Not recognized" : "a server that is not recognized");
        }

        if (isAnyServerOfAVpnOrVirtualNetwork)
        {
            labels.Add("its own DNS");
        }

        string joined = labels.Count <= 2
            ? string.Join(" and ", labels)
            : string.Join(", ", labels.Take(labels.Count - 1)) + " and " + labels[^1];
        return char.ToUpperInvariant(joined[0]) + joined[1..];
    }

    private static RecordedEncryptionLevel DescribeLevel(RecordedAdapterDnsConfiguration configuration)
    {
        List<RecordedDnsServer> servers = GetServers(configuration);
        if (servers.Count == 0 || servers.Any(server => server.EncryptionConfiguration is not (DnsServerEncryptionConfiguration.DnsOverHttpsRequired or DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback)))
        {
            return RecordedEncryptionLevel.NotEncrypted;
        }

        return servers.Any(server => server.EncryptionConfiguration == DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback)
            ? RecordedEncryptionLevel.FallbackAllowed
            : RecordedEncryptionLevel.EncryptionRequired;
    }

    private static string DescribeAddresses(RecordedAdapterDnsConfiguration configuration)
    {
        List<string> addresses = GetServers(configuration).Select(server => server.ServerAddress).ToList();
        return addresses.Count switch
        {
            0 => "No DNS servers",
            <= 2 => string.Join(" and ", addresses),
            _ => string.Join(", ", addresses.Take(addresses.Count - 1)) + " and " + addresses[^1],
        };
    }

    /// <summary>
    /// The DNS over HTTPS addresses a configuration held, each once, or null when it held
    /// none. Kept visible for a past entry because it is the evidence when something
    /// changes DNS to an encrypted server nobody recognizes.
    /// </summary>
    private static string? DescribeDnsOverHttpsAddresses(RecordedAdapterDnsConfiguration configuration)
    {
        List<string> addresses = GetServers(configuration)
            .Select(server => server.DnsOverHttpsTemplate)
            .OfType<string>()
            .Where(address => address.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return addresses.Count == 0 ? null : string.Join(", ", addresses);
    }

    /// <summary>
    /// The encryption setting and where the servers come from. When the servers differ,
    /// each setting is named, weakest first, so that the weakest is not hidden.
    /// </summary>
    /// <summary>
    /// The encryption settings of a configuration's servers. How the servers were set
    /// is said with each kind's addresses (<see cref="DescribeServersByKind"/>), since
    /// IPv4 and IPv6 can be set differently.
    /// </summary>
    private static string DescribeEncryption(RecordedAdapterDnsConfiguration configuration)
    {
        List<RecordedDnsServer> servers = GetServers(configuration);
        if (servers.Count == 0)
        {
            return "Nothing to encrypt";
        }

        List<string> encryptionSettings = servers
            .Select(server => server.EncryptionConfiguration)
            .Distinct()
            .OrderBy(encryption => encryption switch
            {
                DnsServerEncryptionConfiguration.DnsOverHttpsRequired => 2,
                DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback => 1,
                _ => 0,
            })
            .Select(encryption => encryption switch
            {
                DnsServerEncryptionConfiguration.DnsOverHttpsRequired => "DNS over HTTPS required",
                DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback => "DNS over HTTPS, unencrypted fallback allowed",
                DnsServerEncryptionConfiguration.NotConfigured => "No encryption",
                _ => "Encryption not confirmed",
            })
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return encryptionSettings.Count == 1
            ? encryptionSettings[0]
            : "Servers differ: " + string.Join(", ", encryptionSettings).ToLowerInvariant().Replace("dns over https", "DNS over HTTPS", StringComparison.Ordinal);
    }

    /// <summary>
    /// A configuration's servers by kind, as Windows Settings lists them: each kind's
    /// addresses, the provider's name in parentheses when the addresses are a
    /// provider's DNS Guardian knows, and how they were set when Windows said. A kind
    /// without servers has no entry.
    /// </summary>
    private static List<DnsServersOfOneKind> DescribeServersByKind(RecordedAdapterDnsConfiguration configuration, IReadOnlyList<DnsProvider> recognizedProviders)
    {
        List<DnsServersOfOneKind> serversByKind = [];
        foreach ((string label, IReadOnlyList<RecordedDnsServer> servers, DnsServerSource source) in new[]
        {
            ("IPv4 DNS servers", configuration.Ipv4Servers, configuration.Ipv4DnsServerSource),
            ("IPv6 DNS servers", configuration.Ipv6Servers, configuration.Ipv6DnsServerSource),
        })
        {
            if (servers.Count == 0)
            {
                continue;
            }

            List<string> addresses = servers.Select(server => server.ServerAddress).ToList();
            string addressList = addresses.Count <= 2
                ? string.Join(" and ", addresses)
                : string.Join(", ", addresses.Take(addresses.Count - 1)) + " and " + addresses[^1];

            // An address that does not parse belongs to no provider.
            List<string> providerNames = addresses
                .Select(address => IPAddress.TryParse(address, out IPAddress? parsedAddress)
                    ? recognizedProviders.FirstOrDefault(provider => provider.ServerAddresses.Contains(parsedAddress))?.ProviderName
                    : null)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .ToList();
            string provider = providerNames.Count > 0 ? $" ({string.Join(" and ", providerNames)})" : string.Empty;
            string howSet = source switch
            {
                DnsServerSource.ManuallyConfigured => " · set on this PC",
                DnsServerSource.AutomaticFromNetwork => " · provided by the network",
                _ => string.Empty,
            };
            serversByKind.Add(new DnsServersOfOneKind(label, $"{addressList}{provider}{howSet}"));
        }

        return serversByKind;
    }

    private static string DescribeConfiguration(RecordedAdapterDnsConfiguration configuration)
    {
        List<RecordedDnsServer> servers = [.. configuration.Ipv4Servers, .. configuration.Ipv6Servers];
        if (servers.Count == 0)
        {
            return "no DNS servers";
        }

        string serverList = string.Join(", ", servers.Select(DescribeServer));

        // The source is given only when it is the same for every server listed.
        List<DnsServerSource> sources = [];
        if (configuration.Ipv4Servers.Count > 0)
        {
            sources.Add(configuration.Ipv4DnsServerSource);
        }

        if (configuration.Ipv6Servers.Count > 0)
        {
            sources.Add(configuration.Ipv6DnsServerSource);
        }

        string source = sources.Distinct().ToList() switch
        {
            [DnsServerSource.ManuallyConfigured] => ", set manually on this PC",
            [DnsServerSource.AutomaticFromNetwork] => ", provided by the network",
            _ => string.Empty,
        };

        return serverList + source;
    }

    private static string DescribeServer(RecordedDnsServer server)
    {
        string encryption = DnsObservationDescriber.DescribeEncryption(server.EncryptionConfiguration);
        return server.DnsOverHttpsTemplate is null
            ? $"{server.ServerAddress} ({encryption})"
            : $"{server.ServerAddress} ({encryption}, {server.DnsOverHttpsTemplate})";
    }
}
