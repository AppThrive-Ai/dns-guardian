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
/// up. They are shown in the window and nowhere else. They are never written to the
/// history file and never put in a notification (docs/privacy.md).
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
    /// Where the rule sends lookups, in the words Home uses: "a program on this PC
    /// (127.0.0.1)" for a loopback address, otherwise the address, and "and 2 more"
    /// for further servers.
    /// </summary>
    public string DescribeWhereItSendsLookups()
    {
        if (DnsServers.Count == 0)
        {
            return "no DNS server";
        }

        IPAddress first = DnsServers[0];
        string where = IPAddress.IsLoopback(first) ? $"a program on this PC ({first})" : first.ToString();
        return DnsServers.Count == 1 ? where : $"{where} and {DnsServers.Count - 1} more";
    }
}
