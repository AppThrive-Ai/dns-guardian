using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.ManagedEnvironment;
using DnsGuardian.Core.Profiles;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace DnsGuardian.App;

/// <summary>
/// What the window teaches where lookups can be read (decision 178): the panel the eye on
/// a readable stretch opens, the line that says what a named provider's own policy states
/// about logging IP addresses, and the statement on Details. The words are chosen in Core;
/// this file only draws them. Nothing here changes a DNS setting or contacts a network:
/// the panel's Secure my DNS is Home's own button, and the policy's page opens in the
/// person's browser only when they press its link.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The signs of an organization found at the last reading, one sentence each.</summary>
    private string[] organizationSignsShown = [];

    /// <summary>The eyes of the drawing now shown, in the order of its rows.</summary>
    private List<Button> readableEyesDrawn = [];
    private int indexOfEyeWaitingForFocus = -1;
    private int placeOfEyeWithOpenPanel = -1;
    private Flyout? readableStretchPanelOpen;

    /// <summary>The line last drawn under Home's path, so that an unchanged one is not drawn again and the press in it keeps the keyboard focus.</summary>
    private IpLoggingLine? ipLoggingLineShown;

    private readonly List<Border> loggingLineHostsOnDetails = [];

    /// <summary>The words of the app's two small prints: one for the quote's source, one for what the app cannot do.</summary>
    private const string CannotVerifyAPolicy = "DNS Guardian cannot verify what a provider does.";

    private static Style? presenterStyleThatLeavesScrollingToTheContent;

    /// <summary>
    /// The look of a pop-up whose content is a scroll area of its own: the eye's panel and
    /// the policy's quote.
    /// </summary>
    /// <remarks>
    /// A Flyout's presenter puts its content in a ScrollViewer of its own, which measures the
    /// content at unlimited height. In a window shorter than the pop-up, as the smallest window
    /// is at a large Text size, Windows makes the pop-up shorter to keep it in the window, but
    /// the content's scroll area keeps its full MaxHeight and the presenter shows only part of
    /// it: the panel opens with its title cut off at the window's top edge, and scrolled to its
    /// end it hides the lower edge of its button. With the presenter's vertical scrolling off,
    /// the content's scroll area is given the pop-up's height and scrolls within it. Where the
    /// pop-up fits, nothing changes. Everything else is the default look.
    /// </remarks>
    private static Style PresenterStyleThatLeavesScrollingToTheContent
    {
        get
        {
            if (presenterStyleThatLeavesScrollingToTheContent is null)
            {
                Style presenterStyle = new(typeof(FlyoutPresenter))
                {
                    BasedOn = (Style)Application.Current.Resources["DefaultFlyoutPresenterStyle"],
                };
                presenterStyle.Setters.Add(new Setter(ScrollViewer.VerticalScrollModeProperty, ScrollMode.Disabled));
                presenterStyle.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
                presenterStyleThatLeavesScrollingToTheContent = presenterStyle;
            }

            return presenterStyleThatLeavesScrollingToTheContent;
        }
    }

    /// <summary>
    /// The eye on a row's first readable stretch, as a button. The panel is built when it
    /// opens, from what is true then, and opens only on a press: the eye takes the keyboard's
    /// Enter and Space, a touch and a screen reader's invoke alike.
    /// </summary>
    private Button CreateReadableStretchEye(UIElement glyph, LookupPathLine line)
    {
        Flyout flyout = new() { Placement = FlyoutPlacementMode.Bottom, FlyoutPresenterStyle = PresenterStyleThatLeavesScrollingToTheContent };
        int placeOfThisEye = readableEyesDrawn.Count;
        flyout.Opening += (_, _) =>
        {
            placeOfEyeWithOpenPanel = placeOfThisEye;
            readableStretchPanelOpen = flyout;
            ReadableStretchHelp? help = homeSummaryShown is null
                ? null
                : ReadableStretchHelp.Make(line, homeSummaryShown, CreateReadableStretchSituation());
            flyout.Content = help is null ? new TextBlock { Text = string.Empty } : CreateReadableStretchPanel(help, flyout);
            if (flyout.Content is ScrollViewer panelViewer)
            {
                void StartAtTheTitle(object? sender, object arguments)
                {
                    flyout.Opened -= StartAtTheTitle;

                    // The first control to take the focus is the last one, which scrolls a
                    // panel taller than the window past its title. Queued, so that it
                    // runs after that scroll.
                    DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                    {
                        if (panelViewer.ScrollableHeight > 0)
                        {
                            panelViewer.IsTabStop = true;
                            AutomationProperties.SetName(panelViewer, help!.Title);
                            panelViewer.Focus(FocusState.Programmatic);
                            panelViewer.ChangeView(null, 0, null, disableAnimation: true);
                        }
                    });
                }

                flyout.Opened += StartAtTheTitle;
            }
        };

        Button eye = new()
        {
            Content = glyph,
            Style = (Style)Application.Current.Resources["DnsGuardianQuietButtonStyle"],
            Padding = new Thickness(2),
            MinWidth = 0,
            MinHeight = 0,
            Flyout = flyout,
        };
        readableEyesDrawn.Add(eye);
        flyout.Closed += (_, _) =>
        {
            placeOfEyeWithOpenPanel = -1;
            readableStretchPanelOpen = null;

            // The reading can redraw the path while the panel is open. Closing the panel
            // would then return the focus to an eye that is gone (decision 158 b).
            if (readableEyesDrawn.Contains(eye))
            {
                return;
            }

            if (placeOfThisEye < readableEyesDrawn.Count)
            {
                readableEyesDrawn[placeOfThisEye].Focus(FocusState.Programmatic);
            }
            else
            {
                RestFocusOnThePage(isHomeShown: true);
            }
        };
        AutomationProperties.SetName(eye, ReadableStretchHelp.AccessibilityName);
        AutomationProperties.SetHelpText(eye, ReadableStretchHelp.HoverText);
        ToolTipService.SetToolTip(eye, ReadableStretchHelp.HoverText);
        return eye;
    }

    /// <summary>
    /// Closes the open panel before its eye is replaced: it would otherwise go on showing the
    /// earlier reading's words, and its place would pull the focus at every later drawing.
    /// </summary>
    private void HideTheOpenReadableStretchPanel()
    {
        readableStretchPanelOpen?.Hide();
        readableStretchPanelOpen = null;
        placeOfEyeWithOpenPanel = -1;
    }

    /// <summary>
    /// The place in the drawing of the eye that has the keyboard focus, or -1. The drawing
    /// is made again at every reading, and an eye that had the focus is taken away with the
    /// old one (acceptance point FS, decision 158 b).
    /// </summary>
    private int FindIndexOfEyeWithFocus()
    {
        if (Content?.XamlRoot is null)
        {
            return -1;
        }

        // While a panel is open the focus is inside it, and the eye it belongs to is the one to come back to.
        int placeOfEyeWithFocus = readableEyesDrawn.IndexOf(FocusManager.GetFocusedElement(Content.XamlRoot) as Button ?? new Button());
        return placeOfEyeWithFocus >= 0 ? placeOfEyeWithFocus : placeOfEyeWithOpenPanel;
    }

    /// <summary>
    /// Gives the focus to the eye that takes the place of the one that had it, once it is laid out.
    /// </summary>
    /// <remarks>
    /// One reading can draw the path twice (the observation, then Quad9's test), and the first
    /// drawing is replaced before it is laid out, so its eye never loads. The place stays
    /// pending until an eye has taken the focus, or none is left to take it.
    /// </remarks>
    private void GiveFocusToTheNewEye()
    {
        if (indexOfEyeWaitingForFocus < 0)
        {
            return;
        }

        // Where the stretch is no longer readable (as after Secure my DNS in the panel) there is
        // no new eye, and the page already has the focus.
        if (indexOfEyeWaitingForFocus >= readableEyesDrawn.Count)
        {
            indexOfEyeWaitingForFocus = -1;
            return;
        }

        Button newEye = readableEyesDrawn[indexOfEyeWaitingForFocus];
        newEye.Loaded += (_, _) =>
        {
            newEye.Focus(FocusState.Programmatic);
            indexOfEyeWaitingForFocus = -1;
        };
    }

    private ReadableStretchSituation CreateReadableStretchSituation()
    {
        HomeRecommendation? recommendation = homeSummaryShown is null
            ? null
            : HomeRecommendationDescriber.Describe(homeSummaryShown, FindQuad9TestReportForWhatIsObserved(out _), isUseQuad9ConfirmedFirst);
        bool isUseQuad9Offered = recommendation is { Action: HomeRecommendationAction.UseQuad9 }
            && !isDnsChangeRunning
            && !isActionHeldBackByResult;
        string? changeInProgress = isDnsChangeRunning
            ? $"{ChangeProgressTitleText.Text} {ChangeProgressMessageText.Text}".Trim()
            : null;
        return new ReadableStretchSituation(isUseQuad9Offered, recommendation?.IsRecommended ?? false, organizationSignsShown, changeInProgress);
    }

    private ScrollViewer CreateReadableStretchPanel(ReadableStretchHelp help, Flyout flyout)
    {
        Style secondaryTextStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryTextBlockStyle"];
        StackPanel panel = new() { Spacing = 10, MaxWidth = 420 };

        TextBlock title = new() { Text = help.Title, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        panel.Children.Add(title);
        panel.Children.Add(new TextBlock { Text = help.Sentence, TextWrapping = TextWrapping.Wrap });
        if (help.FarEndSentence is not null)
        {
            panel.Children.Add(new TextBlock { Text = help.FarEndSentence, Style = secondaryTextStyle, TextWrapping = TextWrapping.Wrap });
        }

        if (!string.IsNullOrWhiteSpace(help.PhaseMessage))
        {
            panel.Children.Add(new TextBlock { Text = help.PhaseMessage, TextWrapping = TextWrapping.Wrap });
        }

        if (help.Caution.Count > 0)
        {
            StackPanel caution = new() { Spacing = 4 };
            foreach (string sentence in help.Caution)
            {
                caution.Children.Add(new TextBlock { Text = sentence, TextWrapping = TextWrapping.Wrap });
            }

            panel.Children.Add(new Border
            {
                Style = (Style)Application.Current.Resources["DnsGuardianCardStyle"],
                Child = caution,
            });
        }

        if (help.Steps.Count > 0)
        {
            TextBlock heading = new() { Text = help.Heading, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            panel.Children.Add(heading);
            for (int index = 0; index < help.Steps.Count; index++)
            {
                panel.Children.Add(new TextBlock { Text = $"{index + 1}. {help.Steps[index]}", TextWrapping = TextWrapping.Wrap });
            }
        }

        if (help.Paragraph is not null)
        {
            panel.Children.Add(new TextBlock { Text = help.Paragraph, TextWrapping = TextWrapping.Wrap });
        }

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (help.ShowsUseQuad9)
        {
            Button useQuad9 = new()
            {
                Style = (Style)Application.Current.Resources[help.IsUseQuad9Accent ? "AccentButtonStyle" : "DefaultButtonStyle"],
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HighContrastAdjustment = ElementHighContrastAdjustment.None,
                    Children =
                    {
                        new Controls.UacShield(),
                        new TextBlock { Text = ReadableStretchHelp.ButtonLabel },
                    },
                },
            };
            AutomationProperties.SetName(useQuad9, ReadableStretchHelp.ButtonLabel);
            useQuad9.Click += async (_, _) =>
            {
                flyout.Hide();
                await ApplyProfileChosenByUserAsync(DnsProfile.Quad9Secure);
            };
            buttons.Children.Add(useQuad9);
        }

        if (help.ShowsCheckAgainAndDetails)
        {
            Button checkAgain = new() { Content = "Check again" };
            checkAgain.Click += (_, _) =>
            {
                flyout.Hide();
                CheckAgain();
            };
            Button details = new() { Content = "Details", Tag = nameof(AppPage.Details) };
            details.Click += (sender, arguments) =>
            {
                flyout.Hide();
                OnPageLinkClicked(sender, arguments);
            };
            buttons.Children.Add(checkAgain);
            buttons.Children.Add(details);
        }

        if (help.UseQuad9Caption is not null)
        {
            panel.Children.Add(new TextBlock { Text = help.UseQuad9Caption, Style = secondaryTextStyle, TextWrapping = TextWrapping.Wrap });
        }

        if (buttons.Children.Count > 0)
        {
            panel.Children.Add(buttons);
        }

        // No height of its own (owner, 2026-12-22, decision 181): the panel is as tall as its words,
        // so at Text size 200% it shows whole, button included, in the window the app sizes for
        // Home, which never shrinks below that size. On a screen shorter than the panel it scrolls,
        // because its pop-up leaves the scrolling to it.
        return new ScrollViewer
        {
            Content = panel,

            // Room for the focus outline the scroll area draws when it holds the focus.
            Padding = new Thickness(8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled,
        };
    }

    /// <summary>
    /// One line of what the named provider's own policy states about logging IP addresses,
    /// with a press that opens the quote, the page and the day it was read; or "Not known"
    /// and why. The sentence says "states" and never the app's own claim.
    /// </summary>
    private static StackPanel CreateIpLoggingLineView(IpLoggingLine line, TextAlignment alignment)
    {
        Style secondaryCaptionStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"];
        StackPanel view = new() { Spacing = 2 };
        HorizontalAlignment horizontal = alignment == TextAlignment.Center ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        view.Children.Add(new TextBlock { Text = line.Sentence, TextWrapping = TextWrapping.Wrap, TextAlignment = alignment, HorizontalAlignment = horizontal });

        if (line.Statement is null)
        {
            view.Children.Add(new TextBlock { Text = line.Why, Style = secondaryCaptionStyle, TextWrapping = TextWrapping.Wrap, TextAlignment = alignment, HorizontalAlignment = horizontal });
            return view;
        }

        ProviderLoggingStatement statement = line.Statement;
        StackPanel quote = new() { Spacing = 8, MaxWidth = 420 };
        quote.Children.Add(new TextBlock { Text = $"\u201C{statement.Quote}\u201D", TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        quote.Children.Add(new HyperlinkButton { Content = "Read the policy", NavigateUri = statement.PrivacyPage, Padding = new Thickness(0) });
        quote.Children.Add(new TextBlock { Text = $"Read {statement.DateRead}. {CannotVerifyAPolicy}", Style = secondaryCaptionStyle, TextWrapping = TextWrapping.Wrap });

        HyperlinkButton press = new()
        {
            Content = IpLoggingLine.PressToOpenTheQuote,
            Padding = new Thickness(0),
            HorizontalAlignment = horizontal,
        };
        FlyoutBase.SetAttachedFlyout(press, new Flyout
        {
            Content = new ScrollViewer { Content = quote, MaxHeight = 400, HorizontalScrollMode = ScrollMode.Disabled },
            FlyoutPresenterStyle = PresenterStyleThatLeavesScrollingToTheContent,
        });
        press.Click += (_, _) => FlyoutBase.ShowAttachedFlyout(press);
        AutomationProperties.SetName(press, $"{IpLoggingLine.PressToOpenTheQuote}: {statement.Speaker}");
        view.Children.Add(press);
        return view;
    }

    /// <summary>Home's line under the path: who can record each name, then what the named provider states.</summary>
    private void ShowHomeLoggingLine(LookupPathStrip strip)
    {
        IpLoggingLine? line = IpLoggingLine.Make(strip);
        if (line is not null && line == ipLoggingLineShown && HomeLoggingLineHost.Visibility == Visibility.Visible)
        {
            return;
        }

        ipLoggingLineShown = line;
        HomeLoggingLineHost.Child = null;
        if (line is null)
        {
            HomeLoggingLineHost.Visibility = Visibility.Collapsed;
            return;
        }

        HomeLoggingLineHost.Child = CreateIpLoggingLineView(line, TextAlignment.Center);
        HomeLoggingLineHost.Visibility = Visibility.Visible;
    }

    /// <summary>The strip of paths as Home shows it now; Details takes each connection's logging line from it.</summary>
    private LookupPathStrip DescribeThePathNow(HomeSummary homeSummary)
    {
        DnsGuardian.Core.Quad9Test.Quad9TestReport? testReport = FindQuad9TestReportForWhatIsObserved(out bool isTestPending);
        string testedAt = quad9TestedAt?.ToString("t", System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
        return LookupPathDescriber.Describe(homeSummary, testReport, testedAt, isTestPending);
    }

    /// <summary>The statement and the logging line under a connection's facts on Details.</summary>
    private void AddWhatWindowsDoesWithTheServers(StackPanel cardPanel, HomeSummary homeSummary, LookupPathStrip pathStrip, HomeEvidenceRow evidenceRow)
    {
        string statement = ConnectionDnsStatement.Describe(homeSummary, evidenceRow);
        if (statement.Length > 0)
        {
            cardPanel.Children.Add(new TextBlock { Text = statement, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        }

        // A host the line is put in, so that it can be filled again when Quad9's test answers
        // without drawing the cards again.
        Border loggingLineHost = new() { Tag = evidenceRow };
        FillTheLoggingLine(loggingLineHost, homeSummary, pathStrip, evidenceRow);
        loggingLineHostsOnDetails.Add(loggingLineHost);
        cardPanel.Children.Add(loggingLineHost);
    }

    private static void FillTheLoggingLine(Border loggingLineHost, HomeSummary homeSummary, LookupPathStrip pathStrip, HomeEvidenceRow evidenceRow)
    {
        // Where a VPN or a rule is asked first, the connection's own servers are not
        // asked first, so the provider's policy is not the one that applies to its lookups.
        bool isAskedAfterSomethingElse = homeSummary.StateAtTheTop is DnsProtectionState.DnsViaVpn or DnsProtectionState.DnsViaRule;
        loggingLineHost.Child = !isAskedAfterSomethingElse && IpLoggingLine.ForConnection(pathStrip, evidenceRow) is IpLoggingLine line
            ? CreateIpLoggingLineView(line, TextAlignment.Left)
            : null;
        // A holder with no line would still be spaced by the card's panel.
        loggingLineHost.Visibility = loggingLineHost.Child is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Gives each connection's card on Details the line Home now gives that connection's row.
    /// Quad9's test answers after the cards are drawn, and the line behind a router depends on it.
    /// </summary>
    private void RefillTheLoggingLinesOnDetails(HomeSummary homeSummary)
    {
        LookupPathStrip pathStrip = DescribeThePathNow(homeSummary);
        foreach (Border loggingLineHost in loggingLineHostsOnDetails)
        {
            FillTheLoggingLine(loggingLineHost, homeSummary, pathStrip, (HomeEvidenceRow)loggingLineHost.Tag);
        }
    }

    private static string[] DescribeSignsOfAnOrganization(OrganizationManagementAssessment assessment)
    {
        return [.. assessment.Findings.Select(OrganizationManagementDescriber.DescribeFinding)];
    }
}
