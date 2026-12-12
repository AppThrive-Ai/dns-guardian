using System.Globalization;

namespace DnsGuardian.Core.BlockedLookups;

/// <summary>
/// Brings a looked-up name into one form, so that the same name is recognized again:
/// lower case, no final dot, international names in their ASCII form. Pure.
/// </summary>
/// <remarks>
/// SECURITY: the name comes from an event any program on the PC can cause, with any text
/// in it. A name that is not a plain DNS name is refused, and the caller drops it.
/// </remarks>
public static class LookupName
{
    private static readonly IdnMapping InternationalNames = new();

    /// <summary>
    /// Returns the name in its one form, or false for text that is not a DNS name that
    /// could be asked of a public resolver: empty, too long, a single label, an address,
    /// or with characters a host name cannot have.
    /// </summary>
    public static bool TryNormalize(string? observedName, out string normalizedName)
    {
        normalizedName = string.Empty;
        if (string.IsNullOrWhiteSpace(observedName) || observedName.Length > DnsWireMessage.MaximumNameLength + 1)
        {
            return false;
        }

        string name = observedName.Trim().TrimEnd('.');
        try
        {
            // "bücher.example" and "xn--bcher-kva.example" are one name.
            name = InternationalNames.GetAscii(name);
        }
        catch (ArgumentException)
        {
            return false;
        }

        name = name.ToLowerInvariant();
        string[] labels = name.Split('.');

        // A single label ("printer") is a name of the local network, which no public
        // resolver blocks. A name made of numbers only is an address typed as a name.
        if (name.Length > DnsWireMessage.MaximumNameLength || labels.Length < 2 || labels.All(label => label.All(char.IsAsciiDigit)))
        {
            return false;
        }

        foreach (string label in labels)
        {
            if (label.Length is 0 or > DnsWireMessage.MaximumLabelLength || !label.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
            {
                return false;
            }
        }

        normalizedName = name;
        return true;
    }

    /// <summary>
    /// Takes away one of Windows' search suffixes, when the name ends with one.
    /// </summary>
    /// <remarks>
    /// When a name does not resolve, Windows may try it again with each suffix of its
    /// search list appended: after "bad.example" come "bad.example.lan" and
    /// "bad.example.corp.example". Those are the same lookup by the person, not new names.
    /// The caller checks the name without the suffix, once, and so asks no question for
    /// each expansion. A name that is nothing but a suffix is left alone.
    /// </remarks>
    /// <param name="normalizedName">A name from <see cref="TryNormalize"/>.</param>
    /// <param name="searchSuffixes">Windows' search suffixes, in any form.</param>
    public static string RemoveSearchSuffix(string normalizedName, IEnumerable<string> searchSuffixes)
    {
        ArgumentNullException.ThrowIfNull(normalizedName);
        ArgumentNullException.ThrowIfNull(searchSuffixes);
        foreach (string suffix in searchSuffixes)
        {
            if (!TryNormalizeSuffix(suffix, out string normalizedSuffix))
            {
                continue;
            }

            string ending = "." + normalizedSuffix;
            if (normalizedName.EndsWith(ending, StringComparison.Ordinal))
            {
                string withoutSuffix = normalizedName[..^ending.Length];

                // Only when what is left is itself a full name: "www.lan" with the suffix
                // "lan" is a local name and stays as it is.
                if (withoutSuffix.Contains('.', StringComparison.Ordinal))
                {
                    return withoutSuffix;
                }
            }
        }

        return normalizedName;
    }

    private static bool TryNormalizeSuffix(string? suffix, out string normalizedSuffix)
    {
        normalizedSuffix = (suffix ?? string.Empty).Trim().Trim('.').ToLowerInvariant();
        return normalizedSuffix.Length > 0;
    }
}
