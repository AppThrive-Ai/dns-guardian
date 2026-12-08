using System.Globalization;
using System.Net.Sockets;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.ManagedEnvironment;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Preferences;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Windows.Connectivity;
using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.ElevatedHelper;
using DnsGuardian.Windows.ManagedEnvironment;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.System.Power;
using Windows.ApplicationModel;

namespace DnsGuardian.App;

/// <summary>
/// The DNS Guardian window: what Windows reports about connectivity, the active connections,
/// their DNS servers and encryption settings, and the actions that change DNS settings.
/// The window itself never changes a setting. A change is made only by the elevated helper,
/// only when the user chose one of the actions under "Change DNS".
/// Closing the window hides it; the app keeps running in the notification area.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The monitors live as long as the window and are disposed in CloseForExit. A XAML Window is closed, not disposed.")]
public sealed partial class MainWindow : Window
{
    private const string StartupTaskIdentifier = "DnsGuardianStartup";

    private readonly WindowsConnectivityMonitor windowsConnectivityMonitor = new();
    private readonly WindowsDnsConfigurationChangeNotifier dnsConfigurationChangeNotifier = new();
    private readonly ElevatedHelperLauncher elevatedHelperLauncher = new();

    // Signs that an organization or a VPN may need DNS left as it is. They only lead to a
    // warning before a change the user asked for; they never change anything.
    private readonly WindowsManagedEnvironmentReader managedEnvironmentReader = new();
    private ManagedEnvironmentSignals managedEnvironmentSignals = ManagedEnvironmentSignals.NothingKnown;

    private string lastAnnouncedState = string.Empty;
    private AppPage currentPage = AppPage.Home;
    private DateTimeOffset? lastObservationShownAtUtc;
    private bool isUseAutomaticDnsOfferedOnHome;

    // In the units a person sees (docs/ux-brief.md, section 3).
    private const int InitialWindowWidth = 460;
    private const int InitialWindowHeight = 640;
    private const int MinimumWindowWidth = 360;
    private const int MinimumWindowHeight = 480;

    private readonly DnsObservationMonitor observationMonitor;
    private readonly DnsChangeCoordinator dnsChangeCoordinator;

    // Preferences only decide what the app offers; they never change DNS by themselves.
    private readonly AppPreferencesStore appPreferencesStore = new(
        Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "preferences.json"));
    private AppPreferences appPreferences = AppPreferences.Default;
    private bool isShowingPreferences;
    private bool isDnsChangeRunning;
    private bool wasReapplyOfferDismissed;
    private DnsProfile? profileOfferedAfterStart;

    // What was last seen, and the history of DNS changes. Only ever compared and shown:
    // seeing a change never leads to changing DNS.
    private const int MaximumChangesShown = 30;
    private readonly DnsMonitoringStateStore monitoringStateStore = new(
        Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "dns-change-history.json"));
    private DnsMonitoringState monitoringState = DnsMonitoringState.Empty;

    // An observation made before DNS Guardian's own change finished may show settings that
    // were only passing through, so it is not compared.
    private DateTimeOffset ownChangeFinishedAtUtc = DateTimeOffset.MinValue;
    private bool isNextObservationAfterOwnChange;

    // The result of the user's own change is not announced to them. That lasts until an
    // observation with Internet access, because only then is the resulting state known.
    private bool isAwaitingStateAfterOwnChange;
    private DateTimeOffset lastWatchedObservationAtUtc = DateTimeOffset.MinValue;
    private bool isExiting;
    private bool isShowingStartupTaskState;
    private DnsObservation? lastObservationShown;
    private string currentStateIconName = GetStateIconName(DnsProtectionState.NoInternet);

    /// <summary>Creates the window and starts observing. Nothing is changed on the system.</summary>
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.Closing += OnWindowClosing;

        // Start with Windows can be changed outside DNS Guardian, in Task Manager or Windows
        // Settings. Windows sends no notification of that, so the state is read again each
        // time the user comes back to this window.
        Activated += OnWindowActivated;

        // The monitor only ever reads. A change signal from Windows leads to fresh
        // observations, at once and again after the signals settle, and to nothing else.
        observationMonitor = new DnsObservationMonitor(
            windowsConnectivityMonitor,
            new WindowsNetworkAdapterDnsReader(),
            new WindowsSystemDnsPolicyReader(),
            dnsConfigurationChangeNotifier,
            TimeProvider.System,
            DnsObservationMonitor.DefaultSettleInterval,
            DnsObservationMonitor.DefaultMaximumDelay);

        // Observations caused by change signals are made on a timer thread; the UI is
        // updated on its own thread.
        observationMonitor.ObservationMade += (_, observation) => DispatcherQueue.TryEnqueue(() => ShowObservation(observation));

        // An early observation may show settings Windows is still writing. It is shown,
        // so the window and tray icon are current at once, but it is never compared,
        // recorded or notified about: that waits for the settled observation that follows.
        observationMonitor.EarlyObservationMade += (_, observation) => DispatcherQueue.TryEnqueue(() => ShowObservation(observation, isEarlyObservation: true));

        dnsChangeCoordinator = new DnsChangeCoordinator(elevatedHelperLauncher, windowsConnectivityMonitor, waitAsync: null, new WindowsDnsAnswerCheck());

        appPreferences = appPreferencesStore.Load();
        isShowingPreferences = true;
        KeepDnsSettingsCheckBox.IsChecked = appPreferences.KeepDnsSettingsBetweenRuns;
        ShowNotificationsCheckBox.IsChecked = appPreferences.ShowNotifications;
        isShowingPreferences = false;

        monitoringState = monitoringStateStore.Load();
        ShowRecentChanges();

        // A preferences file from before the record of previous settings existed: the
        // record starts from the app's own history, once.
        if (appPreferences.HasPreviousSettingsToRestore is null)
        {
            SavePreferences(appPreferences.WithRestoreRecordStarted(monitoringState.RecentChanges.Count > 0 ? monitoringState.RecentChanges[^1] : null));
        }

        // Settings may have changed while the PC slept, and the network usually reconnects
        // on waking. Waking leads to a fresh read once things settle, and to nothing else.
        PowerManager.SystemSuspendStatusChanged += OnSystemSuspendStatusChanged;

        ShowProviders();

        // Sizes from docs/ux-brief.md, in the units a person sees: Windows wants pixels,
        // so they are multiplied by the display scale of the screen the window is on.
        double displayScale = global::Windows.Win32.PInvoke.GetDpiForWindow(new global::Windows.Win32.Foundation.HWND(global::WinRT.Interop.WindowNative.GetWindowHandle(this))) / 96.0;
        AppWindow.Resize(new global::Windows.Graphics.SizeInt32((int)(InitialWindowWidth * displayScale), (int)(InitialWindowHeight * displayScale)));
        if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
        {
            // These are pixels as well: on build 0.1.1077.0 at 125% the window could be
            // made 360 pixels wide, which is 288 of the units a person sees.
            overlappedPresenter.PreferredMinimumWidth = (int)(MinimumWindowWidth * displayScale);
            overlappedPresenter.PreferredMinimumHeight = (int)(MinimumWindowHeight * displayScale);
        }

        VerifyNowButton.Loaded += (_, _) => FocusVerifyNowWhenHomeIsShown();

        // A screen reader reads each action's sentence with its button.
        AutomationProperties.GetDescribedBy(UseQuad9Button).Add(UseQuad9SentenceText);
        AutomationProperties.GetDescribedBy(UseQuad9WithoutMalwareBlockingButton).Add(UseQuad9WithoutMalwareBlockingSentenceText);
        AutomationProperties.GetDescribedBy(RestorePreviousSettingsButton).Add(RestorePreviousSettingsSentenceText);
        AutomationProperties.GetDescribedBy(UseAutomaticDnsButton).Add(UseAutomaticDnsSentenceText);

        ShowPage(AppPage.Home);

        BuildInformationText.Text = DescribeBuild();
        _ = RefreshStartupTaskStateAsync();
    }

    /// <summary>Raised on the UI thread with the new evaluation whenever one is shown.</summary>
    public event EventHandler<DnsProtectionEvaluation>? EvaluationShown;

    /// <summary>Raised on the UI thread when a notification should be shown to the user.</summary>
    public event EventHandler<UserNotification>? NotificationRequested;

    /// <summary>
    /// Raised when the user chose Exit in the window. The handler runs the same exit path
    /// as the notification-area menu, so that exiting does not depend on finding the icon.
    /// </summary>
    public event EventHandler? ExitRequested;

    /// <summary>Makes the first observation. Called once, after the caller has subscribed to events.</summary>
    public void StartObserving()
    {
        observationMonitor.ObserveNow(ObservationTrigger.Startup);
    }

    /// <summary>Shows the window (it may be hidden in the tray) and brings it to the front.</summary>
    public void ShowAndBringToFront()
    {
        if (isExiting)
        {
            return;
        }

        // The tray icon and a notification open the window on Home, where the state is.
        // A change in progress keeps its page, so that its result is not missed.
        if (!isDnsChangeRunning)
        {
            ShowPage(AppPage.Home);
        }

        // The introduction is shown the first time the window is, and stays until it is
        // closed or the app ends. It is recorded as seen at once, so it never comes back.
        if (!appPreferences.HasSeenIntroduction)
        {
            IntroductionCard.Visibility = Visibility.Visible;
            SavePreferences(appPreferences with { HasSeenIntroduction = true });
        }

        AppWindow.Show();
        Activate();
    }

    /// <summary>The window's pages. Home is the first; the others are reached from it.</summary>
    private enum AppPage
    {
        Home,
        Explain,
        ChangeDns,
        History,
        Settings,
        Details,
    }

    /// <summary>
    /// Shows one page and hides the others. Changes nothing but what is on screen.
    /// </summary>
    /// <remarks>
    /// Keyboard focus goes to Back on a page and to Verify now on Home: never to a button
    /// that changes DNS, so that a stray Enter cannot start a change.
    /// </remarks>
    private void ShowPage(AppPage page)
    {
        HomePage.Visibility = page == AppPage.Home ? Visibility.Visible : Visibility.Collapsed;
        ExplainPage.Visibility = page == AppPage.Explain ? Visibility.Visible : Visibility.Collapsed;
        ChangeDnsPage.Visibility = page == AppPage.ChangeDns ? Visibility.Visible : Visibility.Collapsed;
        HistoryPage.Visibility = page == AppPage.History ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == AppPage.Settings ? Visibility.Visible : Visibility.Collapsed;
        DetailsPage.Visibility = page == AppPage.Details ? Visibility.Visible : Visibility.Collapsed;

        PageHeader.Visibility = page == AppPage.Home ? Visibility.Collapsed : Visibility.Visible;
        PageTitleText.Text = page switch
        {
            AppPage.Explain => "Explain my DNS",
            AppPage.ChangeDns => "Change DNS",
            AppPage.History => "History",
            AppPage.Settings => "Settings",
            AppPage.Details => "Details",
            _ => string.Empty,
        };

        // "Today" and "Yesterday" in the list are counted from the moment it is drawn.
        if (page == AppPage.History)
        {
            ShowRecentChanges();
        }

        currentPage = page;
        PageScrollViewer.ChangeView(horizontalOffset: null, verticalOffset: 0, zoomFactor: null, disableAnimation: true);

        Control controlToFocus = page == AppPage.Home ? VerifyNowButton : BackButton;
        if (controlToFocus.XamlRoot is not null)
        {
            controlToFocus.Focus(FocusState.Programmatic);
        }
    }

    private void OnPageLinkClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        if (sender is FrameworkElement { Tag: string pageName } && Enum.TryParse(pageName, out AppPage page))
        {
            ShowPage(page);
        }
    }

    private void OnBackClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        ShowPage(AppPage.Home);
    }

    private void OnBackAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs invokedEventArguments)
    {
        if (currentPage != AppPage.Home)
        {
            ShowPage(AppPage.Home);
            invokedEventArguments.Handled = true;
        }
    }

    /// <summary>Really closes the window. Used only when the user chooses Exit.</summary>
    public void CloseForExit()
    {
        isExiting = true;
        PowerManager.SystemSuspendStatusChanged -= OnSystemSuspendStatusChanged;
        observationMonitor.Dispose();
        windowsConnectivityMonitor.Dispose();
        dnsConfigurationChangeNotifier.Dispose();
        Close();
    }

    private void OnWindowClosing(AppWindow sender, AppWindowClosingEventArgs closingArguments)
    {
        if (isExiting)
        {
            return;
        }

        // The close button sends DNS Guardian to the tray instead of ending it.
        closingArguments.Cancel = true;
        sender.Hide();
    }

    private void OnExitClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnCloseIntroductionClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        IntroductionCard.Visibility = Visibility.Collapsed;
        VerifyNowButton.Focus(FocusState.Programmatic);
    }

    private void OnVerifyNowClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        VerifyNow();
    }

    /// <summary>
    /// Reads Windows again at once, as "Verify now" in the window and in the tray menu
    /// ask for. It changes nothing.
    /// </summary>
    public void VerifyNow()
    {
        if (!isExiting)
        {
            observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        }
    }

    /// <summary>
    /// Puts the keyboard focus on Verify now when Home is the page shown. At start the
    /// button may not be loaded yet, or not yet available; this is called again when it is
    /// (on build 0.1.1078.0 focus was left on the first link of the page instead).
    /// </summary>
    private void FocusVerifyNowWhenHomeIsShown()
    {
        if (currentPage == AppPage.Home && VerifyNowButton.IsLoaded && VerifyNowButton.IsEnabled)
        {
            VerifyNowButton.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>The name the files of a state's mark begin with, such as "StateSecured".</summary>
    internal static string GetStateIconName(DnsProtectionState state)
    {
        return state switch
        {
            DnsProtectionState.DnsSecured => "StateSecured",
            DnsProtectionState.DnsPartlySecured => "StatePartlySecured",
            DnsProtectionState.DnsNotSecured => "StateNotSecured",
            _ => "StateNoInternet",
        };
    }

    /// <summary>
    /// Has a screen reader say a message that appeared somewhere other than where the user
    /// is. Text that merely changes on the page is otherwise silent, or silent when the same
    /// message appears twice. It changes nothing for a user without a screen reader.
    /// </summary>
    private static void AnnounceToScreenReader(UIElement element, string message, string activityId)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        FrameworkElementAutomationPeer.FromElement(element)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other,
            AutomationNotificationProcessing.ImportantMostRecent,
            message,
            activityId);
    }

    /// <summary>Shows, on the Change DNS page, where a running change stands, and has a screen reader say it.</summary>
    private void ShowDnsChangeProgress(DnsChangeProgress progress)
    {
        ChangeProgressTitleText.Text = progress.Title;
        ChangeProgressMessageText.Text = progress.Message;
        ChangeProgressRing.IsActive = true;
        ChangeProgressCard.Visibility = Visibility.Visible;
        AnnounceToScreenReader(ChangeProgressTitleText, $"{progress.Title}. {progress.Message}", "DnsGuardianDnsChange");
    }

    private void HideDnsChangeProgress()
    {
        ChangeProgressRing.IsActive = false;
        ChangeProgressCard.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Shows on Home what a DNS change came to. The card stays until it is closed or the
    /// next change starts. A screen reader reads an InfoBar when it opens.
    /// </summary>
    private void ShowDnsChangeResult(DnsChangeResult changeResult)
    {
        ChangeResultInfoBar.IsOpen = false;
        ChangeResultInfoBar.Severity = changeResult.Severity switch
        {
            DnsChangeResultSeverity.Error => InfoBarSeverity.Error,
            DnsChangeResultSeverity.Warning => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Informational,
        };
        ChangeResultInfoBar.Title = changeResult.Title;
        ChangeResultInfoBar.Message = changeResult.Message;
        ChangeResultDetailText.Text = changeResult.TechnicalDetail is null ? string.Empty : "Technical detail: " + changeResult.TechnicalDetail;
        ChangeResultDetailText.Visibility = changeResult.TechnicalDetail is null ? Visibility.Collapsed : Visibility.Visible;
        ChangeResultInfoBar.IsOpen = true;
    }

    private void ShowObservation(DnsObservation observation, bool isEarlyObservation = false)
    {
        // An observation made just before exiting is queued for this thread and arrives
        // after the window has been closed. Setting the title of a closed window throws,
        // which ended every exit with an "Application Error" record in Windows' log.
        if (isExiting)
        {
            return;
        }

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);

        FindingsText.Text = DnsProtectionDescriber.DescribeFindings(evaluation);
        FindingsPanel.Visibility = evaluation.Findings.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        ShowExplanation(DnsExplainer.Explain(observation, evaluation), observation.ObservedAtUtc);

        ConnectivityText.Text = DnsObservationDescriber.DescribeConnectivity(observation.WindowsConnectivityState);
        ActiveConnectionText.Text = DnsObservationDescriber.DescribeActiveConnections(observation);
        Ipv4DnsText.Text = DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetwork);
        Ipv6DnsText.Text = DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetworkV6);
        VpnIndicationText.Text = DnsObservationDescriber.DescribeVpnIndication(observation);

        // Whether an organization runs the PC rarely changes, so it is read again only at
        // start and when the user asks for a check. The VPN part comes from every observation.
        if (observation.Trigger is ObservationTrigger.Startup or ObservationTrigger.UserRequested)
        {
            managedEnvironmentSignals = managedEnvironmentReader.ReadSignals();
        }

        OrganizationManagementAssessment organizationAssessment = OrganizationManagementAssessor.Assess(managedEnvironmentSignals, observation);
        OrganizationSummaryText.Text = OrganizationManagementDescriber.DescribeSummary(organizationAssessment);
        OrganizationFindingsText.Text = OrganizationManagementDescriber.DescribeFindings(organizationAssessment);
        OrganizationFindingsText.Visibility = organizationAssessment.Findings.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ManagedEnvironmentDiagnosticsText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"Domain: {managedEnvironmentSignals.DomainJoinState}. Microsoft Entra ID: {managedEnvironmentSignals.EntraJoinState}. Device management: {(managedEnvironmentSignals.IsEnrolledInDeviceManagement is null ? "Unknown" : managedEnvironmentSignals.IsEnrolledInDeviceManagement.Value ? "Enrolled" : "NotEnrolled")}. Name-resolution rules set by policy: {managedEnvironmentSignals.PolicyNameResolutionRuleCount}; set on this PC: {managedEnvironmentSignals.LocalNameResolutionRuleCount}. DNS servers or suffixes set by policy: {(managedEnvironmentSignals.HasPolicyDnsClientSettings ? "yes" : "no")}. Assessment: {organizationAssessment.Likelihood}.");

        HomeSummary homeSummary = HomeDescriber.Describe(
            observation,
            evaluation,
            isOrganizationLikely: organizationAssessment.Likelihood == OrganizationManagementLikelihood.Likely);
        ShowHome(homeSummary, OrganizationManagementDescriber.DescribeHomeCard(organizationAssessment, homeSummary.OffersUseQuad9));
        lastObservationShownAtUtc = observation.ObservedAtUtc;
        lastObservationShown = observation;
        ShowLastLine();

        AdapterDiagnosticsText.Text = DnsObservationDescriber.DescribeAllAdapters(observation);
        ChangeNotificationText.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"Windows network status changes: {observationMonitor.WindowsNetworkStatusChangeCount}. DNS configuration change signals: {observationMonitor.DnsConfigurationChangeSignalCount} (watching {dnsConfigurationChangeNotifier.WatchedKeyCount} places where Windows keeps DNS settings{(dnsConfigurationChangeNotifier.HasLostNotifications ? "; WARNING: some change notifications were lost" : string.Empty)}). Last check: {DnsObservationDescriber.DescribeTrigger(observation.Trigger)}.");

        ShowReapplyOffer(observation);

        EvaluationShown?.Invoke(this, evaluation);

        if (!isEarlyObservation)
        {
            WatchForChanges(observation, evaluation);

            // The latest change may be the one just recorded.
            ShowLastLine();
        }
    }

    /// <summary>
    /// Shows Home's words and marks for one observation. Reads nothing and changes nothing
    /// in Windows.
    /// </summary>
    private void ShowHome(HomeSummary homeSummary, OrganizationHomeCard? organizationCard)
    {
        currentStateIconName = GetStateIconName(homeSummary.State ?? DnsProtectionState.NoInternet);

        StateMarkIcon.UriSource = new Uri($"ms-appx:///Assets/{currentStateIconName}Mark.png");
        StateMarkIcon.Style = (Style)Application.Current.Resources[$"DnsGuardian{currentStateIconName}IconStyle"];
        StateMarkIcon.Visibility = Visibility.Visible;

        StateTitleText.Text = homeSummary.StateTitle;
        ProviderLineText.Text = homeSummary.ProviderLine;
        WhySentenceText.Text = homeSummary.WhySentence;
        WhySentenceText.Visibility = homeSummary.WhySentence.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        // The state is in the window title too, so the taskbar and Alt+Tab carry it, and a
        // screen reader hears it when the window opens.
        // Set in all three places that hold a title. Setting only the window's title did
        // not last: in build 0.1.1033.0 it showed for a tenth of a second and then went
        // back to the text of the title bar the app draws.
        string windowTitle = $"DNS Guardian - {homeSummary.StateTitle}";
        AppTitleBar.Title = windowTitle;
        Title = windowTitle;
        AppWindow.Title = windowTitle;

        // Nothing tells a screen reader when the words on Home change. Said once per
        // change, never on a repeat of the same state.
        string stateAnnouncement = $"{homeSummary.StateTitle}, {homeSummary.ProviderLine}. {homeSummary.WhySentence}";
        if (stateAnnouncement != lastAnnouncedState)
        {
            lastAnnouncedState = stateAnnouncement;
            AnnounceToScreenReader(StateTitleText, stateAnnouncement, "DnsGuardianProtectionState");
        }

        EvidenceRowsPanel.Children.Clear();
        foreach (HomeEvidenceRow evidenceRow in homeSummary.EvidenceRows)
        {
            EvidenceRowsPanel.Children.Add(CreateEvidenceRow(evidenceRow));
        }

        OrganizationCard.Visibility = organizationCard is null ? Visibility.Collapsed : Visibility.Visible;
        OrganizationCardTitleText.Text = organizationCard?.Title ?? string.Empty;
        OrganizationCardMessageText.Text = organizationCard?.Message ?? string.Empty;

        // With signs of an organization or a VPN the change is confirmed first, so Use
        // Quad9 is not the button the eye is led to: it is an ordinary button in the row
        // of quiet actions, after the card that says why.
        bool isUseQuad9TheAccentAction = homeSummary.OffersUseQuad9 && organizationCard is null;
        UseQuad9HomeArea.Visibility = isUseQuad9TheAccentAction ? Visibility.Visible : Visibility.Collapsed;
        UseQuad9QuietHomeButton.Visibility = homeSummary.OffersUseQuad9 && organizationCard is not null ? Visibility.Visible : Visibility.Collapsed;
        UseQuad9NoteText.Text = homeSummary.UseQuad9Note;
        AutomationProperties.SetHelpText(UseQuad9HomeButton, homeSummary.UseQuad9Note);
        AutomationProperties.SetHelpText(UseQuad9QuietHomeButton, homeSummary.UseQuad9Note);

        // Until the first check Verify now is unavailable and cannot take the keyboard
        // focus, which then falls on the first control of the page. Once the button is
        // there, focus goes where Home always puts it.
        bool isFirstTimeVerifyNowIsAvailable = !VerifyNowButton.IsEnabled;
        VerifyNowButton.IsEnabled = true;
        if (isFirstTimeVerifyNowIsAvailable)
        {
            FocusVerifyNowWhenHomeIsShown();
        }

        isUseAutomaticDnsOfferedOnHome = homeSummary.OffersUseAutomaticDns;
        ShowHomeButtonsThatDependOnWhatWasDone();

        SecondaryLineText.Text = homeSummary.SecondaryLine;
        SecondaryLineText.Visibility = homeSummary.SecondaryLine.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        // The organization card carries the same link, so it is not shown twice.
        bool isLinkToDetailsShownHere = homeSummary.LinksToDetails && organizationCard is null;
        SeeWhatWasFoundLink.Visibility = isLinkToDetailsShownHere ? Visibility.Visible : Visibility.Collapsed;
        SecondaryArea.Visibility = homeSummary.SecondaryLine.Length > 0 || isLinkToDetailsShownHere ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// "Restore previous settings" is on Home only when DNS Guardian's own record says it
    /// changed settings and has not restored since. "Use automatic DNS" is on Home only
    /// when Home's words offer it. Both are always on the Change DNS page.
    /// </summary>
    private void ShowHomeButtonsThatDependOnWhatWasDone()
    {
        RestoreHomeButton.Visibility = appPreferences.HasPreviousSettingsToRestore == true ? Visibility.Visible : Visibility.Collapsed;
        UseAutomaticDnsHomeButton.Visibility = isUseAutomaticDnsOfferedOnHome ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Draws one evidence row: "This PC", a line with an icon on it, and who answers.
    /// The line's style and the icon repeat the encryption setting, so the row does not
    /// rely on color. A screen reader gets the whole row as one sentence.
    /// </summary>
    private static Grid CreateEvidenceRow(HomeEvidenceRow evidenceRow)
    {
        string stateName = evidenceRow.LineKind switch
        {
            EvidenceLineKind.EncryptionRequired => "Secured",
            EvidenceLineKind.FallbackAllowed => "PartlySecured",
            EvidenceLineKind.NotReached => "NoInternet",
            _ => "NotSecured",
        };
        Style iconStyle = (Style)Application.Current.Resources[$"DnsGuardianState{stateName}IconStyle"];
        Style lineStyle = (Style)Application.Current.Resources[$"DnsGuardianState{stateName}LineStyle"];
        double lineIconSize = (double)Application.Current.Resources["DnsGuardianLineIconSize"];

        Grid rowGrid = new() { ColumnSpacing = 8, RowSpacing = 2 };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 16 });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 16 });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Style labelStyle = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];
        TextBlock thisPcLabel = new() { Text = "This PC", Style = labelStyle, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Shapes.Line lineBeforeIcon = CreateEvidenceLine(lineStyle);
        Microsoft.UI.Xaml.Shapes.Line lineAfterIcon = CreateEvidenceLine(lineStyle);
        AddToEvidenceRow(rowGrid, thisPcLabel, column: 0);
        AddToEvidenceRow(rowGrid, lineBeforeIcon, column: 1);

        // DNS Not Secured, and settings that could not be confirmed, show an eye: lookups
        // can be seen. The other kinds show their lock, without letters at this size.
        IconElement lineIcon = stateName == "NotSecured"
            ? new FontIcon { Glyph = "\uE890", FontSize = 16 }
            : new BitmapIcon { UriSource = new Uri($"ms-appx:///Assets/State{stateName}LineIcon.png"), ShowAsMonochrome = true };
        lineIcon.Style = iconStyle;
        lineIcon.Width = lineIconSize;
        lineIcon.Height = lineIconSize;
        AddToEvidenceRow(rowGrid, lineIcon, column: 2);

        AddToEvidenceRow(rowGrid, lineAfterIcon, column: 3);
        TextBlock providerLabel = new()
        {
            Text = evidenceRow.ProviderLabel,
            Style = labelStyle,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 160,
        };
        AddToEvidenceRow(rowGrid, providerLabel, column: 4);

        // With large text or a narrow window the line no longer fits between its two
        // labels. It is then left out and the row is text only: the sentence below
        // already says everything the line does (docs/ux-brief.md, "200% text"). Whether
        // it fits depends only on the labels and the row's width, never on the line
        // itself, so showing and hiding it cannot flip back and forth.
        void ShowLineOnlyWhenItFits()
        {
            double widthNeededWithLine = thisPcLabel.ActualWidth + providerLabel.ActualWidth + lineIconSize
                + (2 * ShortestEvidenceLine) + (4 * rowGrid.ColumnSpacing);
            Visibility lineVisibility = rowGrid.ActualWidth >= widthNeededWithLine ? Visibility.Visible : Visibility.Collapsed;
            lineBeforeIcon.Visibility = lineVisibility;
            lineIcon.Visibility = lineVisibility;
            lineAfterIcon.Visibility = lineVisibility;
        }

        rowGrid.SizeChanged += (_, _) => ShowLineOnlyWhenItFits();
        thisPcLabel.SizeChanged += (_, _) => ShowLineOnlyWhenItFits();
        providerLabel.SizeChanged += (_, _) => ShowLineOnlyWhenItFits();

        // This one sentence is what a screen reader reads for the whole row.
        TextBlock settingText = new() { Text = evidenceRow.SettingSentence, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetName(settingText, evidenceRow.SpokenSentence);
        Grid.SetRow(settingText, 1);
        Grid.SetColumnSpan(settingText, 5);
        rowGrid.Children.Add(settingText);

        TextBlock addressText = new()
        {
            Text = evidenceRow.AddressLine,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        };
        AutomationProperties.SetAccessibilityView(addressText, AccessibilityView.Raw);
        Grid.SetRow(addressText, 2);
        Grid.SetColumnSpan(addressText, 5);
        rowGrid.Children.Add(addressText);

        return rowGrid;
    }

    // A line shorter than this on either side of its icon no longer reads as a line.
    private const double ShortestEvidenceLine = 24;

    private static Microsoft.UI.Xaml.Shapes.Line CreateEvidenceLine(Style lineStyle)
    {
        return new Microsoft.UI.Xaml.Shapes.Line
        {
            X1 = 0,
            X2 = 1,
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Fill,
            VerticalAlignment = VerticalAlignment.Center,
            Style = lineStyle,
        };
    }

    /// <summary>Adds a part of the drawn line; a screen reader skips it, because the sentence below says it all.</summary>
    private static void AddToEvidenceRow(Grid rowGrid, FrameworkElement element, int column)
    {
        AutomationProperties.SetAccessibilityView(element, AccessibilityView.Raw);
        Grid.SetColumn(element, column);
        rowGrid.Children.Add(element);
    }

    private void ShowLastLine()
    {
        if (lastObservationShownAtUtc is null)
        {
            return;
        }

        LastLineText.Text = HomeDescriber.DescribeLastLine(
            lastObservationShownAtUtc.Value,
            monitoringState.RecentChanges.Count > 0 ? monitoringState.RecentChanges[^1] : null,
            DateTimeOffset.Now,
            CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// Compares what was just observed with what was seen before, records any change of DNS
    /// configuration in the history, and asks for a notification when protection materially
    /// changed. This never changes DNS: a change that is seen is reported, not repaired.
    /// </summary>
    private void WatchForChanges(DnsObservation observation, DnsProtectionEvaluation evaluation)
    {
        // Observations are made on two threads and can arrive out of order. One older than
        // the last one compared would look like a change back.
        if (isDnsChangeRunning
            || observation.ObservedAtUtc < ownChangeFinishedAtUtc
            || observation.ObservedAtUtc < lastWatchedObservationAtUtc)
        {
            return;
        }

        lastWatchedObservationAtUtc = observation.ObservedAtUtc;

        bool wasChangeMadeByDnsGuardian = isNextObservationAfterOwnChange;
        bool isResultOfUsersOwnChange = isAwaitingStateAfterOwnChange;
        isNextObservationAfterOwnChange = false;
        isAwaitingStateAfterOwnChange = isAwaitingStateAfterOwnChange && evaluation.State == DnsProtectionState.NoInternet;

        DnsMonitoringStep monitoringStep = DnsProtectionWatch.Advance(monitoringState, observation, evaluation, wasChangeMadeByDnsGuardian, isResultOfUsersOwnChange);
        monitoringState = monitoringStep.NewState;

        if (monitoringStep.ShouldSave)
        {
            // When the file cannot be written the history still works until the app is
            // closed, which is all that is lost.
            monitoringStateStore.TrySave(monitoringState);
        }

        if (monitoringStep.NewChanges.Count > 0)
        {
            ShowRecentChanges();
        }

        if (monitoringStep.Notification is not null && appPreferences.ShowNotifications)
        {
            bool isWarning = monitoringStep.Notification.Kind != ProtectionNotificationKind.ProtectionImproved;
            NotificationRequested?.Invoke(this, new UserNotification(monitoringStep.Notification.Title, monitoringStep.Notification.Message, isWarning, GetStateIconName(evaluation.State)));
        }
    }

    private void ShowRecentChanges()
    {
        Microsoft.UI.Xaml.Media.Brush secondaryTextBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        Style captionStyle = (Style)Application.Current.Resources["CaptionTextBlockStyle"];
        Style cardStyle = (Style)Application.Current.Resources["DnsGuardianCardStyle"];
        DateTimeOffset now = DateTimeOffset.Now;

        RecentChangesPanel.Children.Clear();
        foreach (DnsConfigurationChangeEvent change in monitoringState.RecentChanges.Reverse().Take(MaximumChangesShown))
        {
            StackPanel changePanel = new() { Spacing = 2 };
            changePanel.Children.Add(new TextBlock
            {
                Text = HomeDescriber.DescribeWhenInList(change.ObservedAtUtc, now, CultureInfo.CurrentCulture),
                Style = captionStyle,
                Foreground = secondaryTextBrush,
                IsTextSelectionEnabled = true,
            });
            DnsChangeListEntry entry = DnsConfigurationChangeDescriber.DescribeForList(change);
            changePanel.Children.Add(new TextBlock
            {
                Text = entry.ConnectionName,
                Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
            changePanel.Children.Add(new TextBlock
            {
                Text = $"From: {entry.SettingsBefore}",
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
            changePanel.Children.Add(new TextBlock
            {
                Text = $"To: {entry.SettingsAfter}",
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
            changePanel.Children.Add(new TextBlock
            {
                Text = DnsConfigurationChangeDescriber.DescribeAttributionInList(change.Attribution),
                Style = captionStyle,
                Foreground = secondaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
            RecentChangesPanel.Children.Add(new Border { Style = cardStyle, Child = changePanel });
        }

        if (RecentChangesPanel.Children.Count == 0)
        {
            RecentChangesPanel.Children.Add(new TextBlock { Text = "No changes of DNS settings have been seen yet.", TextWrapping = TextWrapping.Wrap });
        }

        ClearChangeHistoryButton.IsEnabled = monitoringState.RecentChanges.Count > 0;
    }

    private void OnClearChangeHistoryClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // Only the list of past changes is removed. What was last seen is kept, so that the
        // next change is still noticed.
        monitoringState = monitoringState with { RecentChanges = [] };
        monitoringStateStore.TrySave(monitoringState);
        ShowRecentChanges();
    }

    private void OnSystemSuspendStatusChanged(object? sender, object eventArguments)
    {
        if (PowerManager.SystemSuspendStatus is SystemSuspendStatus.AutoResume or SystemSuspendStatus.ManualResume)
        {
            observationMonitor.ObserveAfterSettling(ObservationTrigger.SystemResumed);
        }
    }

    private void OnShowNotificationsChanged(object sender, RoutedEventArgs routedEventArguments)
    {
        if (isShowingPreferences)
        {
            return;
        }

        SavePreferences(appPreferences with { ShowNotifications = ShowNotificationsCheckBox.IsChecked == true });
    }

    private void OnShowTestNotificationClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // Shown whatever the setting above says: the user asked to see one.
        NotificationRequested?.Invoke(this, new UserNotification(
            "DNS Guardian test notification",
            "This is what a notification from DNS Guardian looks like. Select it to open DNS Guardian.",
            IsWarning: false,
            currentStateIconName));
    }

    /// <summary>
    /// Shows or hides the offer to set the last provider again. The offer is a button: DNS
    /// is never changed because the app started (PRD section 26).
    /// </summary>
    private void ShowReapplyOffer(DnsObservation observation)
    {
        profileOfferedAfterStart = wasReapplyOfferDismissed || isDnsChangeRunning
            ? null
            : BetweenRunsDnsOffer.FindProfileToOfferAfterStart(appPreferences, DnsProfile.BuiltIn, observation);

        if (profileOfferedAfterStart is null)
        {
            ReapplyOfferInfoBar.IsOpen = false;
            return;
        }

        ReapplyOfferInfoBar.Message = $"You last set {profileOfferedAfterStart.DisplayName} through DNS Guardian, and Windows is not using it now. Nothing has been changed. Windows will ask for your approval if you choose to set it again.";
        ReapplyOfferButton.Content = $"Use {profileOfferedAfterStart.DisplayName}";
        ReapplyOfferInfoBar.IsOpen = true;
    }

    private async void OnReapplyOfferClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        DnsProfile? offeredProfile = profileOfferedAfterStart;
        if (offeredProfile is not null)
        {
            await ApplyProfileChosenByUserAsync(offeredProfile);
        }
    }

    private void OnReapplyOfferClosed(InfoBar sender, InfoBarClosedEventArgs closedEventArguments)
    {
        // Closed by the user: not offered again until the app is started again.
        if (closedEventArguments.Reason == InfoBarCloseReason.CloseButton)
        {
            wasReapplyOfferDismissed = true;
        }
    }

    private void OnKeepDnsSettingsChanged(object sender, RoutedEventArgs routedEventArguments)
    {
        if (isShowingPreferences)
        {
            return;
        }

        SavePreferences(appPreferences with { KeepDnsSettingsBetweenRuns = KeepDnsSettingsCheckBox.IsChecked == true });
    }

    private void SavePreferences(AppPreferences newPreferences)
    {
        appPreferences = newPreferences;
        if (!appPreferencesStore.TrySave(newPreferences))
        {
            PreferencesProblemInfoBar.IsOpen = true;
        }
    }

    /// <summary>
    /// Called when the user chose Exit. Returns true when the app may end now.
    /// </summary>
    /// <remarks>
    /// For a user who chose not to keep DNS settings between runs, and whose provider is in
    /// use, this asks whether to go back to automatic DNS first. Exiting never changes DNS
    /// without that answer and the Windows approval prompt that follows it.
    /// </remarks>
    public async Task<bool> ConfirmExitAsync()
    {
        if (isDnsChangeRunning)
        {
            ShowAndBringToFront();
            AnnounceToScreenReader(ChangeProgressTitleText, "A DNS change is still running. Exit when it has finished.", "DnsGuardianDnsChange");
            return false;
        }

        DnsObservation observation = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        IReadOnlyList<DnsProfile> availableProfiles = DnsProfile.BuiltIn;
        if (!BetweenRunsDnsOffer.ShouldOfferAutomaticDnsOnExit(appPreferences, availableProfiles, observation))
        {
            return true;
        }

        DnsProfile profileInUse = BetweenRunsDnsOffer.FindLastAppliedProfile(appPreferences, availableProfiles)!;
        ShowAndBringToFront();

        ContentDialog exitDialog = new()
        {
            XamlRoot = Content.XamlRoot,
            Title = "Go back to automatic DNS before exiting?",
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                Text = $"Windows is set to use {profileInUse.DisplayName}. You chose not to keep your DNS settings when DNS Guardian is closed. Going back to automatic DNS needs your approval in a Windows prompt and takes about ten seconds. Lookups are then usually not encrypted. DNS Guardian will offer {profileInUse.DisplayName} again the next time it starts.",
            },
            // Three buttons share one row: labels of twenty characters were cut off on a
            // 1280x800 screen (issue 15). These answer the question in the title.
            PrimaryButtonText = "Yes, go back",
            SecondaryButtonText = "No, just exit",
            CloseButtonText = "Don't exit",
            DefaultButton = ContentDialogButton.Close,
        };

        ContentDialogResult answer;
        try
        {
            answer = await exitDialog.ShowAsync();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another dialog is already open in this window. The user answers that one first.
            return false;
        }

        if (answer == ContentDialogResult.Secondary)
        {
            return true;
        }

        if (answer != ContentDialogResult.Primary)
        {
            return false;
        }

        // The provider stays remembered, so that it is offered again at the next start.
        DnsChangeResult? changeResult = await RunDnsChangeAsync(() => dnsChangeCoordinator.UseAutomaticDnsAsync(ReportAutomaticDnsAppliedAndWatched));
        return changeResult?.Outcome is DnsChangeOutcome.Completed or DnsChangeOutcome.NoChangeNeeded;
    }

    /// <summary>Describes the two Quad9 services DNS Guardian sets. The list is fixed.</summary>
    private void ShowProviders()
    {
        ProvidersPanel.Children.Clear();

        foreach (DnsProfile profile in DnsProfile.BuiltIn)
        {
            StackPanel profilePanel = new() { Spacing = 2 };
            TextBlock profileNameText = new()
            {
                Text = profile.DisplayName,
                Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            };
            AutomationProperties.SetHeadingLevel(profileNameText, AutomationHeadingLevel.Level3);
            profilePanel.Children.Add(profileNameText);
            profilePanel.Children.Add(new TextBlock
            {
                Text = $"{profile.Description} {profile.FilteringDescription}",
                TextWrapping = TextWrapping.Wrap,
            });
            profilePanel.Children.Add(new TextBlock
            {
                Text = $"DNS servers: {string.Join(", ", profile.AllResolvers)}. DNS over HTTPS address: {profile.DnsOverHttpsTemplate}. Encryption required.",
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });

            ProvidersPanel.Children.Add(profilePanel);
        }
    }

    private void ShowExplanation(DnsExplanation explanation, DateTimeOffset checkedAtUtc)
    {
        ExplanationLeadText.Text = HomeDescriber.DescribeExplanationLead(explanation.StateName, checkedAtUtc, DateTimeOffset.Now, CultureInfo.CurrentCulture);
        ExplanationMeaningText.Text = explanation.WhatThisMeans;
        ExplanationProviderText.Text = explanation.WhoAnswersYourLookups;
        ExplanationReasonsText.Text = string.Join(Environment.NewLine, explanation.Reasons);
        ExplanationReasonsPanel.Visibility = explanation.Reasons.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ExplanationSuggestionsText.Text = string.Join(Environment.NewLine + Environment.NewLine, explanation.WhatYouCanDo);
        ExplanationTechnicalDetailsText.Text = string.Join(Environment.NewLine, explanation.TechnicalDetails);
    }

    private static string DescribeBuild()
    {
        string processDescription = Environment.IsPrivilegedProcess
            ? "WARNING: this app is running elevated, which it never should in normal use"
            : "running without administrator rights";

        try
        {
            PackageVersion packageVersion = Package.Current.Id.Version;
            return $"Version {packageVersion.Major}.{packageVersion.Minor}.{packageVersion.Build}.{packageVersion.Revision}, installed package {Package.Current.Id.FullName}, {processDescription}.";
        }
        catch (InvalidOperationException)
        {
            // Thrown when the app runs without package identity (for example straight from the build folder).
            return $"Not running from an installed package, {processDescription}.";
        }
    }

    private async void OnUseQuad9Clicked(object sender, RoutedEventArgs routedEventArguments)
    {
        await ApplyProfileChosenByUserAsync(DnsProfile.Quad9Secure);
    }

    private async void OnUseQuad9WithoutMalwareBlockingClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // This gives up a protection, so it is confirmed before Windows shows its own
        // prompt. The dialog guards against choosing it by accident; it is not a security
        // boundary, because the helper applies this built-in profile without it.
        ContentDialog confirmationDialog = new()
        {
            XamlRoot = Content.XamlRoot,
            Title = "Use Quad9 without malware blocking?",
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                Text = "Your lookups are encrypted and go to Quad9. What you lose compared with Use Quad9: websites known to spread malware or steal passwords are no longer blocked. Choose this only when Quad9 blocks a website you are sure is safe. Use Quad9 turns the blocking back on.",
            },
            PrimaryButtonText = "Use without blocking",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        try
        {
            if (await confirmationDialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another dialog is already open in this window. Nothing is changed.
            return;
        }

        await ApplyProfileChosenByUserAsync(DnsProfile.Quad9WithoutMalwareBlocking);
    }

    /// <summary>
    /// Applies a profile because the user pressed its button. This is the only way a
    /// profile is ever applied.
    /// </summary>
    /// <summary>
    /// Sets a provider because the user chose to. Returns true when the provider is set
    /// afterwards (it was applied and kept, or was set already), false otherwise.
    /// </summary>
    private async Task<bool> ApplyProfileChosenByUserAsync(DnsProfile profile)
    {
        // Choosing Cancel in the dialog is its own answer: nothing was asked of Windows.
        if (!await ConfirmChangeDespiteOrganizationOrVpnAsync(profile))
        {
            return false;
        }

        // The names of the connections do not change with their DNS settings, so the
        // last observation shown can name them while the change is watched.
        DnsObservation? observationBeforeChange = lastObservationShown;
        void ReportChangeAppliedAndWatched()
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (isDnsChangeRunning && observationBeforeChange is not null)
                {
                    ShowDnsChangeProgress(DnsChangeResultDescriber.DescribeWatchingAfter(profile, observationBeforeChange));
                }
            });
        }

        DnsChangeResult? changeResult = await RunDnsChangeAsync(
            () => dnsChangeCoordinator.ApplyProfileAsync(profile, ReportChangeAppliedAndWatched),
            profileBeingApplied: profile);
        if (changeResult?.Outcome is not (DnsChangeOutcome.Completed or DnsChangeOutcome.NoChangeNeeded))
        {
            return false;
        }

        // "Already set" changed nothing, so it saved no new previous settings either.
        SavePreferences(appPreferences with
        {
            LastAppliedProfileId = profile.ProfileId,
            HasPreviousSettingsToRestore = appPreferences.HasPreviousSettingsToRestore == true || changeResult.Outcome == DnsChangeOutcome.Completed,
        });
        ShowHomeButtonsThatDependOnWhatWasDone();
        return true;
    }

    /// <summary>
    /// When an organization or a VPN may need DNS left as it is, explains the risk and asks
    /// the user whether to go on (PRD sections 16 and 17). Returns true when the change may
    /// proceed. Without such signs nothing is asked.
    /// </summary>
    /// <remarks>
    /// Only setting a public provider is questioned. Restoring previous settings and going
    /// back to automatic DNS return DNS toward what the network supplies, so they are not.
    /// </remarks>
    private async Task<bool> ConfirmChangeDespiteOrganizationOrVpnAsync(DnsProfile profile)
    {
        if (isDnsChangeRunning)
        {
            return false;
        }

        // Read now, not from the last check: a VPN may have connected since.
        managedEnvironmentSignals = managedEnvironmentReader.ReadSignals();
        DnsObservation currentObservation = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        string? warning = OrganizationManagementDescriber.ComposeWarningBeforeUsingProvider(
            OrganizationManagementAssessor.Assess(managedEnvironmentSignals, currentObservation),
            profile.DisplayName);
        if (warning is null)
        {
            return true;
        }

        ContentDialog warningDialog = new()
        {
            XamlRoot = Content.XamlRoot,
            Title = $"Change DNS to {profile.DisplayName} on this PC?",
            Content = new ScrollViewer
            {
                Content = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Text = warning },
            },
            PrimaryButtonText = "Change anyway",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        try
        {
            return await warningDialog.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another dialog is already open in this window. Nothing is changed.
            return false;
        }
    }

    private async void OnRestorePreviousSettingsClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        DnsChangeResult? changeResult = await RunDnsChangeAsync(() => dnsChangeCoordinator.RestorePreviousSettingsAsync());
        if (changeResult?.Outcome != DnsChangeOutcome.Completed)
        {
            return;
        }

        // Restoring can put a provider back as well as take one away. The provider now in
        // effect, if it is one from the list, is the one "last set through DNS Guardian":
        // otherwise exiting with "keep my DNS settings" unticked asked nothing after a
        // restore that brought Quad9 back (acceptance pre-check, Milestone 9 step f).
        DnsObservation observationAfterRestore = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        DnsProfile? profileNowInEffect = DnsProfile.BuiltIn
            .FirstOrDefault(profile => DnsChangeCoordinator.FindProfileVerificationProblem(observationAfterRestore, profile) is null);
        SavePreferences(appPreferences with { LastAppliedProfileId = profileNowInEffect?.ProfileId, HasPreviousSettingsToRestore = false });
        ShowHomeButtonsThatDependOnWhatWasDone();
    }

    /// <summary>
    /// After the user deliberately went back to other settings, the provider they had set
    /// is no longer offered again at the next start.
    /// </summary>
    private void ForgetLastAppliedProfileAfter(DnsChangeResult? changeResult)
    {
        // Going to automatic DNS is itself a change DNS Guardian made, with the settings
        // from before it saved, so there is something to restore afterwards.
        if (changeResult?.Outcome == DnsChangeOutcome.Completed)
        {
            SavePreferences(appPreferences with { LastAppliedProfileId = null, HasPreviousSettingsToRestore = true });
            ShowHomeButtonsThatDependOnWhatWasDone();
        }
    }

    private async void OnUseAutomaticDnsClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // This lowers protection, so it is confirmed before Windows shows its own prompt.
        ContentDialog confirmationDialog = new()
        {
            XamlRoot = Content.XamlRoot,
            Title = "Use automatic DNS?",
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                Text = "Your Wi-Fi and Ethernet connections will take their DNS servers from the network. Lookups are then usually not encrypted, and the status will show DNS Not Secured. Your current settings are saved first and can be restored.",
            },
            PrimaryButtonText = "Use automatic DNS",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        if (await confirmationDialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        DnsChangeResult? changeResult = await RunDnsChangeAsync(() => dnsChangeCoordinator.UseAutomaticDnsAsync(ReportAutomaticDnsAppliedAndWatched));
        ForgetLastAppliedProfileAfter(changeResult);
    }

    /// <summary>Called by the coordinator, on any thread, when automatic DNS is applied and the watch begins.</summary>
    private void ReportAutomaticDnsAppliedAndWatched()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (isDnsChangeRunning)
            {
                ShowDnsChangeProgress(DnsChangeResultDescriber.WatchingAfterAutomaticDns);
            }
        });
    }

    /// <summary>
    /// Runs one DNS change the user chose. While it runs, the Change DNS page says where it
    /// stands. Afterwards Windows is read again, so that Home shows what Windows reports,
    /// whatever the helper said, and the result is shown on Home.
    /// </summary>
    /// <param name="runChangeAsync">Starts the change through the coordinator.</param>
    /// <param name="profileBeingApplied">
    /// The provider being set, or null for other changes. A provider reported as set is
    /// checked against what Windows shows before the result says so (PRD section 21).
    /// </param>
    /// <returns>The helper's result, or null when the change could not be run at all.</returns>
    private async Task<DnsChangeResult?> RunDnsChangeAsync(Func<Task<DnsChangeResult>> runChangeAsync, DnsProfile? profileBeingApplied = null)
    {
        DnsChangeResult? changeResult = null;
        DnsChangeResult resultToShow;

        // A change can start from Home, from the offer bar or on exit. Its progress is
        // always shown on the Change DNS page, where the four actions wait, unavailable.
        ShowPage(AppPage.ChangeDns);

        SetDnsChangeButtonsEnabled(false);
        ReapplyOfferInfoBar.IsOpen = false;
        ChangeResultInfoBar.IsOpen = false;
        ShowDnsChangeProgress(DnsChangeResultDescriber.WaitingForApproval);

        try
        {
            changeResult = await runChangeAsync();
            resultToShow = changeResult.Outcome == DnsChangeOutcome.Failed
                ? changeResult with { Message = changeResult.Message + DescribeDataFolderProblem() }
                : changeResult;
        }
        catch (Exception unexpectedException) when (unexpectedException is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // An event handler must not let an exception escape: it would end the app.
            resultToShow = DnsChangeResult.CreateOutcomeUnknown(unexpectedException.GetType().Name);
        }

        // The next observation shows where the change ended. What it differs in from
        // before the change is DNS Guardian's own doing only when the helper reported
        // that it changed the settings and left them changed.
        ownChangeFinishedAtUtc = TimeProvider.System.GetUtcNow();
        isNextObservationAfterOwnChange = changeResult?.Outcome is DnsChangeOutcome.Completed or DnsChangeOutcome.RollbackFailed;
        isAwaitingStateAfterOwnChange = isNextObservationAfterOwnChange;

        SetDnsChangeButtonsEnabled(true);
        HideDnsChangeProgress();

        // Shown and recorded at once rather than when the UI thread gets to it: after
        // "Use automatic DNS and exit" the app ends before it would, and the change
        // would then be found at the next start and reported as someone else's.
        DnsObservation observationAfterChange = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        ShowObservation(observationAfterChange);

        if (profileBeingApplied is not null)
        {
            resultToShow = DnsChangeResultDescriber.DescribeProfileAfterChange(resultToShow, profileBeingApplied, observationAfterChange);
        }

        // Home carries the state the change led to, with the result beside it. Keyboard
        // focus goes to Verify now, as whenever Home is shown.
        ShowPage(AppPage.Home);
        ShowDnsChangeResult(resultToShow);

        return changeResult;
    }

    private void SetDnsChangeButtonsEnabled(bool isEnabled)
    {
        isDnsChangeRunning = !isEnabled;
        UseQuad9Button.IsEnabled = isEnabled;
        UseQuad9HomeButton.IsEnabled = isEnabled;
        UseQuad9QuietHomeButton.IsEnabled = isEnabled;
        RestoreHomeButton.IsEnabled = isEnabled;
        UseAutomaticDnsHomeButton.IsEnabled = isEnabled;
        UseQuad9WithoutMalwareBlockingButton.IsEnabled = isEnabled;
        RestorePreviousSettingsButton.IsEnabled = isEnabled;
        UseAutomaticDnsButton.IsEnabled = isEnabled;
    }

    /// <summary>
    /// When the helper's data folder is one it refuses to use, says so and how to recover;
    /// otherwise returns nothing. Shown only after a failure, and only when the folder
    /// really is the problem, because the recovery deletes the saved previous settings.
    /// </summary>
    private static string DescribeDataFolderProblem()
    {
        string? folderPath = DnsGuardian.Windows.Security.AdministratorOnlySnapshotFile.FindDataFolderTheHelperWillNotUse();
        return folderPath is null
            ? string.Empty
            : $" The likely cause: the folder {folderPath}, where DNS Guardian keeps your previous settings, was not created by DNS Guardian or can be changed by someone who is not an administrator. DNS Guardian will not use it as it is. To recover, an administrator can look at what is in that folder, delete the folder, and try again. DNS Guardian then creates it protected.";
    }

    private async void OnCheckElevatedHelperClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        CheckElevatedHelperButton.IsEnabled = false;
        ElevatedHelperResultText.Text = "Waiting for Windows approval and the helper's answer...";

        try
        {
            ElevatedHelperRequest request = new(
                ElevatedHelperProtocolConstants.CurrentProtocolVersion,
                Guid.NewGuid(),
                ElevatedHelperOperation.ReportHelperStatus);

            ElevatedHelperLaunchResult launchResult = await elevatedHelperLauncher.RunAsync(request, decideWhetherToKeepAsync: null);

            ElevatedHelperResultText.Text = launchResult.Response is null
                ? $"{launchResult.Status}: {launchResult.Detail}"
                : $"{launchResult.Response.Detail} Technical detail: {launchResult.Status}, outcome {launchResult.Response.Outcome}, helper elevated: {(launchResult.Response.IsHelperProcessElevated ? "yes" : "no")}.";
        }
        catch (Exception unexpectedException) when (unexpectedException is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // An event handler must not let an exception escape: it would end the app.
            ElevatedHelperResultText.Text = $"The check could not be completed: {unexpectedException.GetType().Name}.";
        }
        finally
        {
            CheckElevatedHelperButton.IsEnabled = true;
            CheckElevatedHelperButton.Focus(FocusState.Programmatic);
        }
    }

    private async void OnWindowActivated(object sender, WindowActivatedEventArgs windowActivatedEventArguments)
    {
        if (windowActivatedEventArguments.WindowActivationState != WindowActivationState.Deactivated)
        {
            await RefreshStartupTaskStateAsync();
        }
    }

    private async void OnOpenWindowsStartupSettingsClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // A fixed address of a Windows Settings page. Nothing here comes from input.
        await global::Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
    }

    private async void OnStartupTaskSwitchToggled(object sender, RoutedEventArgs routedEventArguments)
    {
        // The switch is also set from code when the state is shown. Only a change made by
        // the user is a request.
        if (isShowingStartupTaskState)
        {
            return;
        }

        StartupTask? startupTask = await TryGetStartupTaskAsync();
        if (startupTask is not null)
        {
            if (StartupTaskSwitch.IsOn)
            {
                await startupTask.RequestEnableAsync();
            }
            else
            {
                startupTask.Disable();
            }
        }

        // Windows has the final say (the user or an organization may have blocked startup),
        // so the switch is set back to whatever Windows now reports.
        await RefreshStartupTaskStateAsync();
    }

    private async Task RefreshStartupTaskStateAsync()
    {
        StartupTask? startupTask = await TryGetStartupTaskAsync();
        if (isExiting)
        {
            return;
        }

        bool isOn = startupTask?.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        bool canBeChangedHere = startupTask?.State is StartupTaskState.Enabled or StartupTaskState.Disabled;

        isShowingStartupTaskState = true;
        StartupTaskSwitch.IsOn = isOn;
        StartupTaskSwitch.IsEnabled = canBeChangedHere;
        isShowingStartupTaskState = false;

        string stateDescription = startupTask?.State switch
        {
            null => "Not available: start with Windows needs an installed copy of DNS Guardian.",
            // The switch itself says On or Off, so these lines do not repeat it.
            StartupTaskState.Enabled => "DNS Guardian will start in the notification area when you sign in.",
            StartupTaskState.Disabled => "DNS Guardian starts only when you open it.",

            // Windows does not let an app undo a choice made in Task Manager or Windows
            // Settings, so the switch is disabled and the user is told where to go.
            StartupTaskState.DisabledByUser => "This was turned off in Task Manager or Windows Settings. Windows only lets it be turned back on there: open Task Manager > Startup apps, or Settings > Apps > Startup, and enable DNS Guardian.",
            StartupTaskState.DisabledByPolicy => "Your organization does not allow apps to start with Windows.",
            StartupTaskState.EnabledByPolicy => "Your organization requires this, so it cannot be turned off here.",
            _ => $"Windows reports: {startupTask.State}.",
        };

        StartupTaskStateText.Text = stateDescription;
        ToolTipService.SetToolTip(StartupTaskSwitchArea, stateDescription);
        OpenWindowsStartupSettingsButton.Visibility = startupTask?.State == StartupTaskState.DisabledByUser
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static async Task<StartupTask?> TryGetStartupTaskAsync()
    {
        try
        {
            return await StartupTask.GetAsync(StartupTaskIdentifier);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            // No package identity, or the task is not declared in the manifest.
            return null;
        }
    }
}

/// <summary>A notification for the tray icon to show.</summary>
/// <param name="Title">A few words.</param>
/// <param name="Message">One or two sentences.</param>
/// <param name="IsWarning">True when the notification reports reduced protection or a change the user did not make.</param>
/// <param name="StateIconName">The state the notification is about, as the name of its mark, such as "StateSecured".</param>
public sealed record UserNotification(string Title, string Message, bool IsWarning, string StateIconName);
