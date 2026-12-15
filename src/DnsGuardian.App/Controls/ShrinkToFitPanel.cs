using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace DnsGuardian.App.Controls;

/// <summary>
/// Shows its one child at full size where the child fits the width, and smaller, just
/// enough to fit, where it does not; never smaller than <see cref="SmallestScale"/>.
/// </summary>
/// <remarks>
/// <para>
/// For the breadcrumb that is a page's title (owner, 2026-12-14). Windows' breadcrumb
/// folds its earlier steps into "..." where they do not fit, and cuts its last step
/// where that alone is wider than the room: "Third-party licenses" at Text size 200%
/// in the smallest window (acceptance runs on builds 0.1.1189.0 and 0.1.1197.0, draft
/// 38). The control has no setting for this. Here the whole child is drawn smaller,
/// its text, chevrons and spacing alike, before anything is folded or cut.
/// </para>
/// <para>
/// At the smallest scale the child is given the width it then has room for, in its
/// own units, and deals with what is still too wide in its own way: the breadcrumb
/// folds its earlier steps.
/// </para>
/// </remarks>
public sealed partial class ShrinkToFitPanel : Panel
{
    private readonly ScaleTransform scaleOfTheChild = new();
    private double scale = 1;
    private double smallestScale = 0.5;

    /// <summary>
    /// The smallest scale the child is drawn at. For the breadcrumb the window sets it
    /// to the height of body text over the height of a page's title, as Windows draws
    /// them at the Text size in use, so that the page's name is never smaller than
    /// the text it stands over.
    /// </summary>
    public double SmallestScale
    {
        get => smallestScale;
        set
        {
            if (double.IsFinite(value) && value > 0 && value <= 1 && value != smallestScale)
            {
                smallestScale = value;
                InvalidateMeasure();
            }
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 1)
        {
            return default;
        }

        UIElement child = Children[0];
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double widthAtFullSize = child.DesiredSize.Width;
        scale = 1;
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0 && widthAtFullSize > availableSize.Width)
        {
            double scaleThatFits = availableSize.Width / widthAtFullSize;
            scale = Math.Max(SmallestScale, scaleThatFits);
            if (scaleThatFits < SmallestScale)
            {
                // Still too wide at the smallest scale: the child is measured at the
                // width it will have, so that it folds or wraps as it does by itself.
                child.Measure(new Size(availableSize.Width / scale, double.PositiveInfinity));
            }
        }

        double width = child.DesiredSize.Width * scale;
        return new Size(double.IsFinite(availableSize.Width) ? Math.Min(width, availableSize.Width) : width, child.DesiredSize.Height * scale);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count != 1)
        {
            return finalSize;
        }

        UIElement child = Children[0];
        if (!ReferenceEquals(child.RenderTransform, scaleOfTheChild))
        {
            child.RenderTransform = scaleOfTheChild;
        }

        scaleOfTheChild.ScaleX = scale;
        scaleOfTheChild.ScaleY = scale;

        // In the child's own units. Never narrower than the child asked for: a width a
        // fraction short, from rounding, would make the breadcrumb fold a step that fits.
        double widthInUnitsOfTheChild = Math.Max(finalSize.Width / scale, child.DesiredSize.Width);
        child.Arrange(new Rect(0, 0, widthInUnitsOfTheChild, finalSize.Height / scale));
        return finalSize;
    }
}
