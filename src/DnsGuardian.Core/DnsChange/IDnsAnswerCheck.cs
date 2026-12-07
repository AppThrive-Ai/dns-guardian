namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// Asks Windows to look up one name, to learn whether the DNS servers Windows is set to
/// use answer at all.
/// </summary>
/// <remarks>
/// <para>
/// This is the operating-system boundary of the one network contact DNS Guardian causes:
/// a single lookup, made by Windows through the servers just set, directly after a change
/// the user asked for (PRD section 6, "perform DNS-specific verification"). It is never
/// used on a timer or in reaction to a network event, and it is not a connectivity
/// detector: Windows alone says whether there is Internet access.
/// </para>
/// <para>
/// PRIVACY: the only name ever looked up is the host of the provider's own
/// DNS-over-HTTPS address, so the provider learns nothing it would not learn anyway.
/// </para>
/// </remarks>
public interface IDnsAnswerCheck
{
    /// <summary>
    /// Returns true when a DNS server answered the lookup within the time limit. Any answer
    /// counts, also "this name does not exist". False when nothing answered in time.
    /// SIDE EFFECT: one DNS lookup leaves the PC.
    /// </summary>
    /// <param name="hostName">The name to look up.</param>
    /// <param name="timeLimit">How long to wait for an answer.</param>
    Task<bool> DoesALookupGetAnAnswerAsync(string hostName, TimeSpan timeLimit);
}
