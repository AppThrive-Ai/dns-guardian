namespace DnsGuardian.Core.Quad9Test;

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

    /// <summary>
    /// How Windows reports that the lookup left this PC. <see cref="LookupTransport.NotReported"/>
    /// unless the lookup was made with Windows' function that reports it.
    /// </summary>
    public LookupTransport Transport { get; init; }
}

/// <summary>
/// Asks Windows to make the two lookups of Quad9's test, through its normal
/// resolver.
/// </summary>
/// <remarks>
/// <para>
/// A real operating-system boundary, and a network contact (docs/privacy.md, "Every
/// network contact DNS Guardian makes"). Windows makes each lookup exactly as it would
/// for any program: name-resolution rules first, then the connection Windows prefers. The
/// app never sends a lookup to a server it picks. Windows' cache is bypassed, so each
/// test is a fresh lookup. No retry.
/// </para>
/// <para>
/// Neither method takes a name: the two names are fixed in <see cref="Quad9ProtocolTest"/>,
/// so nothing a person types and nothing read from the PC can become a lookup. Both
/// lookups go only to the DNS service already in use. No third party is involved.
/// </para>
/// </remarks>
public interface IDnsTestLookup
{
    /// <summary>
    /// Looks up the text records of Quad9's test name (<see cref="Quad9ProtocolTest.Quad9TestName"/>).
    /// SIDE EFFECT: one DNS lookup leaves the PC.
    /// </summary>
    Task<DnsTestLookupResult> LookUpQuad9TestTextAsync(TimeSpan timeLimit);

    /// <summary>
    /// Asks the DNS service in use to name its own encrypted service
    /// (<see cref="Quad9ProtocolTest.DnsServiceNamesItselfName"/>, RFC 9462) and returns the
    /// host names of the answers. Everything else in the answers is ignored.
    /// SIDE EFFECT: one DNS lookup leaves the PC.
    /// </summary>
    /// <returns>
    /// The host names, in the order of the answers. Empty when there was no answer, no
    /// such record, or an answer that was not understood: many routers do not pass this
    /// question on, so no answer is ordinary and never a fault.
    /// </returns>
    Task<IReadOnlyList<string>> LookUpNamesTheDnsServiceGivesItselfAsync(TimeSpan timeLimit);
}
