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
/// <param name="Text">
/// Its words, without the marks that said what it is. A link is still written as in the
/// file, its words in square brackets and its address in round ones;
/// <see cref="NoticesDocument.ReadSpans"/> takes it apart.
/// </param>
public sealed record NoticesBlock(NoticesBlockKind Kind, string Text);

/// <summary>A run of words in a block: plain, or a link.</summary>
/// <param name="Text">The words shown.</param>
/// <param name="LinkAddress">Where the words lead, or null for plain words. Always a web address over https.</param>
public sealed record NoticesSpan(string Text, Uri? LinkAddress);

/// <summary>What stands under a heading of the third level: one component, or one licence text.</summary>
/// <param name="Title">The heading's words.</param>
/// <param name="Blocks">What follows it, up to the next heading.</param>
public sealed record NoticesSubsection(string Title, IReadOnlyList<NoticesBlock> Blocks);

/// <summary>What stands under a heading of the second level.</summary>
/// <param name="Title">The heading's words.</param>
/// <param name="Blocks">What follows it before its first subsection.</param>
/// <param name="Subsections">Its subsections, in order.</param>
public sealed record NoticesSection(string Title, IReadOnlyList<NoticesBlock> Blocks, IReadOnlyList<NoticesSubsection> Subsections);

/// <summary>The notices by their headings, for a card that shows each part in its own row.</summary>
/// <param name="Title">The document's title, or empty.</param>
/// <param name="Introduction">What stands before the first section.</param>
/// <param name="Sections">The sections, in order.</param>
public sealed record NoticesOutline(string Title, IReadOnlyList<NoticesBlock> Introduction, IReadOnlyList<NoticesSection> Sections);

/// <summary>
/// Reads the third-party notices file into headings, paragraphs and list items, so
/// that the About card can show it with the card's own line width (owner decision 147).
/// </summary>
/// <remarks>
/// The file is <c>THIRD-PARTY-NOTICES.md</c> of the repository, shipped in the package
/// as it stands: one source for the repository, the package and the card. It is
/// written to be read as it is, with no tables, so only the marks at the start of a
/// line mean anything here, and one mark inside a line: a link, its words in square
/// brackets and its address after them in round ones. Pure: it reads a text and
/// touches no file.
/// </remarks>
public static partial class NoticesDocument
{
    [System.Text.RegularExpressions.GeneratedRegex(@"\[(?<words>[^\[\]]+)\]\((?<address>[^()\s]+)\)")]
    private static partial System.Text.RegularExpressions.Regex LinkPattern();

    /// <summary>
    /// Takes a block's text apart into plain words and links. A link's address must be
    /// a web address over https; anything else stays in the text as it was written
    /// and is no link.
    /// </summary>
    /// <remarks>
    /// The card hands a link's address to Windows, which opens it in the person's
    /// browser. So that nothing else can ever be opened this way, an address of any
    /// other kind (a file, a program, another scheme) is never returned as one.
    /// </remarks>
    public static IReadOnlyList<NoticesSpan> ReadSpans(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<NoticesSpan> spans = [];
        int endOfLastLink = 0;
        foreach (System.Text.RegularExpressions.Match match in LinkPattern().Matches(text))
        {
            bool isWebAddressOverHttps = Uri.TryCreate(match.Groups["address"].Value, UriKind.Absolute, out Uri? address)
                && address.Scheme == Uri.UriSchemeHttps
                && address.Host.Length > 0;
            if (!isWebAddressOverHttps)
            {
                continue;
            }

            if (match.Index > endOfLastLink)
            {
                spans.Add(new NoticesSpan(text[endOfLastLink..match.Index], null));
            }

            spans.Add(new NoticesSpan(match.Groups["words"].Value, address));
            endOfLastLink = match.Index + match.Length;
        }

        if (endOfLastLink < text.Length)
        {
            spans.Add(new NoticesSpan(text[endOfLastLink..], null));
        }

        return spans;
    }

    /// <summary>
    /// True for a block that holds links and nothing else but what parts them: white
    /// space and middle dots, as in "Package on nuget.org · License · Project".
    /// </summary>
    /// <remarks>
    /// Such a line is shown as a row of links that are controls of their own. A link
    /// inside a line of text cannot take the keyboard focus from a screen reader's
    /// own move, so Narrator's Enter on it opened nothing (acceptance run on build
    /// 0.1.1189.0, point GQ; the same cause as draft 35).
    /// </remarks>
    /// <param name="spans">The block's spans, from <see cref="ReadSpans"/>.</param>
    public static bool IsLineOfLinks(IReadOnlyList<NoticesSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);

        const char middleDot = '\u00B7';
        return spans.Any(span => span.LinkAddress is not null)
            && spans.All(span => span.LinkAddress is not null || span.Text.All(character => char.IsWhiteSpace(character) || character == middleDot));
    }

    /// <summary>Reads the text of the notices file and groups it by its headings.</summary>
    /// <param name="text">The file's whole text, with any line endings.</param>
    public static NoticesOutline ReadOutline(string text)
    {
        string title = string.Empty;
        List<NoticesBlock> introduction = [];
        List<NoticesSection> sections = [];
        List<NoticesBlock>? blocksOfOpenSection = null;
        List<NoticesSubsection>? subsectionsOfOpenSection = null;
        List<NoticesBlock>? blocksOfOpenSubsection = null;

        foreach (NoticesBlock block in Read(text))
        {
            switch (block.Kind)
            {
                case NoticesBlockKind.Title:
                    title = block.Text;
                    break;
                case NoticesBlockKind.Heading:
                    blocksOfOpenSection = [];
                    subsectionsOfOpenSection = [];
                    blocksOfOpenSubsection = null;
                    sections.Add(new NoticesSection(block.Text, blocksOfOpenSection, subsectionsOfOpenSection));
                    break;
                case NoticesBlockKind.Subheading when subsectionsOfOpenSection is not null:
                    blocksOfOpenSubsection = [];
                    subsectionsOfOpenSection.Add(new NoticesSubsection(block.Text, blocksOfOpenSubsection));
                    break;
                default:
                    (blocksOfOpenSubsection ?? blocksOfOpenSection ?? introduction).Add(block);
                    break;
            }
        }

        return new NoticesOutline(title, introduction, sections);
    }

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
