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

    /// <summary>When the example now playing, if any, ends.</summary>
    private DateTimeOffset lookupViewExampleEndsAt = DateTimeOffset.MinValue;

    /// <summary>True while code sets the Now and After choice, so that it is not taken for a press.</summary>
    private bool isLookupViewMomentBeingSet;

    /// <summary>How long the example takes along one leg, and how long each leg takes to be drawn in.</summary>
    private static readonly TimeSpan LookupViewTimePerLeg = TimeSpan.FromMilliseconds(320);

    /// <summary>The pause between one pass of the example and the next.</summary>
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
            // Drawing again removes the example in flight, so one still running starts over
            // rather than stopping half-way; one that has finished stays finished.
            DrawLookupView(playTheExample: DateTimeOffset.UtcNow < lookupViewExampleEndsAt);
        }
    }

    private void OnLookupViewMomentChanged(object sender, SelectionChangedEventArgs selectionChange)
    {
        if (isLookupViewMomentBeingSet || LookupViewMomentButtons.SelectedIndex < 0)
        {
            return;
        }

        // RadioButtons raises this after the code that set the choice has returned, so the
        // flag above is already clear: a choice that is the one drawn is no press.
        LookupViewMoment chosen = (LookupViewMoment)LookupViewMomentButtons.SelectedIndex;
        if (chosen == lookupViewMoment)
        {
            return;
        }

        lookupViewMoment = chosen;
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
        HideFromScreenReaders(drawing.Layout);

        // The drawing has no size, and its stops no places, until it is laid out. A new
        // element always raises one SizeChanged when it is, which the host would not for
        // a drawing of the size the last one had: that is why Send an example plays again.
        bool isToPlay = playTheExample && WindowsUiSettings.AnimationsEnabled;
        if (!isToPlay)
        {
            lookupViewExampleEndsAt = DateTimeOffset.MinValue;
        }
        else
        {
            // Until the drawing is laid out and the example's real length is known, a draw
            // that comes in between (Home changing) still counts as one in flight.
            lookupViewExampleEndsAt = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(10);
        }
        drawing.Layout.SizeChanged += (_, _) =>
        {
            DrawLookupViewFork(drawing);
            if (isToPlay)
            {
                isToPlay = false;
                lookupViewExampleEndsAt = DateTimeOffset.UtcNow + PlayLookupViewExample(view, drawing, stepTexts);
            }
        };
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

        /// <summary>For each branch, the empty column beside its first stop, where the fork's side line runs.</summary>
        public List<FrameworkElement> BranchGutters { get; } = [];

        /// <summary>Every line of the fork, for taking it away before it is drawn again.</summary>
        public List<Line> AllForkLines { get; } = [];

        /// <summary>The part of the fork every connection shares: down from Name rules, across, and down the side.</summary>
        public List<Line> TrunkLines { get; } = [];

        /// <summary>For each branch, the line that leads in to its first stop.</summary>
        public List<List<Line>> BranchLines { get; } = [];

        /// <summary>For each branch, the points a dot passes from Name rules to the connection.</summary>
        public List<List<Vector2>> ForkPoints { get; } = [];

        /// <summary>The lines a dot to this branch lights as it goes.</summary>
        public IEnumerable<Line> ForkLinesFor(int branch)
        {
            return TrunkLines.Concat(BranchLines[branch]);
        }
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

        // The fork leaves Name rules below its label with a gap, as a glyph keeps one from
        // its label, and its bus runs clear of the labels and of "On the network".
        double forkGap = 6 * textScale;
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
                leadRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 32 * textScale });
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

        leadRow.Margin = new Thickness(0, 0, 0, 2 * forkGap);
        layout.Children.Add(leadRow);
        bool hasOrderMarks = view.Branches.Any(branch => branch.Line.OrderNumber is not null);
        double gutterWidth = 24 * textScale;

        // Level with the first stops, so that the fork's side line runs in the empty column to their left.
        TextBlock networkLabel = CreateLookupViewSectionLabel("On the network");
        networkLabel.Margin = new Thickness((hasOrderMarks ? orderMarkWidth : 0) + gutterWidth, 0, 0, 0);
        layout.Children.Add(networkLabel);
        List<FrameworkElement> branchGutters = [];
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
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gutterWidth) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border gutter = new() { Height = 1 };
            Grid.SetColumn(gutter, 1);
            row.Children.Add(gutter);
            branchGutters.Add(gutter);
            if (line.OrderNumber is int orderNumber)
            {
                Border orderMark = CreatePathOrderMark(orderNumber, textScale);
                row.Children.Add(orderMark);
            }

            string startGlyph = line.StartCategory is DnsGuardian.Core.Adapters.AdapterCategory category ? GetConnectionKindGlyph(category) : "\uE71C";
            FrameworkElement start = CreatePathStop(line.StartLabel, CreatePathGlyph(startGlyph, PathIconSize * textScale), stopWidth, textScale, line.StartHoverText);
            Grid.SetColumn(start, 2);
            row.Children.Add(start);

            List<FrameworkElement> stops = [start];
            List<FrameworkElement> legs = [];
            for (int index = 0; index < line.Stops.Count; index++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = shortestLeg });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement leg = CreatePathStretch(line.Stretches[index], textScale, PathRowHeight * textScale);
                Grid.SetColumn(leg, (index * 2) + 3);
                row.Children.Add(leg);
                legs.Add(leg);

                PathStop stop = line.Stops[index];
                bool isTheDnsService = index == line.Stops.Count - 1;
                FrameworkElement sign = isTheDnsService ? CreatePathEndMark(line.EndMark, textScale) : CreatePathGlyph(FindFirstStopGlyph(stop.Place), PathIconSize * textScale);
                double labelReach = stop.Kind == PathStopKind.BeingChecked ? 10 * textScale : 0;
                FrameworkElement stopElement = CreatePathStop(stop.Label, sign, stopWidth, textScale, stop.HoverText, labelReach);
                Grid.SetColumn(stopElement, (index * 2) + 4);
                row.Children.Add(stopElement);
                stops.Add(stopElement);
            }

            layout.Children.Add(row);
            branchStops.Add(stops);
            branchLegs.Add(legs);
        }

        Canvas dotLayer = new() { IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(dotLayer, AccessibilityView.Raw);
        LookupViewDrawing drawing = new(layout, dotLayer, leadStops, leadLegs, branchStops, branchLegs);
        drawing.BranchGutters.AddRange(branchGutters);
        return drawing;
    }

    private static TextBlock CreateLookupViewSectionLabel(string text)
    {
        return new TextBlock { Text = text, Style = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"] };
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

    /// <summary>The time the example takes along a leg that joins two stops, and along a piece of the fork that leaves Name rules.</summary>
    private static readonly TimeSpan LookupViewTimePerForkPiece = TimeSpan.FromMilliseconds(110);

    /// <summary>How many pieces the fork from Name rules to a connection has: down, across, down the side, and in.</summary>
    private const int LookupViewForkPieces = 4;

    /// <summary>
    /// Plays the example, one pass after another (the example name first, then each rule
    /// for some names with its own name): a dot carrying the pass's name goes along the
    /// route, down the fork from Name rules to each connection the lookup is sent to, and
    /// on, while each leg it reaches is drawn in with the clip Home's reveal uses. Where
    /// several connections are asked, a dot goes down each at the same moment, as Windows
    /// was measured to ask them. Each sentence lights when its pass reaches the stop it
    /// speaks of. Once, never looped; the finished drawing is what stays.
    /// </summary>
    /// <returns>How long the example takes.</returns>
    private static TimeSpan PlayLookupViewExample(LookupView view, LookupViewDrawing drawing, List<TextBlock> stepTexts)
    {
        Canvas dotLayer = drawing.DotLayer;
        double textScale = new global::Windows.UI.ViewManagement.UISettings().TextScaleFactor;
        double dotSize = 12 * textScale;
        TimeSpan legTime = LookupViewTimePerLeg;
        int leadCount = drawing.LeadStops.Count;
        int hostsStop = view.Lead.ToList().FindIndex(stop => stop.Kind == LookupViewLeadKind.HostsFile);
        int firstBranchPoint = leadCount + LookupViewForkPieces + 1;

        HashSet<FrameworkElement> legsAlreadyDrawn = [];
        HashSet<Line> forkLinesAlreadyShown = [];
        List<TimeSpan> passStarts = [];
        Dictionary<(int Pass, int Branch), List<TimeSpan>> arrivals = [];
        TimeSpan passStart = TimeSpan.Zero;
        for (int passIndex = 0; passIndex < view.Passes.Count; passIndex++)
        {
            LookupViewPass pass = view.Passes[passIndex];
            passStarts.Add(passStart);
            TimeSpan longestWay = TimeSpan.Zero;
            List<Vector2> leadPoints = [.. drawing.LeadStops.Select(stop => FindCenterOfStopSign(stop, dotLayer, textScale))];

            // Where the hosts file answers, the lookup ends at its stop and goes no further.
            List<int?> ways = pass.BranchIndexes.Count == 0 ? [null] : [.. pass.BranchIndexes.Select(index => (int?)index)];
            bool isFirstWay = true;
            foreach (int? branchIndex in ways)
            {
                List<Vector2> points;
                List<TimeSpan> pieceTimes = [];
                if (branchIndex is int branch)
                {
                    points = [.. leadPoints, .. drawing.ForkPoints[branch], .. drawing.BranchStops[branch].Select(stop => FindCenterOfStopSign(stop, dotLayer, textScale))];
                    for (int piece = 0; piece < points.Count - 1; piece++)
                    {
                        bool isOnTheFork = piece >= leadCount - 1 && piece < firstBranchPoint - 1;
                        pieceTimes.Add(isOnTheFork ? LookupViewTimePerForkPiece : legTime);
                    }
                }
                else
                {
                    int lastStop = hostsStop >= 0 ? hostsStop : leadCount - 1;
                    points = [.. leadPoints.Take(lastStop + 1)];
                    pieceTimes = [.. Enumerable.Repeat(legTime, points.Count - 1)];
                }

                List<TimeSpan> arrivalTimes = [TimeSpan.Zero];
                foreach (TimeSpan pieceTime in pieceTimes)
                {
                    arrivalTimes.Add(arrivalTimes[^1] + pieceTime);
                }

                arrivals[(passIndex, branchIndex ?? -1)] = arrivalTimes;
                for (int piece = 0; piece < pieceTimes.Count; piece++)
                {
                    FrameworkElement? leg = null;
                    if (piece < leadCount - 1)
                    {
                        leg = drawing.LeadLegs[piece];
                    }
                    else if (branchIndex is int forkBranch && piece >= firstBranchPoint - 1 && piece - (firstBranchPoint - 1) < drawing.BranchLegs[forkBranch].Count)
                    {
                        leg = drawing.BranchLegs[forkBranch][piece - (firstBranchPoint - 1)];
                    }

                    if (leg is not null && legsAlreadyDrawn.Add(leg))
                    {
                        RevealLookupViewLeg(leg, passStart + arrivalTimes[piece], pieceTimes[piece]);
                    }
                }

                if (branchIndex is int shownBranch)
                {
                    foreach (Line line in drawing.ForkLinesFor(shownBranch))
                    {
                        if (forkLinesAlreadyShown.Add(line))
                        {
                            FadeLookupViewLineIn(line, passStart + arrivalTimes[leadCount - 1], LookupViewTimePerForkPiece * 2);
                        }
                    }
                }

                StartLookupViewDot(dotLayer, points, pieceTimes, dotSize, textScale, passStart, isFirstWay ? pass.Name : null);
                isFirstWay = false;
                longestWay = longestWay > arrivalTimes[^1] ? longestWay : arrivalTimes[^1];
            }

            passStart += longestWay + LookupViewPauseBetweenLookups;
        }

        for (int index = 0; index < stepTexts.Count; index++)
        {
            LookupViewStep step = view.Steps[index];
            TimeSpan reached = passStarts[step.PassIndex];
            if (step.BranchIndex < 0)
            {
                reached += arrivals.TryGetValue((step.PassIndex, view.Passes[step.PassIndex].BranchIndexes.Count == 0 ? -1 : view.Passes[step.PassIndex].BranchIndexes[0]), out List<TimeSpan>? leadArrivals) && step.StopIndex < leadArrivals.Count
                    ? leadArrivals[step.StopIndex]
                    : TimeSpan.Zero;
            }
            else if (arrivals.TryGetValue((step.PassIndex, step.BranchIndex), out List<TimeSpan>? branchArrivals) && firstBranchPoint - 1 + step.StopIndex < branchArrivals.Count)
            {
                reached += branchArrivals[firstBranchPoint - 1 + step.StopIndex];
            }

            Visual stepVisual = ElementCompositionPreview.GetElementVisual(stepTexts[index]);
            Compositor compositor = stepVisual.Compositor;
            stepVisual.Opacity = LookupViewStepNotYetReachedOpacity;
            ScalarKeyFrameAnimation light = compositor.CreateScalarKeyFrameAnimation();
            light.InsertKeyFrame(1f, 1f);
            light.Duration = TimeSpan.FromMilliseconds(200);
            light.DelayTime = reached;
            stepVisual.StartAnimation("Opacity", light);
        }

        return passStart;
    }

    /// <summary>Brings a line of the fork in after a delay.</summary>
    private static void FadeLookupViewLineIn(Line line, TimeSpan start, TimeSpan duration)
    {
        Visual visual = ElementCompositionPreview.GetElementVisual(line);
        visual.Opacity = 0f;
        ScalarKeyFrameAnimation fadeIn = visual.Compositor.CreateScalarKeyFrameAnimation();
        fadeIn.InsertKeyFrame(1f, 1f);
        fadeIn.Duration = duration;
        fadeIn.DelayTime = start;
        visual.StartAnimation("Opacity", fadeIn);
    }

    /// <summary>The middle of a stop's picture, in the dots' layer's own coordinates.</summary>
    private static Vector2 FindCenterOfStopSign(FrameworkElement stop, UIElement layer, double textScale)
    {
        global::Windows.Foundation.Point corner = stop.TransformToVisual(layer).TransformPoint(new global::Windows.Foundation.Point(0, 0));
        return new Vector2((float)(corner.X + (stop.ActualWidth / 2)), (float)(corner.Y + (PathRowHeight * textScale / 2)));
    }

    /// <summary>
    /// Draws the fork from Name rules to each connection: down from the stop, across to
    /// the side of the network rows, down that side, and in to each row. It is drawn
    /// after the drawing is laid out, and again where the layout changes, because its
    /// places are the stops' places. Plain lines: nobody on a network sees this part.
    /// </summary>
    private static void DrawLookupViewFork(LookupViewDrawing drawing)
    {
        double textScale = new global::Windows.UI.ViewManagement.UISettings().TextScaleFactor;
        Canvas layer = drawing.DotLayer;
        foreach (Line old in drawing.AllForkLines)
        {
            layer.Children.Remove(old);
        }

        drawing.AllForkLines.Clear();
        drawing.TrunkLines.Clear();
        drawing.BranchLines.Clear();
        drawing.ForkPoints.Clear();
        if (drawing.BranchStops.Count == 0)
        {
            return;
        }

        FrameworkElement nameRules = drawing.LeadStops[^1];
        Vector2 nameRulesCenter = FindCenterOfStopSign(nameRules, layer, textScale);
        float leadBottom = (float)(nameRules.TransformToVisual(layer).TransformPoint(new global::Windows.Foundation.Point(0, 0)).Y + nameRules.ActualHeight);
        float busY = leadBottom + (float)(12 * textScale);
        FrameworkElement firstGutter = drawing.BranchGutters[0];
        float gutterX = (float)(firstGutter.TransformToVisual(layer).TransformPoint(new global::Windows.Foundation.Point(0, 0)).X + (firstGutter.ActualWidth / 2));
        List<Vector2> rowCenters = [.. drawing.BranchStops.Select(stops => FindCenterOfStopSign(stops[0], layer, textScale))];
        float glyphReach = (float)(PathIconSize * textScale / 2);

        AddForkLine(drawing, drawing.TrunkLines, new Vector2(nameRulesCenter.X, leadBottom + (float)(6 * textScale)), new Vector2(nameRulesCenter.X, busY));
        AddForkLine(drawing, drawing.TrunkLines, new Vector2(nameRulesCenter.X, busY), new Vector2(gutterX, busY));
        AddForkLine(drawing, drawing.TrunkLines, new Vector2(gutterX, busY), new Vector2(gutterX, rowCenters[^1].Y));
        for (int branch = 0; branch < rowCenters.Count; branch++)
        {
            Vector2 glyphEdge = new(rowCenters[branch].X - glyphReach - 2, rowCenters[branch].Y);
            List<Line> branchLines = [];
            AddForkLine(drawing, branchLines, new Vector2(gutterX, rowCenters[branch].Y), glyphEdge);
            drawing.BranchLines.Add(branchLines);
            drawing.ForkPoints.Add([new Vector2(nameRulesCenter.X, busY), new Vector2(gutterX, busY), new Vector2(gutterX, rowCenters[branch].Y), glyphEdge]);
        }
    }

    private static void AddForkLine(LookupViewDrawing drawing, List<Line> into, Vector2 from, Vector2 to)
    {
        Line line = new()
        {
            X1 = from.X,
            Y1 = from.Y,
            X2 = to.X,
            Y2 = to.Y,
            IsHitTestVisible = false,
            Style = (Style)Application.Current.Resources["DnsGuardianPathNeutralLineStyle"],
        };
        drawing.DotLayer.Children.Insert(0, line);
        into.Add(line);
        drawing.AllForkLines.Add(line);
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

    /// <summary>
    /// Marks an element and everything inside it Raw. UI Automation still lists the
    /// children of a Raw container, so the labels of the drawing would be read as
    /// separate words before the sentences under it, which say the same facts whole.
    /// </summary>
    private static void HideFromScreenReaders(UIElement element)
    {
        AutomationProperties.SetAccessibilityView(element, AccessibilityView.Raw);
        if (element is Panel panel)
        {
            foreach (UIElement child in panel.Children)
            {
                HideFromScreenReaders(child);
            }
        }
        else if (element is Border { Child: { } borderChild })
        {
            HideFromScreenReaders(borderChild);
        }
    }

    /// <summary>
    /// A dot that goes along the points, one piece's time between each, and is gone at the
    /// end. It carries the name where one is given, above and beside it. Its colour is the
    /// text's: colour says encrypted or readable, never this.
    /// </summary>
    private static void StartLookupViewDot(Canvas dotLayer, List<Vector2> points, List<TimeSpan> pieceTimes, double dotSize, double textScale, TimeSpan start, string? name)
    {
        Canvas dot = new() { Width = dotSize, Height = dotSize, IsHitTestVisible = false };
        Ellipse disc = new() { Width = dotSize, Height = dotSize, IsHitTestVisible = false, Style = (Style)Application.Current.Resources["DnsGuardianLookupDotStyle"] };
        dot.Children.Add(disc);
        if (name is not null)
        {
            Border label = new()
            {
                Style = (Style)Application.Current.Resources["DnsGuardianLookupNameLabelStyle"],
                Child = new TextBlock { Text = name, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] },
            };
            Canvas.SetLeft(label, dotSize);
            Canvas.SetTop(label, -30 * textScale);
            dot.Children.Add(label);
        }

        HideFromScreenReaders(dot);
        dotLayer.Children.Add(dot);

        Visual visual = ElementCompositionPreview.GetElementVisual(dot);
        Compositor compositor = visual.Compositor;
        visual.Opacity = 0f;
        float radius = (float)(dotSize / 2);

        TimeSpan total = TimeSpan.Zero;
        foreach (TimeSpan pieceTime in pieceTimes)
        {
            total += pieceTime;
        }

        Vector3KeyFrameAnimation travel = compositor.CreateVector3KeyFrameAnimation();
        LinearEasingFunction linear = compositor.CreateLinearEasingFunction();
        TimeSpan reached = TimeSpan.Zero;
        for (int index = 0; index < points.Count; index++)
        {
            if (index > 0)
            {
                reached += pieceTimes[index - 1];
            }

            float progress = (float)(reached.TotalMilliseconds / total.TotalMilliseconds);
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
