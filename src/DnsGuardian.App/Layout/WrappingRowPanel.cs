using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace DnsGuardian.App.Layout;

/// <summary>
/// Lays its children out in a row, and continues on a new row when the next child does
/// not fit. Used for rows of buttons and links, which must stay reachable in a narrow
/// window and at large text sizes instead of being cut off.
/// </summary>
/// <remarks>
/// WinUI has no built-in wrapping panel. Children keep their order, so the keyboard
/// order is the reading order. Collapsed children take no room and no spacing.
/// </remarks>
public sealed partial class WrappingRowPanel : Panel
{
    /// <summary>The room between two children in a row.</summary>
    public double HorizontalSpacing { get; set; }

    /// <summary>The room between two rows.</summary>
    public double VerticalSpacing { get; set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in Children)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }

        return ArrangeRows(availableSize.Width, isArranging: false);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        ArrangeRows(finalSize.Width, isArranging: true);
        return finalSize;
    }

    private Size ArrangeRows(double availableWidth, bool isArranging)
    {
        double widestRow = 0;
        double rowTop = 0;
        int firstChildOfRow = 0;

        while (firstChildOfRow < Children.Count)
        {
            // Find the children that fit in this row. A row always takes at least one
            // visible child, even one wider than the panel.
            double rowWidth = 0;
            double rowHeight = 0;
            int childAfterRow = firstChildOfRow;
            while (childAfterRow < Children.Count)
            {
                Size childSize = Children[childAfterRow].DesiredSize;
                bool isShown = Children[childAfterRow].Visibility == Visibility.Visible;
                double widthWithChild = rowWidth + (isShown && rowWidth > 0 ? HorizontalSpacing : 0) + childSize.Width;
                if (isShown && rowWidth > 0 && widthWithChild > availableWidth)
                {
                    break;
                }

                if (isShown)
                {
                    rowWidth = widthWithChild;
                    rowHeight = Math.Max(rowHeight, childSize.Height);
                }

                childAfterRow++;
            }

            if (isArranging)
            {
                double childLeft = 0;
                for (int childIndex = firstChildOfRow; childIndex < childAfterRow; childIndex++)
                {
                    UIElement child = Children[childIndex];
                    if (child.Visibility != Visibility.Visible)
                    {
                        child.Arrange(new Rect(0, 0, 0, 0));
                        continue;
                    }

                    // Children of different heights, such as a button and a link, share a middle line.
                    child.Arrange(new Rect(childLeft, rowTop + ((rowHeight - child.DesiredSize.Height) / 2), child.DesiredSize.Width, child.DesiredSize.Height));
                    childLeft += child.DesiredSize.Width + HorizontalSpacing;
                }
            }

            widestRow = Math.Max(widestRow, rowWidth);
            if (rowHeight > 0)
            {
                rowTop += rowHeight + VerticalSpacing;
            }

            firstChildOfRow = childAfterRow;
        }

        double totalHeight = rowTop > 0 ? rowTop - VerticalSpacing : 0;
        return new Size(widestRow, totalHeight);
    }
}
