namespace DnsGuardian.Core.About;

/// <summary>What one piece of the third-party notices is.</summary>
public enum NoticesBlockKind
{
    /// <summary>The document's title: a line that begins with one number sign.</summary>
    Title = 0,

    /// <summary>A heading: a line that begins with two number signs.</summary>
    Heading = 1,

    /// <summary>A heading under a heading: a line that begins with three number signs.</summary>
    Subheading = 2,

    /// <summary>A paragraph: lines up to the next blank line, joined.</summary>
    Paragraph = 3,

    /// <summary>An item of a list: a line that begins with a hyphen or an asterisk and a space, with the lines that follow it.</summary>
    ListItem = 4,
}

/// <summary>One piece of the third-party notices, in the order of the file.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Text">Its words, without the marks that said what it is.</param>
public sealed record NoticesBlock(NoticesBlockKind Kind, string Text);

/// <summary>
/// Reads the third-party notices file into headings, paragraphs and list items, so
/// that the About card can show it with the card's own line width (owner decision 147).
/// </summary>
/// <remarks>
/// The file is <c>THIRD-PARTY-NOTICES.md</c> of the repository, shipped in the package
/// as it stands: one source for the repository, the package and the card. It is
/// written to be read as it is, with no tables and no marks inside a line, so only
/// the marks at the start of a line mean anything here. Pure: it reads a text and
/// touches no file.
/// </remarks>
public static class NoticesDocument
{
    /// <summary>Reads the text of the notices file.</summary>
    /// <param name="text">The file's whole text, with any line endings.</param>
    public static IReadOnlyList<NoticesBlock> Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<NoticesBlock> blocks = [];
        NoticesBlockKind kindOfOpenBlock = NoticesBlockKind.Paragraph;
        List<string> linesOfOpenBlock = [];

        void CloseOpenBlock()
        {
            if (linesOfOpenBlock.Count > 0)
            {
                blocks.Add(new NoticesBlock(kindOfOpenBlock, string.Join(" ", linesOfOpenBlock)));
                linesOfOpenBlock.Clear();
            }
        }

        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0)
            {
                CloseOpenBlock();
                continue;
            }

            NoticesBlockKind? headingKind = line.StartsWith("### ", StringComparison.Ordinal) ? NoticesBlockKind.Subheading
                : line.StartsWith("## ", StringComparison.Ordinal) ? NoticesBlockKind.Heading
                : line.StartsWith("# ", StringComparison.Ordinal) ? NoticesBlockKind.Title
                : null;
            if (headingKind is NoticesBlockKind kind)
            {
                CloseOpenBlock();
                blocks.Add(new NoticesBlock(kind, line.TrimStart('#').Trim()));
                continue;
            }

            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                CloseOpenBlock();
                kindOfOpenBlock = NoticesBlockKind.ListItem;
                linesOfOpenBlock.Add(line[2..].Trim());
                continue;
            }

            if (linesOfOpenBlock.Count == 0)
            {
                kindOfOpenBlock = NoticesBlockKind.Paragraph;
            }

            linesOfOpenBlock.Add(line);
        }

        CloseOpenBlock();
        return blocks;
    }
}
