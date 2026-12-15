namespace DnsGuardian.Core.Home;

/// <summary>What a token over the path shows, as a shape and a content; the drawing gives each its look.</summary>
public enum PathTokenKind
{
    /// <summary>No token: the path says nothing about what could be read here.</summary>
    None = 0,

    /// <summary>Dots in the Secured brush, a solid outline: the name cannot be read on this stretch.</summary>
    NameHidden = 1,

    /// <summary>The same dots in the Partly Secured brush, a dashed outline: hidden, unless Windows falls back.</summary>
    NameHiddenUnlessFallback = 2,

    /// <summary>The sample name in text color, a dotted outline in the Not Secured brush: readable here.</summary>
    NameReadable = 3,

    /// <summary>The sample name with a plain outline: where the lookup starts, and where a DNS service reads it to answer.</summary>
    NameAsked = 4,
}

/// <summary>A token over the path and the text shown when the pointer rests on it.</summary>
/// <param name="Kind">What the token shows.</param>
/// <param name="HoverText">The text for the pointer; empty for <see cref="PathTokenKind.None"/>.</param>
public sealed record PathToken(PathTokenKind Kind, string HoverText)
{
    /// <summary>No token.</summary>
    public static PathToken None { get; } = new(PathTokenKind.None, string.Empty);
}

/// <summary>
/// Chooses the tokens drawn over Home's path (owner choice, decision 172): what someone on
/// each stretch could read of a lookup, taken only from what <see cref="LookupPathLine"/>
/// already says. It adds no finding: a stretch whose encryption is not known, inside a
/// VPN or by a rule, or still being checked, has no token. The name shown is a
/// sample, never one the person looked up, and each hover text says so.
/// </summary>
public static class PathTokens
{
    /// <summary>The sample name. It is reserved for examples, so it is no one's real lookup.</summary>
    public const string SampleName = "example.com";

    /// <summary>The dots that stand for a name that cannot be read.</summary>
    public const string HiddenName = "•••••••";

    private const string SampleNameIsAnExample = " example.com is an example, not a name you looked up.";

    /// <summary>The token over the stretch with this mark.</summary>
    public static PathToken ForStretch(PathStretchMark mark)
    {
        return mark switch
        {
            PathStretchMark.Encrypted or PathStretchMark.InsideEncryptingVpn => new PathToken(
                PathTokenKind.NameHidden,
                "Encrypted on this stretch: someone here cannot read which name is looked up." + SampleNameIsAnExample),
            PathStretchMark.EncryptedWithFallback => new PathToken(
                PathTokenKind.NameHiddenUnlessFallback,
                "Encrypted on this stretch: someone here cannot read which name is looked up, unless Windows falls back to unencrypted DNS, when they could." + SampleNameIsAnExample),
            PathStretchMark.Readable => new PathToken(
                PathTokenKind.NameReadable,
                "Not encrypted on this stretch: someone here can read each name looked up, such as example.com." + SampleNameIsAnExample),
            _ => PathToken.None,
        };
    }

    /// <summary>
    /// The token over the start of a row: this PC asks for a name. Not drawn when the
    /// first stretch is readable, because that stretch's own token already shows it.
    /// </summary>
    public static PathToken ForStart(LookupPathLine line)
    {
        if (line.Stretches.Count > 0 && line.Stretches[0] == PathStretchMark.Readable)
        {
            return PathToken.None;
        }

        return new PathToken(PathTokenKind.NameAsked, "This PC asks for a name, such as example.com." + SampleNameIsAnExample);
    }

    /// <summary>
    /// The token over the end of a row: a named DNS service, or a VPN's own DNS, reads
    /// each name to answer it. None where the end is not known or still being checked.
    /// </summary>
    public static PathToken ForEnd(LookupPathLine line)
    {
        PathStop end = line.Stops[^1];
        if (end.Kind != PathStopKind.DnsService)
        {
            return PathToken.None;
        }

        return new PathToken(PathTokenKind.NameAsked, $"{end.Label} reads each name to answer it, as every DNS service must." + SampleNameIsAnExample);
    }
}
