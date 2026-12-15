using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Windows.Foundation;

namespace DnsGuardian.App.Controls;

/// <summary>
/// A text that wraps, with a link standing at its end as if the link were its last word.
/// </summary>
/// <remarks>
/// <para>
/// For Home's line of the latest change, which ends in the link <c>History</c>. The
/// link has to be a control of its own, and a control cannot stand inside a line of
/// text: set there, Windows took it out of the page and put it back whenever the
/// words changed, and it lost the keyboard focus (builds 0.1.1169.0 and 0.1.1173.0).
/// Set beside the text instead, in a column of its own, it stood at the far right of
/// the second line once the text wrapped, away from the words it follows (acceptance
/// run on build 0.1.1197.0, draft 41).
/// </para>
/// <para>
/// So the text keeps room for the link itself: its last run repeats the link's words
/// after a space that does not break, drawn in no color, and this panel puts the link
/// over that room. Windows then wraps and centers the line as text, and the link is
/// never alone at the start of a line. The panel has exactly two children: the
/// <see cref="TextBlock"/>, without margin, then the link.
/// </para>
/// </remarks>
public sealed partial class TextWithLinkAtItsEndPanel : Panel
{
    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 2)
        {
            return default;
        }

        UIElement text = Children[0];
        UIElement link = Children[1];
        link.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        text.Measure(availableSize);

        // The link's room is part of the text, so the text's size is the panel's. A
        // text that is still empty leaves the link standing alone.
        return new Size(Math.Max(text.DesiredSize.Width, link.DesiredSize.Width), Math.Max(text.DesiredSize.Height, link.DesiredSize.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 2)
        {
            return finalSize;
        }

        UIElement text = Children[0];
        UIElement link = Children[1];
        text.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));

        // Where the text ends is where the link ends. Before the text has been laid
        // out Windows gives no place; the end of a single line is then assumed, which
        // is the panel's lower right corner.
        Size linkSize = link.DesiredSize;
        Rect endOfText = text is TextBlock textBlock
            ? textBlock.ContentEnd.GetCharacterRect(LogicalDirection.Backward)
            : Rect.Empty;
        bool isEndOfTextKnown = !endOfText.IsEmpty && endOfText.Height > 0;
        double linkRight = isEndOfTextKnown ? endOfText.Right : finalSize.Width;
        double linkTop = isEndOfTextKnown
            ? endOfText.Top + ((endOfText.Height - linkSize.Height) / 2)
            : finalSize.Height - linkSize.Height;
        link.Arrange(new Rect(Math.Max(0, linkRight - linkSize.Width), Math.Max(0, linkTop), linkSize.Width, linkSize.Height));
        return finalSize;
    }
}
