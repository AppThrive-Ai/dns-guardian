using System.Text;

namespace DnsGuardian.Core.BlockedLookups;

/// <summary>
/// Makes text that came from a DNS server safe to show in a notification and in History.
/// Pure.
/// </summary>
/// <remarks>
/// SECURITY: the text of an Extended DNS Error is written by whoever answers the lookup.
/// It is shown as plain text only, on one line, and short: control characters, line
/// breaks and characters that change the direction of text are taken out, so that it
/// cannot imitate a second line of the notification or hide what it says, and it is
/// never treated as a link, as markup, or as a format string.
/// </remarks>
public static class ExtraTextSanitizer
{
    /// <summary>The longest text shown.</summary>
    public const int MaximumLength = 120;

    /// <summary>Returns the text cleaned and cut to <see cref="MaximumLength"/>, or empty.</summary>
    public static string Sanitize(string? extraText)
    {
        if (string.IsNullOrEmpty(extraText))
        {
            return string.Empty;
        }

        StringBuilder cleaned = new(Math.Min(extraText.Length, MaximumLength));
        bool lastWasSpace = true; // so that leading white space is dropped
        foreach (Rune rune in extraText.EnumerateRunes())
        {
            bool isSpace = Rune.IsWhiteSpace(rune) || Rune.IsControl(rune);
            if (isSpace)
            {
                if (!lastWasSpace)
                {
                    cleaned.Append(' ');
                }

                lastWasSpace = true;
                continue;
            }

            // Format characters include the marks that reverse the direction of text and
            // the invisible joiners; the others listed can never be part of real text.
            System.Globalization.UnicodeCategory category = Rune.GetUnicodeCategory(rune);
            if (category is System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.Surrogate
                or System.Globalization.UnicodeCategory.PrivateUse
                or System.Globalization.UnicodeCategory.OtherNotAssigned
                || rune.Value == 0xFFFD)
            {
                continue;
            }

            if (cleaned.Length + rune.Utf16SequenceLength > MaximumLength)
            {
                break;
            }

            cleaned.Append(rune);
            lastWasSpace = false;
        }

        return cleaned.ToString().TrimEnd();
    }
}
