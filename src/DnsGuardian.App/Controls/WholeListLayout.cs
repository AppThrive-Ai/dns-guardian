using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace DnsGuardian.App.Controls;

/// <summary>
/// Lays a list's rows out one under another, all of them, each as tall as it is.
/// </summary>
/// <remarks>
/// A list's ordinary layout draws only the rows in view and estimates the height of
/// the rest. With rows of very different heights, as the adapters on Technical details
/// are, the estimate changed while the page was scrolled, and the page moved back and
/// forth under the mouse wheel without reaching its end in the smallest window
/// (builds 0.1.1107.0 and 0.1.1110.0, issue 32). The list is short, a few dozen rows at
/// most, so drawing all of them costs nothing that matters and the page's height is
/// then exact.
/// </remarks>
public sealed partial class WholeListLayout : NonVirtualizingLayout
{
    /// <inheritdoc />
    protected override Size MeasureOverride(NonVirtualizingLayoutContext context, Size availableSize)
    {
        double widthOfWidestRow = 0;
        double heightOfAllRows = 0;
        foreach (UIElement row in context.Children)
        {
            row.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            widthOfWidestRow = Math.Max(widthOfWidestRow, row.DesiredSize.Width);
            heightOfAllRows += row.DesiredSize.Height;
        }

        return new Size(widthOfWidestRow, heightOfAllRows);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(NonVirtualizingLayoutContext context, Size finalSize)
    {
        double top = 0;
        foreach (UIElement row in context.Children)
        {
            row.Arrange(new Rect(0, top, finalSize.Width, row.DesiredSize.Height));
            top += row.DesiredSize.Height;
        }

        return new Size(finalSize.Width, Math.Max(top, finalSize.Height));
    }
}
