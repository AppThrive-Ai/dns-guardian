using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace DnsGuardian.App.Controls;

/// <summary>
/// Lays its children out in a row, and starts a new row when the next one does not fit.
/// </summary>
/// <remarks>
/// For a card's title with a tag beside it: in the smallest window a title and its tag
/// are together wider than the card's text, and a row that cannot wrap would cut the tag
/// off. Each child is centered in the height of its row.
/// </remarks>
public sealed partial class WrappingRowPanel : Panel
{
    /// <summary>The space between two children in a row, and between two rows.</summary>
    public double Spacing { get; set; } = 8;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in Children)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }

        return Place(availableSize.Width, arrange: false);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(finalSize.Width, arrange: true);
        return finalSize;
    }

    private Size Place(double widthAvailable, bool arrange)
    {
        double widthUsed = 0;
        double left = 0;
        double top = 0;
        double rowHeight = 0;
        List<UIElement> row = [];

        void FinishRow()
        {
            if (arrange)
            {
                double rowLeft = 0;
                foreach (UIElement childInRow in row)
                {
                    Size size = childInRow.DesiredSize;
                    childInRow.Arrange(new Rect(rowLeft, top + ((rowHeight - size.Height) / 2), size.Width, size.Height));
                    rowLeft += size.Width + Spacing;
                }
            }

            row.Clear();
        }

        foreach (UIElement child in Children)
        {
            Size size = child.DesiredSize;
            // A unit of tolerance: Windows rounds the width it finally gives to whole
            // pixels, which can be a fraction less than the width the children asked
            // for. Without it a row that fitted when measured wrapped when placed, and
            // its second row lay over what stands below (seen in Home's card with the
            // tag Recommended, local build of 2026-12-11).
            if (row.Count > 0 && left + size.Width > widthAvailable + 1)
            {
                FinishRow();
                top += rowHeight + (Spacing / 2);
                left = 0;
                rowHeight = 0;
            }

            row.Add(child);
            left += size.Width;
            widthUsed = Math.Max(widthUsed, left);
            left += Spacing;
            rowHeight = Math.Max(rowHeight, size.Height);
        }

        FinishRow();
        return new Size(double.IsInfinity(widthAvailable) ? widthUsed : Math.Min(widthUsed, widthAvailable), top + rowHeight);
    }
}
