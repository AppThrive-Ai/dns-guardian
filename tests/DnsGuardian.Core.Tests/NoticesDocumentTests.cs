using DnsGuardian.Core.About;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The third-party notices are one text file, shown in the About card as headings,
/// paragraphs and list items (owner decision 147). Nothing in it is interpreted beyond that.
/// </summary>
public sealed class NoticesDocumentTests
{
    [Fact]
    public void HeadingsAreReadByTheirLevel_AndWithoutTheirMarks()
    {
        IReadOnlyList<NoticesBlock> blocks = NoticesDocument.Read("# Third-party notices\n\n## Shipped\n\n### .NET runtime\n");

        Assert.Equal(
            [
                new NoticesBlock(NoticesBlockKind.Title, "Third-party notices"),
                new NoticesBlock(NoticesBlockKind.Heading, "Shipped"),
                new NoticesBlock(NoticesBlockKind.Subheading, ".NET runtime"),
            ],
            blocks);
    }

    [Fact]
    public void LinesOfOneParagraphAreJoined_AndABlankLineEndsIt()
    {
        // A licence text is wrapped at a fixed width by its author. In the card it
        // wraps at the card's width.
        IReadOnlyList<NoticesBlock> blocks = NoticesDocument.Read("Permission is hereby granted, free of charge,\r\nto any person obtaining a copy\r\n\r\nTHE SOFTWARE IS PROVIDED \"AS IS\"\r\n");

        Assert.Equal(
            [
                new NoticesBlock(NoticesBlockKind.Paragraph, "Permission is hereby granted, free of charge, to any person obtaining a copy"),
                new NoticesBlock(NoticesBlockKind.Paragraph, "THE SOFTWARE IS PROVIDED \"AS IS\""),
            ],
            blocks);
    }

    [Fact]
    public void EachListItemIsABlockOfItsOwn_WithItsFollowingLines()
    {
        IReadOnlyList<NoticesBlock> blocks = NoticesDocument.Read("are met:\n\n   * Redistributions of source code must retain\nthe above copyright notice.\n   * Redistributions in binary form\n- xunit.v3: Apache-2.0\n");

        Assert.Equal(
            [
                new NoticesBlock(NoticesBlockKind.Paragraph, "are met:"),
                new NoticesBlock(NoticesBlockKind.ListItem, "Redistributions of source code must retain the above copyright notice."),
                new NoticesBlock(NoticesBlockKind.ListItem, "Redistributions in binary form"),
                new NoticesBlock(NoticesBlockKind.ListItem, "xunit.v3: Apache-2.0"),
            ],
            blocks);
    }

    [Fact]
    public void AnEmptyText_HasNoBlocks()
    {
        Assert.Empty(NoticesDocument.Read(string.Empty));
        Assert.Empty(NoticesDocument.Read("\n\n  \n"));
    }

    [Fact]
    public void ALinkIsReadAsItsWordsAndItsAddress_AndTheTextAroundItStays()
    {
        IReadOnlyList<NoticesSpan> spans = NoticesDocument.ReadSpans("Licence: MIT. [Package on nuget.org](https://www.nuget.org/packages/Example/1.0.0) and [Project](https://example.org/).");

        Assert.Equal(
            [
                new NoticesSpan("Licence: MIT. ", null),
                new NoticesSpan("Package on nuget.org", new Uri("https://www.nuget.org/packages/Example/1.0.0")),
                new NoticesSpan(" and ", null),
                new NoticesSpan("Project", new Uri("https://example.org/")),
                new NoticesSpan(".", null),
            ],
            spans);
        Assert.Equal([new NoticesSpan("No link here.", null)], NoticesDocument.ReadSpans("No link here."));
    }

    [Theory]
    [InlineData("[Old page](http://example.org/)")]
    [InlineData("[A file](file:///C:/Windows/notepad.exe)")]
    [InlineData("[A setting](ms-settings:network)")]
    [InlineData("[Nothing](not an address)")]
    public void OnlyAnHttpsAddressBecomesALink_AnythingElseStaysAsWritten(string text)
    {
        // The card opens a link in the person's browser. Nothing but a web address
        // over https is ever handed on.
        Assert.Equal([new NoticesSpan(text, null)], NoticesDocument.ReadSpans(text));
    }

    [Fact]
    public void ALineOfLinks_IsOneThatHoldsLinksAndOnlyWhatPartsThem()
    {
        Assert.True(NoticesDocument.IsLineOfLinks(NoticesDocument.ReadSpans("[Package on nuget.org](https://www.nuget.org/packages/Example/1.0.0) \u00B7 [License](https://licenses.nuget.org/MIT) \u00B7 [Project](https://example.org/)")));
        Assert.True(NoticesDocument.IsLineOfLinks(NoticesDocument.ReadSpans("[Project](https://example.org/)")));

        // Words beside a link make it a sentence, which stays text.
        Assert.False(NoticesDocument.IsLineOfLinks(NoticesDocument.ReadSpans("License: MIT. [Project](https://example.org/)")));
        Assert.False(NoticesDocument.IsLineOfLinks(NoticesDocument.ReadSpans("No link here.")));
        Assert.False(NoticesDocument.IsLineOfLinks(NoticesDocument.ReadSpans(" \u00B7 ")));
    }

    [Fact]
    public void EveryLinkOfTheNoticesFile_StandsInALineOfLinks()
    {
        // A link inside a sentence would be shown as text that Narrator cannot press.
        string text = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "THIRD-PARTY-NOTICES.md"));
        foreach (NoticesBlock block in NoticesDocument.Read(text))
        {
            IReadOnlyList<NoticesSpan> spans = NoticesDocument.ReadSpans(block.Text);
            if (spans.Any(span => span.LinkAddress is not null))
            {
                Assert.True(NoticesDocument.IsLineOfLinks(spans), $"A link stands inside a sentence: {block.Text}");
            }
        }
    }

    [Fact]
    public void TheOutline_GroupsWhatFollowsEachHeading()
    {
        NoticesOutline outline = NoticesDocument.ReadOutline("# Third-party notices\n\nIntro.\n\n## In this app\n\nAbout the list.\n\n### .NET runtime\n\nRuns the app.\n\n### Toolkit\n\nDraws the cards.\n\n## Not a component\n\nQuad9 is a DNS service.\n");

        Assert.Equal("Third-party notices", outline.Title);
        Assert.Equal([new NoticesBlock(NoticesBlockKind.Paragraph, "Intro.")], outline.Introduction);
        Assert.Equal(["In this app", "Not a component"], outline.Sections.Select(section => section.Title));
        Assert.Equal([new NoticesBlock(NoticesBlockKind.Paragraph, "About the list.")], outline.Sections[0].Blocks);
        Assert.Equal([".NET runtime", "Toolkit"], outline.Sections[0].Subsections.Select(subsection => subsection.Title));
        Assert.Equal([new NoticesBlock(NoticesBlockKind.Paragraph, "Draws the cards.")], outline.Sections[0].Subsections[1].Blocks);
        Assert.Empty(outline.Sections[1].Subsections);
        Assert.Equal([new NoticesBlock(NoticesBlockKind.Paragraph, "Quad9 is a DNS service.")], outline.Sections[1].Blocks);
    }

    [Fact]
    public void TheNoticesFileOfThisRepository_IsReadWhole_AndNamesEveryLicenceFileItShipsWith()
    {
        // The file is the one the package carries. Every licence file beside it is
        // named in it, so the card never points at a file that is not there and no
        // file ships without being named.
        string repositoryRoot = FindRepositoryRoot();
        string text = File.ReadAllText(Path.Combine(repositoryRoot, "THIRD-PARTY-NOTICES.md"));
        IReadOnlyList<NoticesBlock> blocks = NoticesDocument.Read(text);

        Assert.Equal(new NoticesBlock(NoticesBlockKind.Title, "Third-party notices"), blocks[0]);
        Assert.Contains(blocks, block => block.Kind == NoticesBlockKind.Heading && block.Text == "In this app");
        Assert.Contains(blocks, block => block.Kind == NoticesBlockKind.Paragraph && block.Text.StartsWith("The above copyright notice and this permission notice shall be included", StringComparison.Ordinal));
        Assert.DoesNotContain(blocks, block => block.Text.Contains('`') || block.Text.Contains('|'));

        // Every link leads to one of the places the components are published at, and
        // each component in the app has at least one.
        string[] hostsLinkedTo = ["www.nuget.org", "licenses.nuget.org", "github.com", "dot.net", "aka.ms"];
        List<Uri> links = blocks.SelectMany(block => NoticesDocument.ReadSpans(block.Text)).Where(span => span.LinkAddress is not null).Select(span => span.LinkAddress!).ToList();
        Assert.NotEmpty(links);
        Assert.All(links, link => Assert.Contains(link.Host, hostsLinkedTo));
        NoticesOutline outline = NoticesDocument.ReadOutline(text);
        NoticesSection inThisApp = outline.Sections.Single(section => section.Title == "In this app");
        Assert.NotEmpty(inThisApp.Subsections);
        Assert.All(inThisApp.Subsections, component =>
            Assert.Contains(component.Blocks.SelectMany(block => NoticesDocument.ReadSpans(block.Text)), span => span.LinkAddress is not null));

        string[] licenceFiles = Directory.GetFiles(Path.Combine(repositoryRoot, "third-party-licenses")).Select(Path.GetFileName).ToArray()!;
        Assert.NotEmpty(licenceFiles);
        foreach (string licenceFile in licenceFiles)
        {
            bool isPrintedInFull = licenceFile is "dotnet-runtime-LICENSE.txt" or "webview2-LICENSE.txt" or "windows-community-toolkit-License.md";

            // A dot inside the name is taken by Windows' resource indexer for a
            // language or scale mark, with a warning at every build.
            Assert.Equal(1, licenceFile.Count(character => character == '.'));
            Assert.True(isPrintedInFull || text.Contains(licenceFile, StringComparison.Ordinal), $"{licenceFile} is not named in THIRD-PARTY-NOTICES.md");
        }
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DnsGuardian.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository's root was not found above the test's folder.");
    }
}
