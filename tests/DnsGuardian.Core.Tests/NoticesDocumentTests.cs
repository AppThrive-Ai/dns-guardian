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
    public void TheNoticesFileOfThisRepository_IsReadWhole_AndNamesEveryLicenceFileItShipsWith()
    {
        // The file is the one the package carries. Every licence file beside it is
        // named in it, so the card never points at a file that is not there and no
        // file ships without being named.
        string repositoryRoot = FindRepositoryRoot();
        string text = File.ReadAllText(Path.Combine(repositoryRoot, "THIRD-PARTY-NOTICES.md"));
        IReadOnlyList<NoticesBlock> blocks = NoticesDocument.Read(text);

        Assert.Equal(new NoticesBlock(NoticesBlockKind.Title, "Third-party notices"), blocks[0]);
        Assert.Contains(blocks, block => block.Kind == NoticesBlockKind.Heading && block.Text == "Shipped inside the DNS Guardian package");
        Assert.Contains(blocks, block => block.Kind == NoticesBlockKind.Paragraph && block.Text.StartsWith("The above copyright notice and this permission notice shall be included", StringComparison.Ordinal));
        Assert.DoesNotContain(blocks, block => block.Text.Contains('`') || block.Text.Contains('|'));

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
