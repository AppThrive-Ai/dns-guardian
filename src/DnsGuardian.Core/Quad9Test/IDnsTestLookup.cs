using System.Net;

namespace DnsGuardian.Core.Quad9Test;

/// <summary>
/// The names DNS Guardian may ask Windows to look up for the test "Ask Quad9". There is
/// no way to pass any other name: nothing a person types and nothing read from the PC
/// can become a lookup (request 11, part A).
/// </summary>
public enum FixedTestLookupName
{
    /// <summary>
    /// Quad9's documented test name, <c>proto.on.quad9.net.</c>: only Quad9 answers it,
    /// with a text that says how the lookup reached Quad9.
    /// </summary>
    Quad9ProtocolTest = 0,

    /// <summary>
    /// Akamai's public name <c>whoami.ds.akahelp.net.</c>: its server answers with the
    /// address of the DNS service that asked it.
    /// </summary>
    AkamaiWhoAsked = 1,
}

/// <summary>How a test lookup ended.</summary>
public enum DnsTestLookupOutcome
{
    /// <summary>No reply within the time limit, or an error. Nothing can be said.</summary>
    NoReply = 0,

    /// <summary>A DNS service replied that the name does not exist, or has no such record.</summary>
    NameDoesNotExist = 1,

    /// <summary>A DNS service replied with text records.</summary>
    Answered = 2,
}

/// <summary>The reply to a test lookup.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Records">The text records of the reply, each with its strings in order. Empty unless <paramref name="Outcome"/> is <see cref="DnsTestLookupOutcome.Answered"/>.</param>
public sealed record DnsTestLookupResult(DnsTestLookupOutcome Outcome, IReadOnlyList<IReadOnlyList<string>> Records)
{
    /// <summary>The result when nothing can be said.</summary>
    public static DnsTestLookupResult NoReply { get; } = new(DnsTestLookupOutcome.NoReply, []);
}

/// <summary>
/// Asks Windows to make the lookups of the test "Ask Quad9", through its normal resolver.
/// </summary>
/// <remarks>
/// <para>
/// A real operating-system boundary, and a network contact (docs/privacy.md, "Every
/// network contact DNS Guardian makes"). Windows makes each lookup exactly as it would
/// for any program: name-resolution rules first, then the connection asked first. The
/// app never sends a lookup to a server it picks. Windows' cache is bypassed, so each
/// test is a fresh lookup. No retry.
/// </para>
/// <para>
/// PRIVACY: for <see cref="FixedTestLookupName.AkamaiWhoAsked"/> an implementation
/// returns only the record labelled <c>ns</c>, the address of the DNS service that
/// asked. The records labelled <c>ecs</c> and <c>ip</c> describe the person's own
/// network: they are discarded unread, never returned, kept or logged.
/// </para>
/// </remarks>
public interface IDnsTestLookup
{
    /// <summary>
    /// Looks up the text records of one of the fixed names.
    /// SIDE EFFECT: one DNS lookup leaves the PC.
    /// </summary>
    Task<DnsTestLookupResult> LookUpTextAsync(FixedTestLookupName name, TimeSpan timeLimit);

    /// <summary>
    /// Looks up the name the owner of an address gave it (a reverse lookup). The address
    /// is the DNS service's own, as Akamai's server reported it; no other is ever passed.
    /// SIDE EFFECT: one DNS lookup leaves the PC.
    /// </summary>
    /// <returns>The name, or null when there is none or no reply came in time.</returns>
    Task<string?> LookUpReverseNameAsync(IPAddress address, TimeSpan timeLimit);
}
