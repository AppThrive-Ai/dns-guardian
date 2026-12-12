namespace DnsGuardian.Core.BlockedLookups;

/// <summary>Whether a name's lookup was answered "no such name" because Quad9 blocks it.</summary>
public enum BlockVerdict
{
    /// <summary>No sign of a block: the name exists, does not exist, or nothing could be learned.</summary>
    NotBlocked = 0,

    /// <summary>Quad9 said that it withheld the answer.</summary>
    BlockedByQuad9 = 1,
}

/// <summary>The verdict for one name, with what Quad9 said about it.</summary>
/// <param name="Verdict">Blocked or not.</param>
/// <param name="ExtraText">
/// Quad9's own text about the block, exactly as received and UNTRUSTED, or empty. On
/// 2026-12-11 Quad9 sent none for its test name.
/// </param>
public sealed record BlockClassification(BlockVerdict Verdict, string ExtraText)
{
    /// <summary>The one value for "not blocked".</summary>
    public static BlockClassification NotBlocked { get; } = new(BlockVerdict.NotBlocked, string.Empty);
}

/// <summary>
/// The rule that decides "blocked by Quad9". Pure.
/// </summary>
/// <remarks>
/// <para>
/// THE RULE: a name counts as blocked only when the follow-up answer is "no such name"
/// AND carries an Extended DNS Error whose code says the resolver withheld the answer by
/// policy: 15 (Blocked), 16 (Censored) or 17 (Filtered) (RFC 8914, sections 4.16 to 4.18).
/// </para>
/// <para>
/// What was seen on 2026-12-11 for Quad9's test name isitblocked.org: from the blocking
/// service (9.9.9.9, dns.quad9.net) "no such name" with code 17, no text, "recursion
/// available" off and no authority record; from the service without blocking (9.9.9.10)
/// an ordinary address. A name that really does not exist came back with "recursion
/// available" on, an authority record, and no such error or code 29 (Synthesized). Only
/// 17 was seen; 15 and 16 are accepted because they mean the same kind of thing.
/// </para>
/// <para>
/// Everything else is "not blocked", so that nothing is ever announced on a guess: an
/// ordinary "no such name", "no data", a server failure, a timeout, a malformed answer,
/// an answer without an OPT record. The header bits are deliberately not part of the
/// rule: they are a habit of one implementation, the error code is the documented signal.
/// </para>
/// </remarks>
public static class Quad9BlockClassifier
{
    private const ushort Blocked = 15;
    private const ushort Censored = 16;
    private const ushort Filtered = 17;

    /// <summary>Applies the rule to a parsed answer; null (no usable answer) is "not blocked".</summary>
    public static BlockClassification Classify(DnsWireResponse? response)
    {
        if (response is null || !response.IsResponse || response.ResponseCode != DnsWireMessage.NameDoesNotExistResponseCode)
        {
            return BlockClassification.NotBlocked;
        }

        ExtendedDnsError? blockSignal = response.ExtendedErrors.FirstOrDefault(error => error.InfoCode is Blocked or Censored or Filtered);
        return blockSignal is null
            ? BlockClassification.NotBlocked
            : new BlockClassification(BlockVerdict.BlockedByQuad9, blockSignal.ExtraText);
    }
}
