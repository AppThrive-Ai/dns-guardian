using System.Net;

namespace DnsGuardian.Core.Observation;

/// <summary>
/// One rule of Windows' Name Resolution Policy Table that is in effect: names, and the
/// DNS servers Windows sends lookups for those names to.
/// </summary>
/// <remarks>
/// <para>
/// Windows consults these rules before anything else: a name that matches a rule goes to
/// the rule's servers, whatever the connections' own DNS servers are. A VPN often adds
/// such rules for its own names in place of DNS servers on its adapter.
/// </para>
/// <para>
/// The names are settings on this PC, not lookups: they say nothing about what was looked
/// up. They are shown in the window and never put in a notification. The names and DNS
/// servers of a rule for particular names that leads to no VPN are kept in History when
/// the rule appears or goes (owner, 2026-12-11); those of a rule that leads to a VPN or
/// virtual network are never kept (docs/privacy.md).
/// </para>
/// </remarks>
/// <param name="Names">The names the rule is for, as Windows holds them: a suffix such as ".example.net", or "." for every name.</param>
/// <param name="DnsServers">The DNS servers the rule sends those names to. Empty for a rule that sets something else.</param>
/// <param name="AdapterIdThatReachesItsServers">
/// The adapter Windows would use to reach the rule's first DNS server, as Windows itself
/// answers, or null when Windows gave no usable answer. This ties a rule to a connection.
/// </param>
public sealed record NameResolutionRule(
    IReadOnlyList<string> Names,
    IReadOnlyList<IPAddress> DnsServers,
    Guid? AdapterIdThatReachesItsServers)
{
    /// <summary>The name that stands for every name.</summary>
    public const string EveryName = ".";

    /// <summary>True when the rule is for every name, not for particular ones.</summary>
    public bool AppliesToEveryName => Names.Contains(EveryName, StringComparer.Ordinal);

    /// <summary>
    /// True when the rule comes from the place Windows keeps rules set by policy, false
    /// when from the place it keeps rules set on this PC. This is where the rule is
    /// kept, not who made it: which program set a rule is not known and never guessed.
    /// </summary>
    public bool IsSetByPolicy { get; init; }

    /// <summary>
    /// The label at the start of the name under which Windows stores rules it makes for
    /// its own use, as seen on Windows 11 build 26300: a rule that sends lookups for one
    /// of Windows Update's hosts to another DNS server, stored as
    /// <c>DNS_RESILIENCY_fe3cr.delivery.mp.microsoft.com</c> on a PC where nobody had set a rule.
    /// </summary>
    public const string WindowsOwnRuleLabel = "DNS_RESILIENCY";

    /// <summary>
    /// True when the rule is stored under a name that starts with <see cref="WindowsOwnRuleLabel"/>.
    /// </summary>
    /// <remarks>
    /// RISK DECISION (owner, 2026-12-11): this is a label, not proof of who made the
    /// rule. Any program with administrator rights can store a rule under such a name,
    /// so the app never says Windows made it; it says what the rule is named. The label
    /// decides two things only: the rule's own description on Details, and that such a
    /// rule alone is not taken for a sign of a VPN or an organization
    /// (<see cref="IsWindowsOwnByItsName"/>). It never decides the state, never who is
    /// said to have changed DNS, and never leads to a change. Only this yes or no is
    /// kept of the stored name, also in History.
    /// </remarks>
    public bool IsStoredUnderWindowsOwnLabel { get; init; }

    /// <summary>
    /// True for a rule that is not counted as a sign of a VPN or an organization: one
    /// stored on this PC under Windows' own label, for particular names. A rule for
    /// every name, and a rule set by policy, always count, whatever they are named.
    /// </summary>
    public bool IsWindowsOwnByItsName => IsStoredUnderWindowsOwnLabel && !IsSetByPolicy && !AppliesToEveryName;

    /// <summary>Whether a rule's stored name starts with Windows' own label, followed by an underscore.</summary>
    /// <param name="storedRuleName">The name the rule is stored under.</param>
    public static bool IsWindowsOwnRuleName(string? storedRuleName)
    {
        return storedRuleName is not null
            && storedRuleName.StartsWith(WindowsOwnRuleLabel + "_", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Where the rule sends lookups, in the words Home uses: "a program on this PC
    /// (127.0.0.1)" for a loopback address, otherwise the address, and "and 2 more"
    /// for further servers.
    /// </summary>
    public string DescribeWhereItSendsLookups() => DescribeWhereLookupsAreSent(DnsServers);

    /// <summary>The same for a list of DNS servers, so that History says it of a rule that is gone in the same words.</summary>
    /// <param name="dnsServers">The rule's DNS servers, in order.</param>
    public static string DescribeWhereLookupsAreSent(IReadOnlyList<IPAddress> dnsServers)
    {
        ArgumentNullException.ThrowIfNull(dnsServers);

        if (dnsServers.Count == 0)
        {
            return "no DNS server";
        }

        IPAddress first = dnsServers[0];
        string where = IPAddress.IsLoopback(first) ? $"a program on this PC ({first})" : first.ToString();
        return dnsServers.Count == 1 ? where : $"{where} and {dnsServers.Count - 1} more";
    }

    /// <summary>
    /// Where a rule is kept, in the words Details and History share: by policy, on this
    /// PC, or on this PC under Windows' own label. Where it is kept, never who made it.
    /// </summary>
    /// <param name="isSetByPolicy">True for a rule from the place Windows keeps rules set by policy.</param>
    /// <param name="isWindowsOwnByItsName">True for a rule on this PC, for particular names, stored under Windows' own label.</param>
    public static string DescribeWhereItIsSet(bool isSetByPolicy, bool isWindowsOwnByItsName)
    {
        return isWindowsOwnByItsName
            ? $"Set on this PC under a name Windows gives rules it makes for its own use ({WindowsOwnRuleLabel})"
            : isSetByPolicy ? "Set by policy" : "Set on this PC";
    }
}
