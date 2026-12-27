using System.Numerics;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.HostsFile;
using DnsGuardian.Windows.HostsFile;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Shapes;

namespace DnsGuardian.App;

/// <summary>
/// The page "How a lookup travels" (owner, 2026-12-27; DNG-140): the route a lookup can
/// take from this PC, drawn with Home's own marks, and an example lookup that travels it.
/// The words come from <see cref="LookupViewDescriber"/>; this file only draws them. Nothing
/// here changes a DNS setting: its Secure my DNS button is Home's action. The only reading
/// that is new is the hosts file, made when the page opens and held in memory until the
/// page is left.
/// </summary>
public sealed partial class MainWindow
{
    private LookupViewMoment lookupViewMoment = LookupViewMoment.Now;

    /// <summary>The page opens on After where it is reached from "See what it changes".</summary>
    private bool doesLookupViewOpenOnAfter;

    /// <summary>The hosts file as read when the page was opened, or null: never kept after the page is left.</summary>
    private HostsFileReading? lookupViewHostsFile;

    /// <summary>True while code sets the Now and After choice, so that it is not taken for a press.</summary>
    private bool isLookupViewMomentBeingSet;

    /// <summary>How long the example takes along one leg, and how long each leg takes to be drawn in.</summary>
    private static readonly TimeSpan LookupViewTimePerLeg = TimeSpan.FromMilliseconds(320);

    /// <summary>The pause between the example's lookups, where a rule makes it play twice.</summary>
    private static readonly TimeSpan LookupViewPauseBetweenLookups = TimeSpan.FromMilliseconds(500);

    /// <summary>The example's step sentences before it reaches them, dimmed so that the lit one stands out.</summary>
    private const float LookupViewStepNotYetReachedOpacity = 0.55f;

    private async void OpenLookupView(LookupViewMoment moment)
    {
        lookupViewMoment = doesLookupViewOpenOnAfter ? LookupViewMoment.After : moment;
        doesLookupViewOpenOnAfter = false;
        isLookupViewMomentBeingSet = true;
        LookupViewMomentButtons.SelectedIndex = (int)lookupViewMoment;
        isLookupViewMomentBeingSet = false;

        // Read off the interface thread, then drawn once, so that the page never draws twice.
        lookupViewHostsFile = await Task.Run(WindowsHostsFileReader.Read);
        if (LookupViewPage.Visibility != Visibility.Visible)
        {
            lookupViewHostsFile = null;
            return;
        }

        DrawLookupView(playTheExample: true);
    }

    /// <summary>Takes the hosts file's names out of memory and gives Home back the marks this page's drawing borrowed.</summary>
    private void LeaveLookupView()
    {
        lookupViewHostsFile = null;
        LookupViewDrawingHost.Children.Clear();
        LookupViewStepsPanel.Children.Clear();
        LookupViewNotesPanel.Children.Clear();
        if (homeSummaryShown is not null)
        {
            ShowHomeConnectionCards(homeSummaryShown);
        }
    }

    /// <summary>Draws the page again after Home's drawing took the shared marks back, or after Text size changed.</summary>
    private void RefreshLookupViewIfOpen()
    {
        if (currentPage == AppPage.LookupView)
        {
            DrawLookupView(playTheExample: false);
        }
    }

    private void OnLookupViewMomentChanged(object sender, SelectionChangedEventArgs selectionChange)
    {
        if (isLookupViewMomentBeingSet || LookupViewMomentButtons.SelectedIndex < 0)
        {
            return;
        }

        lookupViewMoment = (LookupViewMoment)LookupViewMomentButtons.SelectedIndex;
        DrawLookupView(playTheExample: false);
    }

    private void OnLookupViewSendExampleClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        DrawLookupView(playTheExample: true);
    }

    /// <summary>"See what it changes" beside Secure my DNS: the page opens on After. It changes nothing.</summary>
    private void OnSeeWhatItChangesClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        doesLookupViewOpenOnAfter = true;
        RememberWhereThePageIsScrolledTo();
        if (currentPage != AppPage.Home)
        {
            pagesBehindCurrentPage.Add(currentPage);
        }

        ShowPage(AppPage.LookupView);
    }

    private LookupView DescribeLookupViewNow()
    {
        if (homeSummaryShown is null)
        {
            return LookupViewDescriber.Describe(HomeSummary.Checking, new LookupPathStrip([], 0, [], string.Empty), string.Empty, lookupViewHostsFile, lookupViewMoment);
        }

        LookupPathStrip strip = DescribeThePathNow(homeSummaryShown);
        string testedAt = quad9TestedAt?.ToString("t", System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
        return LookupViewDescriber.Describe(homeSummaryShown, strip, testedAt, lookupViewHostsFile, lookupViewMoment);
    }

    /// <summary>
    /// Draws the page: the route, the sentences under it, and, where asked and where
    /// Windows' animation effects are on, plays the example once. With effects off the
    /// finished drawing is shown at once and nothing moves.
    /// </summary>
    private void DrawLookupView(bool playTheExample)
    {
        LookupView view = DescribeLookupViewNow();
        LookupViewCaptionText.Text = view.Caption;
        LookupViewSecureMyDnsButton.Visibility = view.CanOfferSecureMyDns && !isDnsChangeRunning ? Visibility.Visible : Visibility.Collapsed;
        LookupViewSendExampleButton.IsEnabled = !view.IsEmpty;

        LookupViewDrawingHost.Children.Clear();
        LookupViewStepsPanel.Children.Clear();
        LookupViewNotesPanel.Children.Clear();
        LookupViewLeftOutText.Text = view.WhatIsLeftOut;
        AutomationProperties.SetFullDescription(LookupViewPage, view.SpokenDescription);

        List<TextBlock> stepTexts = [];
        foreach (LookupViewStep step in view.Steps)
        {
            TextBlock text = new() { Text = step.Text, TextWrapping = TextWrapping.Wrap };
            stepTexts.Add(text);
            LookupViewStepsPanel.Children.Add(text);
        }

        foreach (string note in view.Notes)
        {
            LookupViewNotesPanel.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap });
        }

        if (view.IsEmpty)
        {
            return;
        }

        LookupViewDrawing drawing = CreateLookupViewDrawing(view);
        LookupViewDrawingHost.Children.Add(drawing.Layout);
        LookupViewDrawingHost.Children.Add(drawing.DotLayer);

        if (playTheExample && WindowsUiSettings.AnimationsEnabled)
        {
            // The drawing has no size until it is laid out; the example is played from there.
            void PlayWhenLaidOut(object sender, SizeChangedEventArgs sizeChange)
            {
                LookupViewDrawingHost.SizeChanged -= PlayWhenLaidOut;
                PlayLookupViewExample(view, drawing, stepTexts);
            }

            LookupViewDrawingHost.SizeChanged += PlayWhenLaidOut;
            LookupViewDrawingHost.InvalidateMeasure();
        }
    }

    /// <summary>The elements of a drawn view that the example moves along or reveals.</summary>
    private sealed class LookupViewDrawing(Panel layout, Canvas dotLayer, List<FrameworkElement> leadStops, List<FrameworkElement> leadLegs, List<List<FrameworkElement>> branchStops, List<List<FrameworkElement>> branchLegs)
    {
        public Panel Layout { get; } = layout;

        public Canvas DotLayer { get; } = dotLayer;

        /// <summary>The stops on this PC, in order.</summary>
        public List<FrameworkElement> LeadStops { get; } = leadStops;

        /// <summary>The legs between them: one fewer than the stops.</summary>
        public List<FrameworkElement> LeadLegs { get; } = leadLegs;

        /// <summary>For each branch, its stops in order: the connection first, the DNS service last.</summary>
        public List<List<FrameworkElement>> BranchStops { get; } = branchStops;

        /// <summary>For each branch, its legs between those stops.</summary>
        public List<List<FrameworkElement>> BranchLegs { get; } = branchLegs;
    }

    private LookupViewDrawing CreateLookupViewDrawing(LookupView view)
    {
        pathImageIconsTaken.Clear();
        readableEyesDrawn = [];
        double textScale = new global::Windows.UI.ViewManagement.UISettings().TextScaleFactor;
        double stopWidth = 100 * textScale;
        double shortestLeg = 56 * textScale;
        double orderMarkWidth = 28 * textScale;

        StackPanel layout = new() { Spacing = 14 };
        AutomationProperties.SetAccessibilityView(layout, AccessibilityView.Raw);
        layout.Children.Add(CreateLookupViewSectionLabel("On this PC"));

        Grid leadRow = new();
        List<FrameworkElement> leadStops = [];
        List<FrameworkElement> leadLegs = [];
        for (int index = 0; index < view.Lead.Count; index++)
        {
            LookupViewLead lead = view.Lead[index];
            if (index > 0)
            {
                leadRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = shortestLeg });
                FrameworkElement leg = CreateLookupViewLeadLeg(textScale);
                Grid.SetColumn(leg, leadRow.ColumnDefinitions.Count - 1);
                leadRow.Children.Add(leg);
                leadLegs.Add(leg);
            }

            leadRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string? hover = lead.Kind == LookupViewLeadKind.HostsFile ? DescribeHostsFileForHover(lead.HoverText) : lead.HoverText;
            FrameworkElement stop = CreatePathStop(lead.Label, CreatePathGlyph(FindLookupViewLeadGlyph(lead.Kind), PathIconSize * textScale), stopWidth, textScale, hover);
            Grid.SetColumn(stop, leadRow.ColumnDefinitions.Count - 1);
            leadRow.Children.Add(stop);
            leadStops.Add(stop);
        }

        layout.Children.Add(leadRow);
        layout.Children.Add(CreateLookupViewSectionLabel("On the network"));

        bool hasOrderMarks = view.Branches.Any(branch => branch.Line.OrderNumber is not null);
        List<List<FrameworkElement>> branchStops = [];
        List<List<FrameworkElement>> branchLegs = [];
        for (int branchIndex = 0; branchIndex < view.Branches.Count; branchIndex++)
        {
            LookupPathLine line = view.Branches[branchIndex].Line;
            if (branchIndex > 0)
            {
                layout.Children.Add(CreatePathHairline());
            }

            Grid row = new();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(hasOrderMarks ? orderMarkWidth : 0) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (line.OrderNumber is int orderNumber)
            {
                Border orderMark = CreatePathOrderMark(orderNumber, textScale);
                row.Children.Add(orderMark);
            }

            string startGlyph = line.StartCategory is DnsGuardian.Core.Adapters.AdapterCategory category ? GetConnectionKindGlyph(category) : "\uE71C";
            FrameworkElement start = CreatePathStop(line.StartLabel, CreatePathGlyph(startGlyph, PathIconSize * textScale), stopWidth, textScale, line.StartHoverText);
            Grid.SetColumn(start, 1);
            row.Children.Add(start);

            List<FrameworkElement> stops = [start];
            List<FrameworkElement> legs = [];
            for (int index = 0; index < line.Stops.Count; index++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = shortestLeg });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement leg = CreatePathStretch(line.Stretches[index], textScale, PathRowHeight * textScale);
                Grid.SetColumn(leg, (index * 2) + 2);
                row.Children.Add(leg);
                legs.Add(leg);

                PathStop stop = line.Stops[index];
                bool isTheDnsService = index == line.Stops.Count - 1;
                FrameworkElement sign = isTheDnsService ? CreatePathEndMark(line.EndMark, textScale) : CreatePathGlyph(FindFirstStopGlyph(stop.Place), PathIconSize * textScale);
                double labelReach = stop.Kind == PathStopKind.BeingChecked ? 10 * textScale : 0;
                FrameworkElement stopElement = CreatePathStop(stop.Label, sign, stopWidth, textScale, stop.HoverText, labelReach);
                Grid.SetColumn(stopElement, (index * 2) + 3);
                row.Children.Add(stopElement);
                stops.Add(stopElement);
            }

            layout.Children.Add(row);
            branchStops.Add(stops);
            branchLegs.Add(legs);
        }

        Canvas dotLayer = new() { IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(dotLayer, AccessibilityView.Raw);
        return new LookupViewDrawing(layout, dotLayer, leadStops, leadLegs, branchStops, branchLegs);
    }

    private static TextBlock CreateLookupViewSectionLabel(string text)
    {
        return new TextBlock { Text = text, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"] };
    }

    /// <summary>
    /// A leg on this PC: a plain line with no mark, because nobody on a network can see it.
    /// A leg's mark is a claim about what others can read, and none can read this.
    /// </summary>
    private static Grid CreateLookupViewLeadLeg(double textScale)
    {
        Grid leg = new() { Height = PathRowHeight * textScale, VerticalAlignment = VerticalAlignment.Top };
        leg.Children.Add(new Line
        {
            X1 = 0,
            X2 = 1,
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Fill,
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["DnsGuardianPathNeutralLineStyle"],
        });
        return leg;
    }

    private static string FindLookupViewLeadGlyph(LookupViewLeadKind kind)
    {
        return kind switch
        {
            LookupViewLeadKind.App => "\uE71D",
            LookupViewLeadKind.Windows => "\uE770",
            LookupViewLeadKind.HostsFile => "\uE8A5",
            _ => "\uE71C",
        };
    }

    /// <summary>The hosts file stop's hover text: how many names, and the names themselves, which are shown in this window only.</summary>
    private string? DescribeHostsFileForHover(string? count)
    {
        if (lookupViewHostsFile is null || lookupViewHostsFile.NameCount == 0)
        {
            return count;
        }

        const int MostNamesShown = 20;
        string names = string.Join(", ", lookupViewHostsFile.Names.Take(MostNamesShown));
        string more = lookupViewHostsFile.NameCount > MostNamesShown ? $" and {lookupViewHostsFile.NameCount - MostNamesShown} more" : string.Empty;
        return $"{count}\n{names}{more}";
    }

    /// <summary>
    /// Plays the example: a dot goes along the route while each leg it reaches is drawn in
    /// with the same clip Home's reveal uses, and the sentences light in time. With a rule
    /// it plays twice, the rule's name first. Where several connections are asked, a dot
    /// goes along each at the same moment, as Windows was measured to ask them. Once, never
    /// looped; the finished drawing is what stays.
    /// </summary>
    private static void PlayLookupViewExample(LookupView view, LookupViewDrawing drawing, List<TextBlock> stepTexts)
    {
        Canvas dotLayer = drawing.DotLayer;
        double textScale = new global::Windows.UI.ViewManagement.UISettings().TextScaleFactor;
        double dotSize = 12 * textScale;
        TimeSpan legTime = LookupViewTimePerLeg;

        // Legs that a lookup in the example never travels stay drawn; the rest are hidden
        // until it reaches them.
        HashSet<FrameworkElement> legsAlreadyDrawn = [];
        TimeSpan passStart = TimeSpan.Zero;
        foreach (LookupViewPass pass in view.Passes)
        {
            if (pass.BranchIndexes.Count == 0)
            {
                continue;
            }

            int leadSegments = drawing.LeadStops.Count - 1;
            TimeSpan longestBranch = TimeSpan.Zero;
            foreach (int branchIndex in pass.BranchIndexes)
            {
                List<FrameworkElement> branchStops = drawing.BranchStops[branchIndex];
                List<FrameworkElement> branchLegs = drawing.BranchLegs[branchIndex];
                List<Vector2> points = [.. drawing.LeadStops.Select(stop => FindCenterOfStopSign(stop, dotLayer, textScale))];
                points.AddRange(branchStops.Select(stop => FindCenterOfStopSign(stop, dotLayer, textScale)));

                // One segment per step along the route: the legs on this PC, the move to the
                // connection (no leg), and the connection's own legs.
                int segments = points.Count - 1;
                for (int segment = 0; segment < segments; segment++)
                {
                    FrameworkElement? leg = segment < leadSegments ? drawing.LeadLegs[segment]
                        : segment == leadSegments ? null
                        : branchLegs[segment - leadSegments - 1];
                    if (leg is not null && legsAlreadyDrawn.Add(leg))
                    {
                        RevealLookupViewLeg(leg, passStart + (legTime * segment), legTime);
                    }
                }

                StartLookupViewDot(dotLayer, points, dotSize, passStart, legTime);
                TimeSpan thisBranch = legTime * segments;
                if (thisBranch > longestBranch)
                {
                    longestBranch = thisBranch;
                }
            }

            passStart += longestBranch + LookupViewPauseBetweenLookups;
        }

        // The sentences light one after another across the whole example.
        TimeSpan total = passStart;
        for (int index = 0; index < stepTexts.Count; index++)
        {
            Visual stepVisual = ElementCompositionPreview.GetElementVisual(stepTexts[index]);
            Compositor compositor = stepVisual.Compositor;
            stepVisual.Opacity = LookupViewStepNotYetReachedOpacity;
            ScalarKeyFrameAnimation light = compositor.CreateScalarKeyFrameAnimation();
            light.InsertKeyFrame(1f, 1f);
            light.Duration = TimeSpan.FromMilliseconds(200);
            light.DelayTime = total * ((double)index / Math.Max(stepTexts.Count, 1));
            stepVisual.StartAnimation("Opacity", light);
        }
    }

    /// <summary>The middle of a stop's picture, in the dots' layer's own coordinates.</summary>
    private static Vector2 FindCenterOfStopSign(FrameworkElement stop, UIElement layer, double textScale)
    {
        global::Windows.Foundation.Point corner = stop.TransformToVisual(layer).TransformPoint(new global::Windows.Foundation.Point(0, 0));
        return new Vector2((float)(corner.X + (stop.ActualWidth / 2)), (float)(corner.Y + (PathRowHeight * textScale / 2)));
    }

    /// <summary>Takes a leg's cover away from its start to its end, after a delay, with Windows' decelerate curve, as Home's reveal does.</summary>
    private static void RevealLookupViewLeg(FrameworkElement leg, TimeSpan start, TimeSpan duration)
    {
        if (leg.ActualWidth <= 0)
        {
            return;
        }

        Visual visual = ElementCompositionPreview.GetElementVisual(leg);
        Compositor compositor = visual.Compositor;
        InsetClip clip = compositor.CreateInsetClip();
        clip.RightInset = (float)leg.ActualWidth;
        visual.Clip = clip;

        ScalarKeyFrameAnimation uncover = compositor.CreateScalarKeyFrameAnimation();
        uncover.InsertKeyFrame(1f, 0f, compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f)));
        uncover.Duration = duration;
        uncover.DelayTime = start;
        uncover.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        CompositionScopedBatch batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        clip.StartAnimation("RightInset", uncover);
        batch.End();

        // Removed at the end so that nothing stays cut: the glow's round ends reach past the leg.
        batch.Completed += (_, _) => visual.Clip = null;
    }

    /// <summary>A dot that goes along the points, one leg's time between each, and is gone at the end. Its colour is the text's: colour says encrypted or readable, never this.</summary>
    private static void StartLookupViewDot(Canvas dotLayer, List<Vector2> points, double dotSize, TimeSpan start, TimeSpan legTime)
    {
        Ellipse dot = new()
        {
            Width = dotSize,
            Height = dotSize,
            Fill = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
            IsHitTestVisible = false,
        };
        dotLayer.Children.Add(dot);

        Visual visual = ElementCompositionPreview.GetElementVisual(dot);
        Compositor compositor = visual.Compositor;
        visual.Opacity = 0f;
        float radius = (float)(dotSize / 2);

        TimeSpan total = legTime * (points.Count - 1);
        Vector3KeyFrameAnimation travel = compositor.CreateVector3KeyFrameAnimation();
        LinearEasingFunction linear = compositor.CreateLinearEasingFunction();
        for (int index = 0; index < points.Count; index++)
        {
            float progress = index / (float)(points.Count - 1);
            travel.InsertKeyFrame(progress, new Vector3(points[index].X - radius, points[index].Y - radius, 0f), linear);
        }

        travel.Duration = total;
        travel.DelayTime = start;

        ScalarKeyFrameAnimation fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 1f);
        fade.InsertKeyFrame(0.96f, 1f);
        fade.InsertKeyFrame(1f, 0f);
        fade.Duration = total;
        fade.DelayTime = start;

        visual.StartAnimation("Offset", travel);
        visual.StartAnimation("Opacity", fade);
    }
}
