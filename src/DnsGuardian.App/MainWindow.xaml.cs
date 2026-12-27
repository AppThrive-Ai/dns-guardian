using System.Globalization;
using System.Net.Sockets;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.ManagedEnvironment;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.NotificationArea;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Preferences;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Core.Windowing;
using DnsGuardian.Windows.Connectivity;
using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.ElevatedHelper;
using DnsGuardian.Windows.ManagedEnvironment;
using Microsoft.UI.Dispatching;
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
/// only when the user chose one of the actions on Home or on the page "DNS options".
/// Closing the window hides it; the app keeps running in the notification area.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The monitors live as long as the window and are disposed in CloseForExit. A XAML Window is closed, not disposed.")]
public sealed partial class MainWindow : Window
{
    private const string StartupTaskIdentifier = "DnsGuardianStartup";

    /// <summary>
    /// What a screen reader calls the scrolling area of Home, which holds the keyboard
    /// focus when Home is shown (owner, 2026-12-14, decision 156). Not shown on
    /// screen: the page is "Home" there. MainWindow.xaml gives the same name for the
    /// moment before the first page is shown.
    /// </summary>
    private const string NameOfHomeForScreenReaders = "Dashboard";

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

    // The pages Back leads through before Home: Details when a page was opened from it.
    // The breadcrumb at the top of a page shows the same list (PageTrail).
    private readonly List<AppPage> pagesBehindCurrentPage = [];

    // How far down each page behind the current one was scrolled when it was left, so
    // that going back puts it where it was.
    private readonly Dictionary<AppPage, double> scrollOffsetOfPagesLeft = [];

    // The two cards of Home's one card slot that are not InfoBars.
    private OrganizationHomeCard? organizationCardForHome;
    private bool isIntroductionOpen;
    private bool isOrganizationLikely;

    // A focus rectangle is for someone using the keyboard. Focus the app itself moves
    // shows one only when the last thing the person used was the keyboard.
    private bool wasLastInputFromKeyboard;

    // Follows which VPNs or virtual networks Windows asks first or for some names, to
    // notice when that begins or ends, and holds back notifications that would repeat.
    private readonly VpnNotificationTracker vpnNotificationTracker = new();

    // Quad9's test. Windows makes its lookups; the app opens no connection.
    private readonly DnsGuardian.Core.Quad9Test.IDnsTestLookup dnsTestLookup = new WindowsDnsTestLookup();

    // What Details says on the card before a test. Read from the page once, so that the
    // words stand in one place.
    private string? askQuad9Description;

    // Quad9's test: what was observed when the last one was made, its result while it
    // is current, when it was made, and what is needed to make one by itself only
    // while the window is open and at most once in ten seconds (request 13; owner
    // decision 145). The timer is the wait for those seconds to end and fires once;
    // nothing here repeats.
    private string whatIsObservedNow = string.Empty;
    private bool doesWindowsReportNormalInternetAccessNow;
    private string? whatWasObservedAtQuad9Test;
    private DnsGuardian.Core.Quad9Test.Quad9TestReport? quad9TestReport;
    private DateTimeOffset? quad9TestedAt;
    private Task<DnsGuardian.Core.Quad9Test.Quad9TestReport?>? quad9TestRunning;
    private DateTimeOffset? lastQuad9TestMadeByItselfAtUtc;
    private bool isQuad9TestOwed;
    private DispatcherQueueTimer? quad9TestTimer;

    // Counts the result cards shown, so that a reply that comes after another result
    // took the card is dropped.
    private int changeResultsShown;

    // Reads Windows again when a notification about who is asked first, held back so
    // as not to repeat, may be raised.
    private DispatcherQueueTimer? heldNotificationTimer;

    // The title bar's two texts, found once, and the widths they need when whole.
    private TextBlock? titleBarTitleTextBlock;
    private TextBlock? titleBarSubtitleTextBlock;
    private readonly Dictionary<(string Text, double FontSize, double TextScaleFactor), double> titleBarTextWidths = [];

#if DNSGUARDIAN_SCREENSHOT_STATES
    // Held here so that it lives as long as the window: a timer nothing refers to stops.
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? screenshotStateTimer;
#endif


    private readonly DnsObservationMonitor observationMonitor;
    private readonly DnsChangeCoordinator dnsChangeCoordinator;

    // Preferences only decide what the app offers; they never change DNS by themselves.
    private readonly AppPreferencesStore appPreferencesStore = new(
        Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "preferences.json"));
    private AppPreferences appPreferences = AppPreferences.Default;
    private bool isShowingPreferences;
    private bool isDnsChangeRunning;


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

    // Windows said that it is ending the app, and the app's own way out is queued
    // (WatchWindowMessages). Until it runs, a close request does not hide the window.
    private bool isBeingEndedByWindows;

    /// <summary>
    /// True from the moment a DNS change has been applied until it has ended: the time in
    /// which the app checks that the Internet still works. Only in this time does the app
    /// stay a little longer when Windows ends it for an update (EndForWindows).
    /// </summary>
    private bool isDnsChangeAwaitingItsCheck;

    /// <summary>The profile of the change that is running, or null for a change that sets none. For the app's note only.</summary>
    private DnsProfile? profileOfRunningChange;

    /// <summary>True while the app, told by Windows that it is being ended, lets a DNS change end first.</summary>
    private bool isEndingForWindowsAfterTheDnsChange;

    /// <summary>Ends that wait when the change has not ended in time.</summary>
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? endForWindowsTimer;
#if DNSGUARDIAN_SCREENSHOT_STATES
    private bool isScreenshotDialogShown;
#endif

    // Windows' Text size setting, which decides how much room Home's column needs.
    private readonly global::Windows.UI.ViewManagement.UISettings textScaleSettings = new();

    // What Home last described, so that its action can be shown or held back without
    // waiting for the next check.
    private HomeSummary? homeSummaryShown;

    // True while a result card stands in for Home's action: after Use Windows Defaults
    // was kept, and after a change was put back. The person has just chosen or just
    // been through this, so the action is not pressed on them again until the card
    // is closed (docs/ux-brief.md, section 6, decision 36).
    private bool isActionHeldBackByResult;

    // True when signs of an organization or a VPN were found, so that Use Quad9 is
    // confirmed in the app before the Windows prompt. The button is then an ordinary one.
    private bool isUseQuad9ConfirmedFirst;

    // Says whether a contrast theme is on. Reading it changes nothing.
    private readonly global::Windows.UI.ViewManagement.AccessibilitySettings contrastThemeSettings = new();

    // "All network adapters" as text, which is what its Copy button copies.
    private string adaptersTextShown = string.Empty;

    // The title bar's own Back button, once found, and the name it has on this page.
    private Button? titleBarBackButton;
    private string backButtonName = "Back to Home";

    // True while one of the app's own questions is on screen.
    private bool isQuestionShown;

    /// <summary>
    /// True while one page gives way to another and the keyboard focus has been put on
    /// Back for that time: nothing may then move the focus into the page
    /// (<see cref="OnPagesGettingFocus"/>).
    /// </summary>
    private bool isFocusHeldOnBackWhileThePageChanges;

    // Space between the window and the edges of the work area when it opens at the
    // tray corner, in the units a person sees.
    private const int NotificationAreaCornerMargin = 12;
    private DispatcherQueueTimer? secondClickTimer;

    private bool isShowingStartupTaskState;
    private DnsObservation? lastObservationShown;
    private string currentStateIconName = GetStateIconName(DnsProtectionState.NoInternet);

    /// <summary>
    /// The mark at the top of Home for each state, by its icon name (<see cref="GetStateIconName"/>),
    /// all made with the window and standing in <c>StateMarkPlace</c>; only the state's own is shown.
    /// </summary>
    /// <remarks>
    /// Windows draws a <see cref="BitmapIcon"/> only once it has loaded its image, which on
    /// Home took about 200 ms after the icon was made or its image set (screenshots of
    /// 2026-12-15). A mark made or set again at every reading is blank for that long
    /// after each one; a mark made long before it is shown is drawn at once.
    /// </remarks>
    private readonly Dictionary<string, BitmapIcon> stateMarksAtTheTop = [];

    /// <summary>
    /// The image icons of Home's path, the marks at the ends of its rows and the locks on
    /// its stretches, by image name, kept from one drawing to the next. The drawing is made
    /// anew for every reading, and an icon made with it would be blank for a while after
    /// each one (<see cref="stateMarksAtTheTop"/>). One of each is made with the window; a
    /// drawing that shows an image more often makes more, which are then kept too.
    /// </summary>
    private readonly Dictionary<string, List<BitmapIcon>> pathImageIcons = [];

    /// <summary>How many of each image's kept icons the drawing being made has taken.</summary>
    private readonly Dictionary<string, int> pathImageIconsTaken = [];

    /// <summary>The holder each kept icon of the path was last put in (<see cref="TakePathIcon"/>).</summary>
    private readonly Dictionary<BitmapIcon, Grid> pathImageIconHolders = [];

    /// <summary>Creates the window and starts observing. Nothing is changed on the system.</summary>
    public MainWindow()
    {
        InitializeComponent();

        // Home's image icons are made now, so that each has its image before it is first
        // shown (stateMarksAtTheTop, pathImageIcons): the marks at the top, the marks that
        // end the path's rows, and the two locks drawn on its stretches (CreatePathMarkIcon).
        foreach (string stateIconName in Enum.GetValues<DnsProtectionState>().Select(GetStateIconName).Distinct())
        {
            BitmapIcon stateMark = CreateStateIcon(stateIconName, StateMarkImage);
            stateMark.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAccessibilityView(stateMark, AccessibilityView.Raw);
            stateMarksAtTheTop[stateIconName] = stateMark;
            StateMarkPlace.Children.Add(stateMark);
        }

        foreach (PathEndMark endMark in Enum.GetValues<PathEndMark>())
        {
            if (FindPathEndMarkStateIconName(endMark) is string stateIconName)
            {
                pathImageIcons[stateIconName + StateMarkImage] = [CreateStateIcon(stateIconName, StateMarkImage)];
            }
        }

        foreach (string stateIconName in (string[])["StateSecured", "StatePartlySecured"])
        {
            pathImageIcons[stateIconName + StateLineIconImage] = [CreateStateIcon(stateIconName, StateLineIconImage)];
        }

#if DNSGUARDIAN_PUBLIC_PACKAGE
        // A package for the public, via winget or the Store, must not look unfinished (Store policy
        // 10.1.2), so it shows the name alone (build property DnsGuardianPublicPackage, off by default).
        // Test packages and developer builds keep "Preview".
        AppTitleBar.Subtitle = string.Empty;
#endif

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        if (Content is FrameworkElement windowContent)
        {
            windowContent.ActualThemeChanged += (_, _) => MatchWindowButtonsToThemeSoon(MaximumTriesToMatchWindowButtons);
            MatchWindowButtonsToThemeSoon(MaximumTriesToMatchWindowButtons);
        }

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
        ShowNotificationsSwitch.IsOn = appPreferences.ShowNotifications;
        isShowingPreferences = false;

        monitoringState = monitoringStateStore.Load();

        // A PC upgraded from a build that kept no note of its own kept change: the note
        // is started once, from the history (KeptDnsChange.StartFromHistory).
        if (!appPreferences.IsKeptChangeNoteStarted)
        {
            SavePreferences(appPreferences with
            {
                KeptChange = KeptDnsChange.StartFromHistory(monitoringState.RecentChanges),
                IsKeptChangeNoteStarted = true,
            });
        }
        ShowRecentChanges();

        // Settings may have changed while the PC slept, and the network usually reconnects
        // on waking. Waking leads to a fresh read once things settle, and to nothing else.
        PowerManager.SystemSuspendStatusChanged += OnSystemSuspendStatusChanged;

        ShowProviders();

        // Sizes from docs/ux-brief.md, in the units a person sees: Windows wants pixels,
        // so they are multiplied by the display scale of the screen the window is on.
        // The width is Home's; the height is a first one, fitted to Home's content as
        // soon as that has been laid out (FitWindowToHome).
        double displayScale = GetDpiOfTheWindow() / 96.0;
        Microsoft.UI.Windowing.DisplayArea? firstDisplayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
        SizeWindowByTheApp(
            Math.Min((int)(HomeWindowFit.WidthInUnits * textScaleSettings.TextScaleFactor * displayScale), firstDisplayArea?.WorkArea.Width ?? int.MaxValue),
            Math.Min((int)(HomeWindowFit.HeightBeforeTheFirstFitInUnits * displayScale), firstDisplayArea?.WorkArea.Height ?? int.MaxValue));

        // The smallest size depends on the display scale, on Windows' Text size and on
        // the screen the window is on, and each of them can change while the app runs
        // (issue 29). The content's scale changes after the window has arrived on a
        // screen with another scale; Text size is reported on another thread.
        SetSmallestWindowSize();
        SetLargestPageWidth();
        SetSmallestBreadcrumbScale();
        WatchWindowMessages();
        AppWindow.Changed += (_, changeArguments) =>
        {
            NoteAChangeOfTheWindowByThePerson(changeArguments.DidSizeChange, changeArguments.DidPositionChange);
            if (changeArguments.DidPositionChange)
            {
                SetSmallestWindowSize();
            }

            // Whoever resized the window, the page has to follow. On a page other
            // than Home the app does not resize it, but Windows does when Text size
            // is made smaller, and there too the page kept its old height, 11 and
            // 16 pixels below the window's edge (acceptance run on build
            // 0.1.1206.0, draft 48); Home, shown again, was then not fitted either,
            // because the page still took its room for larger than it was.
            if (changeArguments.DidSizeChange)
            {
                CheckSoonThatThePageFollowedTheWindow();
            }
        };

        // Home's content decides the window's height, when it is shown and whenever it
        // changes while the window is open.
        if (Content is FrameworkElement contentForFitting)
        {
            contentForFitting.LayoutUpdated += OnLayoutUpdatedFitWindowToHome;
        }

        textScaleSettings.TextScaleFactorChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            SetSmallestWindowSize();
            SetLargestPageWidth();
            SetSmallestBreadcrumbScale();
            TrimTitleBarText();

            // The strip's drawing is sized for the Text size it was made at, and so is
            // the width below which it gives way. Made again, or at Text size 200% a
            // drawing made at 100% kept its narrow places ("D…" on the plate, names
            // broken inside a word), and one hidden at 200% stayed hidden at 100%
            // (acceptance run on 0.1.1127.0).
            if (homeSummaryShown is not null)
            {
                ShowHomeConnectionCards(homeSummaryShown);
            }

            // The width follows Text size, and the height what the content then needs.
            QueueFitOfWindowToHome();
        });
        if (Content is FrameworkElement contentForScaleChanges)
        {
            contentForScaleChanges.Loaded += (_, _) =>
            {
                contentForScaleChanges.XamlRoot.Changed += (_, _) => SetSmallestWindowSize();
            };
        }

        SetToolTipForThePointerOnly(CheckAgainButton, "Check again");
        SetToolTipForThePointerOnly(CloseIntroductionButton, "Close this introduction");

        // The X of a result card is a part of Windows' own control, which gives it the
        // tooltip "Close" when the card is first drawn. It is replaced then: every
        // result is shown in this one card (issue 30, build 0.1.1110.0).
        ChangeResultInfoBar.SizeChanged += (_, _) =>
        {
            if (FindButtonByName(ChangeResultInfoBar, "CloseButton") is Button closeResultButton)
            {
                SetToolTipForThePointerOnly(closeResultButton, "Close");
            }
        };

        // The adapters' rows are all drawn, so that the page's height is exact and the
        // mouse wheel reaches its end (issue 32).
        DrawAllAdapterRowsOnceTheListExists();
        AppTitleBar.SizeChanged += (_, _) => TrimTitleBarText();
        AppTitleBar.Loaded += (_, _) =>
        {
            TrimTitleBarText();

            // After whatever the title bar does to the window's title as it loads.
            ApplyWindowTitle();
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, ApplyWindowTitle);
        };

        // Back appears and goes without the title bar changing size, and it moves the text.
        AppTitleBar.LayoutUpdated += (_, _) => TrimTitleBarText();

        // Handled events too: a button marks its own key and pointer events as handled.
        Content.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, keyEventArguments) =>
        {
            wasLastInputFromKeyboard = true;
            if (keyEventArguments.Key == global::Windows.System.VirtualKey.Tab)
            {
                tabKeyWentDownAtTick = Environment.TickCount64;
            }
        }), handledEventsToo: true);

        // The page is a Tab stop only while it holds the focus (RestFocusOnThePage).
        // As soon as anything else in the window has the focus it is none, so that
        // Tab can never arrive on it: the Tab that goes round from the window's last
        // control is given back by Windows at the first Tab stop, and that was the
        // page (drafts 32; 3 of 3 on builds 0.1.1179.0, 0.1.1189.0 and 0.1.1192.0).
        // Windows' giving back could not be sent on from there: two builds tried.
        // GotFocus comes up to the window's content from every control in it, the
        // title bar's Back included; nothing can mark it as handled on the way.
        //
        // Windows raises GotFocus a moment after the focus has moved, so the control
        // an event names may no longer have the focus when it arrives: the page had
        // taken it back, and the late event of the control before took the page's
        // name and its Tab stop away (seen on build 0.1.1196.0 after a return to
        // Home: the page had the focus, unnamed). What counts is where the focus is
        // when the event arrives.
        //
        // The content is held here and the window is not asked for it again: one
        // more GotFocus arrives after the window has closed for Exit, and a closed
        // window answers every question about itself with an error (0x800710DD,
        // as in decision 123). That ended the app as a crash on Exit from the
        // notification area's menu (acceptance run on build 0.1.1197.0, 2 guests;
        // 6 of 6 on the developer's PC).
        UIElement contentThatHearsOfTheFocus = Content;
        contentThatHearsOfTheFocus.GotFocus += (_, _) =>
        {
            if (isExiting)
            {
                return;
            }

            if (contentThatHearsOfTheFocus.XamlRoot is XamlRoot xamlRoot && !ReferenceEquals(FocusManager.GetFocusedElement(xamlRoot), PageScrollViewer))
            {
                PageScrollViewer.IsTabStop = false;

                // And it is named only while it holds the focus itself (decision 163).
                PageScrollViewer.ClearValue(AutomationProperties.NameProperty);
            }
        };
        Content.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPointerPressedAnywhere), handledEventsToo: true);

        // An ordinary handler: it hears only a press that no control took for itself.
        PageScrollViewer.PointerPressed += OnPointerPressedOnNoControlOfThePage;

        // A screen reader reads each action's sentence with its button.
        AutomationProperties.GetDescribedBy(UseQuad9Button).Add(UseQuad9SentenceText);
        AutomationProperties.GetDescribedBy(TurnOffMalwareBlockingButton).Add(MalwareBlockingSentenceText);
        AutomationProperties.GetDescribedBy(TurnOnMalwareBlockingButton).Add(MalwareBlockingSentenceText);
        AutomationProperties.GetDescribedBy(RestorePreviousSettingsButton).Add(RestorePreviousSettingsSentenceText);
        AutomationProperties.GetDescribedBy(UseAutomaticDnsButton).Add(UseAutomaticDnsSentenceText);

        ShowPage(AppPage.Home);

#if DNSGUARDIAN_SCREENSHOT_STATES
        // A developer's local build only: when the file that names the state to show
        // changes, Windows is read again, so that a capture needs no click or key that
        // would leave a focus rectangle in the picture.
        string screenshotStateBefore = ScreenshotStates.ReadFile(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path);
        screenshotStateTimer = DispatcherQueue.CreateTimer();
        screenshotStateTimer.Interval = TimeSpan.FromMilliseconds(300);
        screenshotStateTimer.Tick += (_, _) =>
        {
            string screenshotStateNow = ScreenshotStates.ReadFile(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path);
            if (screenshotStateNow != screenshotStateBefore)
            {
                screenshotStateBefore = screenshotStateNow;
                CheckAgain();
            }
        };
        screenshotStateTimer.Start();
#endif

        BuildInformationText.Text = DescribeBuild() + Environment.NewLine + DescribeComponentsInUse();

        ShowAbout();

        // The path is the helper's own, so the text cannot name a folder the helper does not use.
        SavedSettingsFolderText.Text = $"Your saved previous settings are kept in {DnsGuardian.Windows.Security.AdministratorOnlySnapshotFile.DataFolderPath} until an administrator deletes that folder.";
        _ = TurnOnStartWithWindowsOnceAsync();
    }

    /// <summary>
    /// Turns Start with Windows on, once, at the app's first start, and then shows what
    /// Windows reports of it (owner, 2026-12-14: on by default, with no offer on Home).
    /// </summary>
    /// <remarks>
    /// Starting with Windows only starts the observer in the notification area; it
    /// changes no DNS setting. Windows is asked as the switch in Preferences asks it,
    /// and has the final say: where the person or an organization has turned it off
    /// in Windows, it stays off. It is done once. After that the switch is the
    /// person's, and one turned off is never turned on again by the app. Not done on
    /// a PC where an earlier build showed its offer: what was chosen there stands.
    /// </remarks>
    private async Task TurnOnStartWithWindowsOnceAsync()
    {
        if (!appPreferences.HasSetStartWithWindowsOnce)
        {
            if (!appPreferences.HasOfferedStartWithWindows
                && await TryGetStartupTaskAsync() is StartupTask { State: StartupTaskState.Disabled } startupTask)
            {
                await startupTask.RequestEnableAsync();
            }

            if (isExiting)
            {
                return;
            }

            SavePreferences(appPreferences with { HasSetStartWithWindowsOnce = true });
        }

        await RefreshStartupTaskStateAsync();
    }

    /// <summary>Raised on the UI thread with the new evaluation whenever one is shown.</summary>
    public event EventHandler<DnsProtectionEvaluation>? EvaluationShown;

    /// <summary>
    /// Windows is ending the app: sign-out, shutdown, or an update or removal of the
    /// package. The app must end now, also while a DNS change is waiting, because
    /// Windows ends it by force otherwise.
    /// </summary>
    public event EventHandler? WindowsIsEndingTheApp;

    /// <summary>Raised on the UI thread when a notification should be shown to the user.</summary>
    public event EventHandler<UserNotification>? NotificationRequested;

    /// <summary>Makes the first observation. Called once, after the caller has subscribed to events.</summary>
    public void StartObserving()
    {
        observationMonitor.ObserveNow(ObservationTrigger.Startup);
    }

    /// <summary>Shows the window (it may be hidden in the tray), on Home, and brings it to the front.</summary>
    public void ShowAndBringToFront()
    {
        ShowAndBringToFront(isRelaunch: false);
    }

    /// <summary>
    /// Brings the window forward because DNS Guardian was started again. A window that
    /// was hidden opens on Home; one that is open or minimized keeps the page it shows.
    /// </summary>
    public void ShowAndBringToFrontAfterRelaunch()
    {
        ShowAndBringToFront(isRelaunch: true);
    }

    private void ShowAndBringToFront(bool isRelaunch)
    {
        if (isExiting)
        {
            return;
        }

        // The tray icon and a notification open the window on Home, where the state is;
        // so does a relaunch when the window was hidden. A relaunch of an open window
        // keeps its page, and so does a change in progress, so that its result is not missed.
        bool wasHidden = !AppWindow.IsVisible;
        if (WindowOpeningPage.ShouldShowHome(isRelaunch, wasHidden, isDnsChangeRunning))
        {
            ShowPage(AppPage.Home);
        }

        ApplyWindowTitle();

        // The introduction waits for its turn in Home's card slot from the first time
        // the window is shown, until it is closed or the app ends. It is recorded as
        // seen when it is first on screen, so it never comes back; while Home offers
        // an action it is not on screen (ShowOneHomeCard).
        if (!appPreferences.HasSeenIntroduction)
        {
            isIntroductionOpen = true;
            ShowOneHomeCard();
        }

        if (wasHidden)
        {
            TellWindowButtonsThePointerLeft();
        }

        AppWindow.Show();

        // Fitted when it is shown: Home may have changed while the window was hidden.
        lastMeasuresFittedFor = default;
        QueueFitOfWindowToHome();
        Activate();
        BringInFrontOfOtherWindows();
        if (wasHidden)
        {
            // A window that was out of sight comes back with a fresh check, so that what
            // it shows is what Windows holds now. Check again is no longer in the tray
            // menu for that reason. Not before the first check, which is already on its
            // way, and not during a change, which reads for itself.
            if (lastObservationShown is not null && !isDnsChangeRunning)
            {
                ReadWindowsNow(ObservationTrigger.WindowShownAgain);
            }
        }
    }

    /// <summary>
    /// Makes sure the window is really in front after it was asked for: restored when
    /// it was minimized, the foreground window when Windows allows that, and otherwise
    /// at least above the other windows.
    /// </summary>
    /// <remarks>
    /// Activating an open window that lay behind another did nothing that could be
    /// seen (owner's PC, build 0.1.1106.0: a click on the tray icon with the window
    /// behind another window). Windows decides who may take the foreground. A click
    /// on the app's own tray icon is normally a reason it accepts, and the request is
    /// now made to Windows directly. When Windows still refuses, the window is put
    /// at the top of the others without taking the keyboard, by being made topmost
    /// and ordinary again at once: it never stays above other windows, and it is not a
    /// dialog that holds the person there.
    /// </remarks>
    private void BringInFrontOfOtherWindows()
    {
        global::Windows.Win32.Foundation.HWND windowHandle = new(WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } minimizedPresenter)
        {
            minimizedPresenter.Restore();
        }

        global::Windows.Win32.PInvoke.SetForegroundWindow(windowHandle);
        if (global::Windows.Win32.PInvoke.GetForegroundWindow() == windowHandle)
        {
            return;
        }

        const global::Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS KeepPlaceSizeAndFocus =
            global::Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOMOVE
            | global::Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | global::Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE;
        global::Windows.Win32.PInvoke.SetWindowPos(windowHandle, new global::Windows.Win32.Foundation.HWND(-1), 0, 0, 0, 0, KeepPlaceSizeAndFocus);
        global::Windows.Win32.PInvoke.SetWindowPos(windowHandle, new global::Windows.Win32.Foundation.HWND(-2), 0, 0, 0, 0, KeepPlaceSizeAndFocus);
    }

    /// <summary>
    /// Shows the window as the notification-area icon and its menu ask for it: on Home,
    /// and, when it was hidden, at the corner of the screen where the icon is. A window
    /// that is already open is brought forward where it is, and not moved.
    /// </summary>
    /// <param name="iconRectangle">Where the icon is, or null when Windows did not say. The window then opens where it was.</param>
    /// <param name="mayBeFollowedByASecondClick">True for a left click on the icon, which may be the first half of a double-click.</param>
    public void ShowFromNotificationArea(ScreenRectangle? iconRectangle, bool mayBeFollowedByASecondClick)
    {
        if (isExiting)
        {
            return;
        }

        bool wasHidden = !AppWindow.IsVisible;
        if (wasHidden && iconRectangle is ScreenRectangle knownIconRectangle)
        {
            PlaceAtNotificationAreaCorner(knownIconRectangle);
        }

        ShowAndBringToFront();

        if (wasHidden && mayBeFollowedByASecondClick)
        {
            IgnoreASecondClickUnderThePointer();
        }
    }

    /// <summary>
    /// Opens the window from the tray menu's <c>Use Windows Defaults…</c> and asks the
    /// question that the DNS options page asks, with Cancel as the default. From there on it is the
    /// same flow: nothing changes unless the person confirms here and then approves the
    /// Windows prompt.
    /// </summary>
    public void AskAboutAutomaticDnsFromNotificationArea(ScreenRectangle? iconRectangle)
    {
        ShowFromNotificationArea(iconRectangle, mayBeFollowedByASecondClick: false);

        // The menu was built a moment ago, and things may have moved on since.
        if (!isExiting && ChooseNotificationAreaMenuAction() == NotificationAreaMenuAction.UseAutomaticDns)
        {
            OnUseAutomaticDnsClicked(this, new RoutedEventArgs());
        }
    }

    /// <summary>
    /// Which action item the tray menu holds now: the one the window itself offers. Reads
    /// what is shown and changes nothing.
    /// </summary>
    public NotificationAreaMenuAction ChooseNotificationAreaMenuAction()
    {
        return NotificationAreaMenu.ChooseAction(
            homeSummaryShown,
            isHomeShowingItsAction: !isActionHeldBackByResult,
            areThereSignsOfAnOrganizationOrVpn: isUseQuad9ConfirmedFirst,
            homeSummaryShown?.State ?? DnsProtectionState.NoInternet,
            isAutomaticDnsInUse: lastObservationShown is null || DnsChangeOffers.IsAutomaticDnsInUse(lastObservationShown),
            isDnsChangeRunning: isDnsChangeRunning || isQuestionShown);
    }

    /// <summary>
    /// Moves the hidden window to the corner of the work area nearest to the tray icon,
    /// on the monitor that holds the icon, and makes it smaller when it would not fit.
    /// </summary>
    /// <remarks>
    /// The work area is the screen without the taskbar. The window is first moved onto
    /// that monitor and only then measured, because Windows resizes a window that
    /// arrives on a monitor with another display scale.
    /// </remarks>
    private void PlaceAtNotificationAreaCorner(ScreenRectangle iconRectangle)
    {
        global::Windows.Graphics.RectInt32 iconRectangleForWindows = new(iconRectangle.Left, iconRectangle.Top, iconRectangle.Width, iconRectangle.Height);
        Microsoft.UI.Windowing.DisplayArea? displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromRect(iconRectangleForWindows, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
        if (displayArea is null)
        {
            return;
        }

        // A maximized window has no corner to go to; it is shown as it was.
        if (AppWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored })
        {
            return;
        }

        ScreenRectangle workArea = new(displayArea.WorkArea.X, displayArea.WorkArea.Y, displayArea.WorkArea.Width, displayArea.WorkArea.Height);
        isTheAppSizingTheWindow = true;
        AppWindow.Move(new global::Windows.Graphics.PointInt32(workArea.Left, workArea.Top));
        isTheAppSizingTheWindow = false;

        double displayScale = global::Windows.Win32.PInvoke.GetDpiForWindow(new global::Windows.Win32.Foundation.HWND(global::WinRT.Interop.WindowNative.GetWindowHandle(this))) / 96.0;
        ScreenRectangle placement = NotificationAreaWindowPlacement.PlaceAtIconCorner(
            workArea,
            iconCenterX: iconRectangle.Left + (iconRectangle.Width / 2),
            iconCenterY: iconRectangle.Top + (iconRectangle.Height / 2),
            AppWindow.Size.Width,
            AppWindow.Size.Height,
            margin: (int)(NotificationAreaCornerMargin * displayScale));
        SizeWindowByTheApp(placement.Width, placement.Height, new global::Windows.Graphics.PointInt32(placement.Left, placement.Top));

        // Remembered, so that fitting the window to Home keeps this corner in place.
        iconRectangleTheWindowIsPlacedAt = iconRectangle;
    }

    /// <summary>
    /// After a left click on the tray icon opened the window under the pointer, lets one
    /// double-click time pass before the page takes pointer input again.
    /// </summary>
    /// <remarks>
    /// A double-click on the icon is allowed, and its second click must only bring the
    /// window forward. For an icon on the taskbar it does: the pointer is still on the
    /// icon. For an icon in the overflow the window opens where the overflow was, so
    /// the second click would land on whatever part of the page is there. The page
    /// lets pointer input through for that short time instead. The title bar is not
    /// part of the page; it is at the far end of the window from the taskbar, where
    /// the pointer is not. The keyboard is not affected.
    /// </remarks>
    private void IgnoreASecondClickUnderThePointer()
    {
        global::Windows.Win32.PInvoke.GetCursorPos(out System.Drawing.Point pointerPosition);
        ScreenRectangle windowRectangle = new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        if (!windowRectangle.Contains(pointerPosition.X, pointerPosition.Y) || Content is not UIElement windowContent)
        {
            return;
        }

        windowContent.IsHitTestVisible = false;
        secondClickTimer ??= CreateSecondClickTimer(windowContent);
        secondClickTimer.Stop();
        secondClickTimer.Start();
    }

    private DispatcherQueueTimer CreateSecondClickTimer(UIElement windowContent)
    {
        DispatcherQueueTimer timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(global::Windows.Win32.PInvoke.GetDoubleClickTime());
        timer.IsRepeating = false;
        timer.Tick += (_, _) => windowContent.IsHitTestVisible = true;
        return timer;
    }

    /// <summary>
    /// Tells the title bar's buttons that the pointer is not on them, just before a
    /// hidden window is shown again.
    /// </summary>
    /// <remarks>
    /// The window is hidden by a click on its Close button, so the pointer is on that
    /// button when the window goes. Shown again, the button was still drawn as under
    /// the pointer, red with a white X, until the pointer next passed over the title bar.
    /// This is microsoft-ui-xaml issue 12232 (open, no reply from Microsoft): a TitleBar
    /// with ExtendsContentIntoTitleBar whose window is hidden by a click on Close. Posting
    /// WM_MOUSELEAVE to the child window of class ReunionWindowingCaptionControls, and
    /// WM_NCMOUSELEAVE and WM_POINTERLEAVE, changed nothing (builds 0.1.1099.0 to
    /// 0.9.5003.0). The workaround in that issue works: a non-client mouse move with the
    /// hit-test code HTNOWHERE, sent to the top-level window with the pointer's screen
    /// position, so the caption controls re-read where the pointer is. It is sent before
    /// the window is shown, because afterwards the red button is already drawn. It sets
    /// nothing on the title bar: its theme is left alone, as it must be while a contrast
    /// theme is switched (issue 27).
    /// </remarks>
    private void TellWindowButtonsThePointerLeft()
    {
        global::Windows.Win32.Foundation.HWND windowHandle = new(WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (!global::Windows.Win32.PInvoke.GetCursorPos(out System.Drawing.Point pointerPosition))
        {
            return;
        }

        // The message carries the screen position in its low and high words.
        nint screenPosition = (pointerPosition.Y << 16) | (pointerPosition.X & 0xFFFF);
        global::Windows.Win32.PInvoke.SendMessage(
            windowHandle,
            global::Windows.Win32.PInvoke.WM_NCMOUSEMOVE,
            (nuint)global::Windows.Win32.PInvoke.HTNOWHERE,
            screenPosition);
    }

    /// <summary>
    /// The window's pages. Home is the first. Details, DNS options and Settings are reached
    /// from Home; History and Technical details from Details.
    /// </summary>
    private enum AppPage
    {
        Home,
        ChangeDns,
        History,
        Settings,
        Details,
        TechnicalDetails,
        About,
        ThirdPartyLicenses,
        LookupView,
    }

    private static string DescribePageTitle(AppPage page)
    {
        return page switch
        {
            AppPage.ChangeDns => "DNS options",
            AppPage.History => "History",
            AppPage.Settings => "Preferences",
            AppPage.Details => "Details",
            AppPage.TechnicalDetails => "Technical details",
            AppPage.About => "About",
            AppPage.ThirdPartyLicenses => "Third-party licenses",
            AppPage.LookupView => "How a lookup travels",
            _ => "Home",
        };
    }

    /// <summary>
    /// Shows one page and hides the others. Changes nothing but what is on screen.
    /// </summary>
    /// <remarks>
    /// Keyboard focus goes to Back on a page and to Check again on Home: never to a button
    /// that changes DNS, so that a stray Enter cannot start a change.
    /// </remarks>
    /// <param name="page">The page to show.</param>
    /// <param name="isGoingBack">
    /// True when the page is one the person comes back to, by Back or by the breadcrumb.
    /// It is then scrolled to where it was. A page that is opened starts at its top.
    /// Either way its sections are closed (owner, 2026-12-13).
    /// </param>
    /// <param name="isByPointerClickOnBack">
    /// True when the person clicked or tapped Back itself. A screen reader then reads
    /// Back with its new name by itself, so the app does not say where Back leads.
    /// </param>
    private void ShowPage(AppPage page, bool isGoingBack = false, bool isByPointerClickOnBack = false)
    {
        // The keyboard focus leaves the page before the page changes, and is kept out
        // of it until the new page is laid out. Focus left on a control that is about
        // to be hidden (the card that was chosen, anything Tab had reached) falls onto
        // the first control of the page shown next; and the breadcrumb's list of steps
        // (a WinUI ItemsRepeater) puts the focus on a neighboring step whenever the step
        // that last had the focus is taken away, even when the focus has since gone
        // elsewhere, and that step is replaced in turn. Either way the focus ended on a
        // control of the new page and Windows scrolled that control into view: the page
        // was not where it had just been put (seen in build 0.1.1162.0), and for a
        // moment the focus was on a control of the page. Back is there to hold the
        // focus whenever the page left is not Home; from Home it is not shown yet, the
        // page opens at its top, and the focus is moved once Back is there (below).
        AppPage pageLeft = currentPage;
        bool isHome = page == AppPage.Home;
        if (isHome)
        {
            pagesBehindCurrentPage.Clear();
        }

        // Back is the title bar's own button. It says where it leads.
        backButtonName = $"Back to {DescribePageTitle(pagesBehindCurrentPage.Count > 0 ? pagesBehindCurrentPage[^1] : AppPage.Home)}";

        // The page's name is said first and Back after it, on every way to a page: a
        // screen reader speaks what it is told in the order it is told. In build
        // 0.1.1164.0 the name was said last, and it cut off the reading of Back
        // whenever the focus had been put on Back just before (draft 26 of the
        // acceptance run: only "Details" was heard on going back).
        //
        // Where Back has the focus already and stays shown (Enter on Back, Backspace,
        // Alt+Left, a click on a card or on the breadcrumb), the focus does not move,
        // and a screen reader reads nothing of Back, though Back now leads elsewhere.
        // Telling it that the focus is there did not make Narrator read it (draft 27,
        // build 0.1.1166.0), so in that case the app says where Back leads, after the
        // page's name.
        //
        // One exception: after a click or a tap on Back itself, Narrator does read
        // Back with its new name, though the focus was on it and stays there (6 of 6
        // over the acceptance runs on builds 0.1.1166.0 and 0.1.1168.0). Saying it too
        // had "Back to Home" heard twice (draft 28), so there the app says the page's
        // name alone.
        bool isBackShownOnBothPages = !isHome && pageLeft != AppPage.Home && titleBarBackButton is not null;
        bool wasFocusOnBackAlready = isBackShownOnBothPages
            && Content.XamlRoot is XamlRoot rootBeforeTheChange
            && ReferenceEquals(FocusManager.GetFocusedElement(rootBeforeTheChange), titleBarBackButton);
        bool doesAScreenReaderReadBackByItself = !wasFocusOnBackAlready || isByPointerClickOnBack;
        if (page != pageLeft)
        {
            AnnouncePageToScreenReader(page, whereBackLeadsWhenItIsNotRead: doesAScreenReaderReadBackByItself ? null : backButtonName);
        }

        // The page's scrolling area holds the focus on Home, and a screen reader then
        // reads it: named, it says "Dashboard" and not a bare "pane" (owner,
        // 2026-12-14, decision 156). On the other pages the focus is on Back, and the
        // area has no name, so that nothing calls another page by Home's word.
        NameThePageWhileItHoldsTheFocus(isHome);

        // Home is shown with no control holding the keyboard focus (owner, 2026-12-14,
        // decision 146). Before Back is hidden: Windows moves the focus by itself when
        // the control that has it goes, and then chooses a control.
        //
        // The same when a page is opened from Home. Back is not shown yet, and the
        // card that was chosen goes with Home. For the moment until Back is there the
        // focus rests on the page, as it did while the page was always a Tab stop
        // (one focus event on the page, then Back: pre-check of build 0.1.1192.0);
        // left to Windows it would now fall on the first control of the page that opens.
        if (isHome || pageLeft == AppPage.Home)
        {
            RestFocusOnThePage(isHomeShown: isHome);
        }

        isFocusHeldOnBackWhileThePageChanges = false;
        if (isBackShownOnBothPages && titleBarBackButton is not null)
        {
            // Named for the new page before it takes the focus, or a screen reader
            // would read where Back led from the page being left.
            AutomationProperties.SetName(titleBarBackButton, backButtonName);
            MoveFocusTo(titleBarBackButton);
            isFocusHeldOnBackWhileThePageChanges = Content.XamlRoot is XamlRoot xamlRoot
                && ReferenceEquals(FocusManager.GetFocusedElement(xamlRoot), titleBarBackButton);
        }

        HomePage.Visibility = page == AppPage.Home ? Visibility.Visible : Visibility.Collapsed;
        ChangeDnsPage.Visibility = page == AppPage.ChangeDns ? Visibility.Visible : Visibility.Collapsed;
        HistoryPage.Visibility = page == AppPage.History ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == AppPage.Settings ? Visibility.Visible : Visibility.Collapsed;
        DetailsPage.Visibility = page == AppPage.Details ? Visibility.Visible : Visibility.Collapsed;
        TechnicalDetailsPage.Visibility = page == AppPage.TechnicalDetails ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = page == AppPage.About ? Visibility.Visible : Visibility.Collapsed;
        ThirdPartyLicensesPage.Visibility = page == AppPage.ThirdPartyLicenses ? Visibility.Visible : Visibility.Collapsed;
        LookupViewPage.Visibility = page == AppPage.LookupView ? Visibility.Visible : Visibility.Collapsed;
        if (pageLeft == AppPage.LookupView && page != AppPage.LookupView)
        {
            LeaveLookupView();
        }

        if (isHome && pageLeft != AppPage.Home)
        {
            // Home is shown again: its path draws itself in once more (option C).
            pathRevealStartedAtTick = Environment.TickCount64;
            PlayPathReveal(TimeSpan.Zero);
        }

        if (page == AppPage.ThirdPartyLicenses)
        {
            ShowThirdPartyLicensesOnce();
        }

        CloseSectionsOfEveryPage();

        // The breadcrumb: Home, the pages behind, this page. Its last step is the page's
        // name, and for a screen reader the control is the page's heading with that name.
        // Its place goes with it: an empty place would still take a row's spacing.
        PageBreadcrumbPlace.Visibility = isHome ? Visibility.Collapsed : Visibility.Visible;
        PageBreadcrumb.Visibility = isHome ? Visibility.Collapsed : Visibility.Visible;
        PageBreadcrumb.ItemsSource = isHome
            ? null
            : PageTrail.ListSteps(AppPage.Home, pagesBehindCurrentPage, page).Select(DescribePageTitle).ToList();
        AutomationProperties.SetName(PageBreadcrumb, isHome ? string.Empty : DescribePageTitle(page));

        AppTitleBar.IsBackButtonVisible = !isHome;

        // "Today" and "Yesterday" are counted from the moment they are drawn.
        if (page == AppPage.History)
        {
            ShowRecentChanges();
        }
        else if (page == AppPage.Details)
        {
            ShowCheckedAndLastChange();
        }
        else if (page == AppPage.LookupView && pageLeft != AppPage.LookupView)
        {
            OpenLookupView(LookupViewMoment.Now);
        }

        currentPage = page;

        // Coming back to Home fits the window again; the other pages leave it as it is.
        if (page == AppPage.Home)
        {
            lastMeasuresFittedFor = default;
            QueueFitOfWindowToHome();
        }

        ShowOneHomeCard();

        // A page that is opened starts at its top. A page the person comes back to is
        // put where it was scrolled to when it was left, once its content is laid out;
        // before that the view cannot be moved further than the page before was long.
        double scrollOffset = isGoingBack && scrollOffsetOfPagesLeft.TryGetValue(page, out double offsetWhenLeft) ? offsetWhenLeft : 0;
        scrollOffsetOfPagesLeft.Remove(page);
        if (isHome)
        {
            scrollOffsetOfPagesLeft.Clear();
        }

        if (scrollOffset > 0)
        {
            PagesPanel.UpdateLayout();
        }

        PageScrollViewer.ChangeView(horizontalOffset: null, verticalOffset: scrollOffset, zoomFactor: null, disableAnimation: true);

        // A page puts the keyboard focus on Back. Home puts it on no control: the page
        // itself was given it above, before Back was hidden (decision 146).
        if (!isHome)
        {
            // The title bar shows its Back button a moment after it is asked to, so the
            // focus is moved once that has happened.
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, NameAndFocusTitleBarBackButton);
        }
    }

    /// <summary>
    /// Has a screen reader say the name of the page that has just been shown: "DNS
    /// setting", "Details", "Home" (owner, 2026-12-13). Changes nothing for a person
    /// without a screen reader.
    /// </summary>
    /// <remarks>
    /// The focus goes to Back when a page opens, so that it never starts on a button
    /// that changes DNS. Back is outside the page and says where it leads back to, so
    /// without this a screen reader said where the person had come from and never
    /// where they now were (acceptance run on build 0.1.1161.0: only "Back to Home,
    /// button"). Said through the page's scrolling area, which is on screen on every
    /// page; a later page's name replaces one not yet spoken.
    /// </remarks>
    /// <param name="page">The page shown.</param>
    /// <param name="whereBackLeadsWhenItIsNotRead">
    /// Back's new name ("Back to Home") where a screen reader will not read Back by
    /// itself, because the focus was on it already; null where it will. It is then
    /// said after the page's name: "Details. Back to Home."
    /// </param>
    private void AnnouncePageToScreenReader(AppPage page, string? whereBackLeadsWhenItIsNotRead)
    {
        string pageName = DescribePageTitle(page);
        FrameworkElementAutomationPeer.CreatePeerForElement(PageScrollViewer)?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.ImportantMostRecent,
            whereBackLeadsWhenItIsNotRead is null ? pageName : $"{pageName}. {whereBackLeadsWhenItIsNotRead}.",
            "DnsGuardianPageShown");
    }

    /// <summary>
    /// Refuses a move of the keyboard focus into the page while one page gives way to
    /// another and Back holds the focus (see <see cref="ShowPage"/>). And on Home,
    /// where Windows chooses a control by itself, puts the focus on the page instead
    /// (decision 146). Changes nothing at any other time: Tab, a click and a screen
    /// reader move the focus as always.
    /// </summary>
    /// <remarks>
    /// Windows chooses by itself when the window first opens and when the control that
    /// had the focus goes (a card that gives way, a link in it, a button made
    /// unavailable): then it takes the first control of the page or the one after the
    /// control that went (the card with the path, on build 0.1.1179.0, draft 33). Such
    /// a move comes from no input device, in no direction, and from nothing that is
    /// still shown. A screen reader's or a test tool's own request also comes from no
    /// input device, but from the page or a control that is still there, and is left
    /// alone. So is the focus Windows gives back to where it was, as to the button a
    /// question was asked from when the question is closed: Windows may give the
    /// focus back, and may not choose.
    /// </remarks>
    private void OnPagesGettingFocus(UIElement sender, GettingFocusEventArgs gettingFocusEventArguments)
    {
        if (isFocusHeldOnBackWhileThePageChanges)
        {
            gettingFocusEventArguments.TryCancel();
            return;
        }

        // A move that follows the Tab key at once is the person's, also where Windows
        // carries it out: the Tab that goes round from Home's last control arrives on
        // Check again with nothing that tells it from Windows' own choice but the key.
        bool wasTheMoveMadeWithTab = Environment.TickCount64 - tabKeyWentDownAtTick < LongestTimeFromTabKeyToItsMoveInMilliseconds;
        bool isWindowsChoosingByItself = currentPage == AppPage.Home
            && !wasTheMoveMadeWithTab
            && gettingFocusEventArguments.InputDevice == FocusInputDeviceKind.None
            && gettingFocusEventArguments.Direction == FocusNavigationDirection.None
            && !IsShownAndAvailable(gettingFocusEventArguments.OldFocusedElement)
            && !ReferenceEquals(gettingFocusEventArguments.NewFocusedElement, lastElementFocusedInThePages);
        if (isWindowsChoosingByItself)
        {
            // The page can take the focus only as a Tab stop. If Windows does not
            // let the move be sent there, the page is none again at once.
            NameThePageWhileItHoldsTheFocus(isHomeShown: true);
            PageScrollViewer.IsTabStop = true;
            if (!gettingFocusEventArguments.TrySetNewFocusedElement(PageScrollViewer))
            {
                PageScrollViewer.IsTabStop = false;
                PageScrollViewer.ClearValue(AutomationProperties.NameProperty);
            }
        }
    }

    /// <summary>
    /// Gives the title bar's Back button its name and tooltip, and the keyboard focus
    /// when a page has just been opened.
    /// </summary>
    /// <remarks>
    /// The focus never starts on a button that changes DNS. On a page it starts on
    /// Back, which is in the title bar; without this it would fall on the first
    /// control of the page, which on DNS options is Use Quad9. When the button cannot
    /// be found, the breadcrumb's first link takes the focus instead: it changes nothing either.
    /// </remarks>
    private void NameAndFocusTitleBarBackButton()
    {
        // The new page is laid out by now: the focus may go into it again.
        isFocusHeldOnBackWhileThePageChanges = false;

        if (currentPage == AppPage.Home)
        {
            return;
        }

        titleBarBackButton ??= FindButtonByName(AppTitleBar, "PART_BackButton");
        if (titleBarBackButton is null)
        {
            // The breadcrumb's first link, Home, which changes nothing either.
            if (FocusManager.FindFirstFocusableElement(PageBreadcrumb) is Control firstStep)
            {
                MoveFocusTo(firstStep);
            }

            return;
        }

        AutomationProperties.SetName(titleBarBackButton, backButtonName);
        SetToolTipForThePointerOnly(titleBarBackButton, $"{backButtonName} (Alt+Left)");
        MoveFocusTo(titleBarBackButton);
    }

    /// <summary>
    /// Gives a button a tooltip that is shown under the pointer and not when the
    /// keyboard focus arrives.
    /// </summary>
    /// <remarks>
    /// Windows opens a tooltip beside a button that takes the keyboard focus. Back takes
    /// the focus whenever a page opens, and its tooltip lay over the page's title;
    /// Check again's lay over the state's sentence (build 0.1.1107.0, issue 30). There
    /// is no place beside either button that holds no text at every window size, so
    /// the tooltip is closed again when it opens without the pointer on the button.
    /// The X of a card on Home is treated the same: its tooltip would lie over
    /// whatever is above the card.
    /// The button's name is still given to a screen reader, and Alt+Left and Alt+C
    /// still work.
    /// </remarks>
    private static void SetToolTipForThePointerOnly(Button button, string text)
    {
        if (ToolTipService.GetToolTip(button) is ToolTip existingToolTip && existingToolTip.Tag is string)
        {
            existingToolTip.Content = text;
            return;
        }

        // The tag marks the tooltip as one made here, with its handler already attached.
        // It starts out transparent, because Windows has already opened it by the time
        // it can be closed: without that it was on the screen for about 15 to 30
        // thousandths of a second (measured on local build 0.1.720.0).
        ToolTip toolTip = new() { Content = text, Tag = nameof(SetToolTipForThePointerOnly), Opacity = 0 };
        toolTip.Opened += (_, _) =>
        {
            if (button.IsPointerOver)
            {
                toolTip.Opacity = 1;
            }
            else
            {
                toolTip.IsOpen = false;
            }
        };
        toolTip.Closed += (_, _) => toolTip.Opacity = 0;
        ToolTipService.SetToolTip(button, toolTip);
    }

    /// <summary>
    /// Finds a button inside one of Windows' controls by the name Windows gives that
    /// part: Back in the title bar, the X of a result card.
    /// </summary>
    private static Button? FindButtonByName(DependencyObject parent, string partName)
    {
        int childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int childIndex = 0; childIndex < childCount; childIndex++)
        {
            DependencyObject child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, childIndex);
            if (child is Button foundButton && foundButton.Name == partName)
            {
                return foundButton;
            }

            if (FindButtonByName(child, partName) is Button foundDeeper)
            {
                return foundDeeper;
            }
        }

        return null;
    }

    /// <summary>
    /// Notes that the pointer is in use, for the focus rectangle, and goes back when
    /// the mouse's back button is pressed on a page.
    /// </summary>
    private void OnPointerPressedAnywhere(object sender, PointerRoutedEventArgs pointerEventArguments)
    {
        wasLastInputFromKeyboard = false;
        if (currentPage != AppPage.Home
            && sender is UIElement content
            && pointerEventArguments.GetCurrentPoint(content).Properties.IsXButton1Pressed)
        {
            GoBack();
        }
    }

    /// <summary>
    /// A press on a part of the page that is no control, such as a margin or the room
    /// under the last card: the page itself takes the keyboard focus, so that no
    /// control keeps it and its rectangle.
    /// </summary>
    /// <remarks>
    /// Windows does this by itself for a scrolling area that is a Tab stop. The page
    /// is one only while it holds the focus (see the window's GotFocus handler), so
    /// with a control focused such a press left the focus and its rectangle on that
    /// control (acceptance run on build 0.1.1197.0, draft 40; on build 0.1.1190.0
    /// the page took it). A text that can be selected, and a text with a link in
    /// it, deal with a press themselves and are left alone.
    /// </remarks>
    private void OnPointerPressedOnNoControlOfThePage(object sender, PointerRoutedEventArgs pointerEventArguments)
    {
        if (isExiting
            || PageScrollViewer.XamlRoot is not XamlRoot xamlRoot
            || !pointerEventArguments.GetCurrentPoint(PageScrollViewer).Properties.IsLeftButtonPressed
            || ReferenceEquals(FocusManager.GetFocusedElement(xamlRoot), PageScrollViewer))
        {
            return;
        }

        for (DependencyObject? element = pointerEventArguments.OriginalSource as DependencyObject;
            element is not null && !ReferenceEquals(element, PageScrollViewer);
            element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element))
        {
            bool doesItDealWithThePressItself = element is TextBlock { IsTextSelectionEnabled: true }
                or RichTextBlock { IsTextSelectionEnabled: true }
                || (element is TextBlock textWithInlines && textWithInlines.Inlines.Any(inline => inline is Microsoft.UI.Xaml.Documents.Hyperlink));
            if (doesItDealWithThePressItself)
            {
                return;
            }
        }

        RestFocusOnThePage(isHomeShown: currentPage == AppPage.Home);
    }

    /// <summary>
    /// Moves the keyboard focus to a control. The focus rectangle is drawn only when the
    /// person last used the keyboard; otherwise the control has the focus without it.
    /// </summary>
    /// <remarks>
    /// Windows draws the rectangle for focus set "programmatically" whenever it takes
    /// the last input to have been the keyboard, which it does at start, before any
    /// input at all. So the kind of focus is chosen here.
    /// </remarks>
    private void MoveFocusTo(Control control)
    {
        if (control.XamlRoot is not null)
        {
            control.Focus(wasLastInputFromKeyboard ? FocusState.Keyboard : FocusState.Pointer);
        }
    }

    private void OnPageLinkClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        if (sender is FrameworkElement { Tag: string pageName } && Enum.TryParse(pageName, out AppPage page))
        {
            // Back from a page opened on Details returns to Details.
            RememberWhereThePageIsScrolledTo();
            if (currentPage != AppPage.Home)
            {
                pagesBehindCurrentPage.Add(currentPage);
            }

            ShowPage(page);
        }
    }

    /// <summary>Opens the History page from the link in Home's header.</summary>
    private void OnHistoryLinkClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        RememberWhereThePageIsScrolledTo();
        ShowPage(AppPage.History);
    }

    /// <summary>
    /// Closes the sections of every page, but for the one group its page is for. Called
    /// whenever a page is shown, so a page never shows a section left open earlier,
    /// whether it is opened or come back to (owner, 2026-12-13: "I don't see the point
    /// of keeping them open").
    /// </summary>
    /// <remarks>
    /// Every page and not only the one shown: the sections of the page being left are
    /// closed here while it is hidden, so nothing is seen folding when it is shown
    /// again. A page that had a section open is shorter when the person comes back,
    /// so it is then about where it was scrolled to, not exactly.
    /// </remarks>
    private void CloseSectionsOfEveryPage()
    {
        foreach (CommunityToolkit.WinUI.Controls.SettingsExpander section in (CommunityToolkit.WinUI.Controls.SettingsExpander[])[WhatThisMeansExpander, WhatYouCanDoExpander, WhenSettingsChangeExpander, WhyOnlyQuad9Expander, NotificationsExpander, AdaptersExpander])
        {
            section.IsExpanded = false;
        }

        // The one group that is open when its page is shown: it is what the page is for.
        DnsServersExpander.IsExpanded = true;

        foreach (Expander changeRow in RecentChangesPanel.Children.OfType<Expander>())
        {
            changeRow.IsExpanded = false;
        }

        foreach (Expander licenseText in ThirdPartyLicensesPage.Children.OfType<Expander>())
        {
            licenseText.IsExpanded = false;
        }
    }

    /// <summary>Notes how far down the page being left is scrolled, for when the person comes back to it.</summary>
    private void RememberWhereThePageIsScrolledTo()
    {
        scrollOffsetOfPagesLeft[currentPage] = PageScrollViewer.VerticalOffset;
    }

    /// <summary>
    /// A step of the breadcrumb was chosen: goes back to that page and forgets the later
    /// ones, so that Back then leads where the breadcrumb says. The last step is the
    /// page shown and leads nowhere.
    /// </summary>
    private void OnBreadcrumbItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs eventArguments)
    {
        GoBackToStep(eventArguments.Index);
    }

    /// <summary>
    /// Backspace goes back a page, as in Windows Settings. Not while a field that takes
    /// text has the keyboard focus, where Backspace deletes a character; not while one
    /// of the app's questions is open; and not on Home, which has nothing behind it.
    /// </summary>
    private void OnBackspaceAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs invokedEventArguments)
    {
        if (currentPage == AppPage.Home || isQuestionShown || IsKeyboardFocusInAFieldThatTakesText())
        {
            return;
        }

        GoBack();
        invokedEventArguments.Handled = true;
    }

    private bool IsKeyboardFocusInAFieldThatTakesText()
    {
        return Content.XamlRoot is XamlRoot xamlRoot
            && FocusManager.GetFocusedElement(xamlRoot) is TextBox or RichEditBox or PasswordBox or AutoSuggestBox or NumberBox or ComboBox { IsEditable: true };
    }

    private void OnTitleBarBackRequested(TitleBar sender, object eventArguments)
    {
        if (currentPage != AppPage.Home)
        {
            // Back raises this for a click, a tap, Enter and Space alike. Only after a
            // click or a tap does a screen reader read Back again by itself (see ShowPage).
            bool isByPointerClickOnBack = !wasLastInputFromKeyboard && titleBarBackButton is { IsPointerOver: true };
            GoBack(isByPointerClickOnBack);
        }
    }

    private void OnBackAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs invokedEventArguments)
    {
        if (currentPage != AppPage.Home)
        {
            GoBack();
            invokedEventArguments.Handled = true;
        }
    }

    private void GoBack(bool isByPointerClickOnBack = false)
    {
        GoBackToStep(PageTrail.IndexOfStepBehind(pagesBehindCurrentPage), isByPointerClickOnBack);
    }

    /// <summary>
    /// Goes back to a step of the way here (PageTrail): 0 is Home. Back and the
    /// breadcrumb both end here, so they cannot disagree.
    /// </summary>
    private void GoBackToStep(int stepIndex, bool isByPointerClickOnBack = false)
    {
        if (currentPage != AppPage.Home && PageTrail.TryGoBackTo(AppPage.Home, pagesBehindCurrentPage, stepIndex, out AppPage pageToShow))
        {
            ShowPage(pageToShow, isGoingBack: true, isByPointerClickOnBack);
        }
    }

    /// <summary>Really closes the window. Used only when the user chooses Exit.</summary>
    public void CloseForExit()
    {
        isExiting = true;
        endForWindowsTimer?.Stop();
        pageSizeCheckTimer?.Stop();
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

        if (isBeingEndedByWindows)
        {
            // Windows' close request, which follows its "the app is being ended". The
            // window stays as it is for the moment until the app closes it on its way out.
            closingArguments.Cancel = true;
            return;
        }

        // The close button sends DNS Guardian to the tray instead of ending it.
        closingArguments.Cancel = true;
        sender.Hide();

        // Said once, the first time this happens, so that nobody is left with a
        // program running that they believe they closed. It is not one of the
        // notifications about DNS, so the setting for those does not govern it. When
        // Windows shows no notifications for the app, nothing is shown.
        if (!appPreferences.HasSaidAppKeepsRunning)
        {
            SavePreferences(appPreferences with { HasSaidAppKeepsRunning = true });
            NotificationRequested?.Invoke(this, new UserNotification(
                "DNS Guardian is still running",
                "It stays in the notification area so it can tell you when DNS settings change. To exit, right-click its icon and choose Exit.",
                IsWarning: false,
                currentStateIconName));
        }
    }

    private void OnCloseIntroductionClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // The X that has the focus goes with its card.
        RestFocusOnThePage(isHomeShown: true);
        isIntroductionOpen = false;
        ShowOneHomeCard();
    }

    private void OnChangeResultClosed(InfoBar sender, InfoBarClosedEventArgs closedEventArguments)
    {
        ShowLastChangeOnDetails(null);
        isActionHeldBackByResult = false;
        ShowHomeActions();
        ShowOneHomeCard();
    }

    /// <summary>
    /// Shows or hides the part of Home's one card that holds the action and its
    /// reason, under the path, and fills it. It is hidden while a change runs, when
    /// the change's progress is shown, and while a result card stands in for it.
    /// Changes nothing in Windows.
    /// </summary>
    private void ShowHomeActions()
    {
        HomeRecommendation? recommendation = homeSummaryShown is null
            ? null
            : HomeRecommendationDescriber.Describe(homeSummaryShown, FindQuad9TestReportForWhatIsObserved(out _), isUseQuad9ConfirmedFirst);
        bool isCardShown = recommendation is not null && !isDnsChangeRunning && !isActionHeldBackByResult;
        if (!isCardShown)
        {
            RestFocusOnThePageIfItIsIn(RecommendationCard);
        }

        RecommendationCard.Visibility = isCardShown ? Visibility.Visible : Visibility.Collapsed;
        if (recommendation is null)
        {
            return;
        }

        RecommendationDescriptionText.Text = recommendation.Description;

        // The filled button marks the one action the app recommends, and it does not
        // recommend a change it will first question.
        UseQuad9HomeButton.Style = (Style)Application.Current.Resources[recommendation.IsRecommended ? "AccentButtonStyle" : "DefaultButtonStyle"];

        bool isUseQuad9 = recommendation.Action == HomeRecommendationAction.UseQuad9;
        UseQuad9HomeButton.Visibility = isUseQuad9 ? Visibility.Visible : Visibility.Collapsed;
        SeeWhatItChangesLink.Visibility = isUseQuad9 ? Visibility.Visible : Visibility.Collapsed;
        UseAutomaticDnsHomeButton.Visibility = isUseQuad9 ? Visibility.Collapsed : Visibility.Visible;

        // The reason is read with the button, wherever a screen reader lands on it.
        string reason = $"{recommendation.Title}. {recommendation.Description}";
        AutomationProperties.SetHelpText(UseQuad9HomeButton, isUseQuad9 ? reason : string.Empty);
        AutomationProperties.SetHelpText(UseAutomaticDnsHomeButton, isUseQuad9 ? string.Empty : reason);
    }

    /// <summary>
    /// Home shows one card above its own card. When several apply, the one that
    /// matters most now is shown: the result of a change, then the organization
    /// card, then the introduction. The next shows when the one before it is closed
    /// or no longer applies.
    /// </summary>
    /// <remarks>
    /// The introduction does not stand beside the card with Use Quad9 or Use Windows
    /// Defaults. It did until build 0.1.1200.0, and with both cards the first Home
    /// was taller than a laptop's screen, so it scrolled with its last card cut
    /// (acceptance run on build 0.1.1197.0, point GV; owner, 2026-12-14). It waits,
    /// and comes the first time Home has no action to offer; until it has been on
    /// screen it is not counted as seen. An offer to start with Windows stood here
    /// too until build 0.1.1206.0; that is now on by default
    /// (<see cref="TurnOnStartWithWindowsOnceAsync"/>).
    /// </remarks>
    private void ShowOneHomeCard()
    {
        // Before the first reading Home is taken to offer an action, so that a card
        // does not show for a moment and go when the reading comes.
        bool isHomeOfferingAnAction = homeSummaryShown is null or { OffersUseQuad9: true } or { OffersUseAutomaticDns: true };
        bool isResultShown = ChangeResultInfoBar.IsOpen;
        bool isOrganizationCardShown = !isResultShown && organizationCardForHome is not null;

        // Nor while a change runs: Home then shows the state the change led to, which
        // may offer no action, with the change's progress in the action's place.
        bool isIntroductionShown = !isResultShown
            && !isOrganizationCardShown
            && isIntroductionOpen
            && !isHomeOfferingAnAction
            && !isDnsChangeRunning;
        bool isOnHome = currentPage == AppPage.Home;

        // A card that goes while one of its controls has the focus gives the focus to
        // the page first (draft 33).
        foreach ((FrameworkElement card, bool isShown) in (ReadOnlySpan<(FrameworkElement, bool)>)[
            (ChangeResultInfoBar, isResultShown),
            (OrganizationCard, isOrganizationCardShown),
            (IntroductionCard, isIntroductionShown)])
        {
            if (!isShown)
            {
                RestFocusOnThePageIfItIsIn(card);
            }
        }

        ChangeResultInfoBar.Visibility = isResultShown ? Visibility.Visible : Visibility.Collapsed;
        OrganizationCard.Visibility = isOrganizationCardShown ? Visibility.Visible : Visibility.Collapsed;
        IntroductionCard.Visibility = isIntroductionShown ? Visibility.Visible : Visibility.Collapsed;

        HomeCardSlot.Visibility = isOnHome && (isResultShown || isOrganizationCardShown || isIntroductionShown)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (isOnHome && isIntroductionShown && !appPreferences.HasSeenIntroduction)
        {
            SavePreferences(appPreferences with { HasSeenIntroduction = true });
        }
    }

    private void OnCheckAgainClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        CheckAgain();
    }

    /// <summary>
    /// Reads Windows again at once, as "Check again" in the window asks for. It changes
    /// nothing.
    /// </summary>
    public void CheckAgain()
    {
        ReadWindowsNow(ObservationTrigger.UserRequested);
    }

    /// <summary>
    /// Reads Windows at once and names why, so that Technical details says "requested
    /// with Check again" only when Check again was chosen. It changes nothing.
    /// </summary>
    private void ReadWindowsNow(ObservationTrigger trigger)
    {
        if (!isExiting)
        {
            observationMonitor.ObserveNow(trigger);
        }
    }

    /// <summary>
    /// Puts the keyboard focus on the page itself, so that no control has it: nothing
    /// is drawn, Enter and Space do nothing, and the first Tab goes to the first
    /// control. Home is shown this way (owner, 2026-12-14, decision 146: "i am fine
    /// with no focus on the home page. in fact i prefer it").
    /// </summary>
    /// <remarks>
    /// The focus has to be somewhere. Left to itself, Windows puts it on the first
    /// control of the page, which on Home is Check again (seen on build 0.1.1175.0),
    /// whenever a window opens or the control that had the focus goes. The page's
    /// scroll viewer can take the focus for this reason only. It is a Tab stop while
    /// it holds the focus and at no other time (see the window's GotFocus handler),
    /// so Tab leaves it for the first control and never arrives on it.
    /// </remarks>
    /// <param name="isHomeShown">
    /// True when the page that is shown, or about to be, is Home. The scrolling area
    /// is then named for a screen reader (<see cref="NameThePageWhileItHoldsTheFocus"/>).
    /// </param>
    private void RestFocusOnThePage(bool isHomeShown)
    {
        if (PageScrollViewer.XamlRoot is not null)
        {
            NameThePageWhileItHoldsTheFocus(isHomeShown);
            PageScrollViewer.IsTabStop = true;
            PageScrollViewer.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>
    /// Names the page's scrolling area "Dashboard" on Home, for the time it holds the
    /// focus itself, and leaves it without a name otherwise.
    /// </summary>
    /// <remarks>
    /// A screen reader says the names of what a control stands in. Named for as long
    /// as Home was shown, the area was said before a control of Home whenever the
    /// window came to the front: "Dashboard pane, Check again, button" (acceptance
    /// run on build 0.1.1190.0, point GT). The owner wants the word only where the
    /// page itself has the focus (2026-12-14, decision 163). The window's GotFocus
    /// handler takes the name away when a control gets the focus. Set before the
    /// area takes the focus, or a screen reader would read it unnamed.
    /// </remarks>
    private void NameThePageWhileItHoldsTheFocus(bool isHomeShown)
    {
        if (isHomeShown)
        {
            AutomationProperties.SetName(PageScrollViewer, NameOfHomeForScreenReaders);
        }
        else
        {
            PageScrollViewer.ClearValue(AutomationProperties.NameProperty);
        }
    }

    // When the Tab key last went down. A move of the focus that follows it within
    // half a second was made with that key, and is never taken for a choice Windows
    // made by itself (OnPagesGettingFocus): half a second is far longer than the move
    // takes and far shorter than the time to a move the person did not make with it.
    private const long LongestTimeFromTabKeyToItsMoveInMilliseconds = 500;
    private long tabKeyWentDownAtTick = long.MinValue / 2;

    // The control in the pages that last took the keyboard focus, by whatever means.
    private DependencyObject? lastElementFocusedInThePages;

    private void OnPagesGotFocus(object sender, RoutedEventArgs routedEventArguments)
    {
        lastElementFocusedInThePages = routedEventArguments.OriginalSource as DependencyObject;
    }

    /// <summary>
    /// Once the page itself holds the focus, no control is "where the focus was": what
    /// Windows then gives a control by itself is a choice, not a giving back
    /// (<see cref="OnPagesGettingFocus"/>).
    /// </summary>
    private void OnPageScrollViewerGotFocus(object sender, RoutedEventArgs routedEventArguments)
    {
        if (ReferenceEquals(routedEventArguments.OriginalSource, PageScrollViewer))
        {
            lastElementFocusedInThePages = null;
        }
    }

    /// <summary>
    /// Before the app takes one of Home's cards away: when a control of that card has
    /// the keyboard focus, the page takes it first, so that Windows does not choose a
    /// control when the card goes.
    /// </summary>
    /// <remarks>
    /// <see cref="OnPagesGettingFocus"/> catches the choice Windows makes, but not
    /// always: with the app behind another window, the card "An organization appears
    /// to run this PC" went while its link had the focus, and the card with the path
    /// took it, with its rectangle (acceptance run on build 0.1.1189.0, draft 33, 2 of
    /// 2). Moving the focus before the card goes does not depend on how Windows
    /// reports its own move.
    /// </remarks>
    /// <param name="card">The card that is about to be hidden.</param>
    private void RestFocusOnThePageIfItIsIn(FrameworkElement card)
    {
        if (currentPage != AppPage.Home || card.Visibility != Visibility.Visible || card.XamlRoot is not XamlRoot xamlRoot)
        {
            return;
        }

        for (DependencyObject? element = FocusManager.GetFocusedElement(xamlRoot) as DependencyObject; element is not null; element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element))
        {
            if (ReferenceEquals(element, card))
            {
                RestFocusOnThePage(isHomeShown: true);
                return;
            }
        }
    }

    /// <summary>
    /// The X of a result card has the focus when it is pressed with the keyboard, and
    /// goes with the card. The page takes the focus before that, so that Windows does
    /// not choose a control (on build 0.1.1179.0 it chose the card with the path, draft 33).
    /// </summary>
    private void OnChangeResultCloseButtonClicked(InfoBar sender, object eventArguments)
    {
        if (currentPage == AppPage.Home)
        {
            RestFocusOnThePage(isHomeShown: true);
        }
    }

    /// <summary>
    /// True for an element that is in the window and shown: neither it nor anything
    /// around it is collapsed, and a control is available.
    /// </summary>
    private static bool IsShownAndAvailable(DependencyObject? element)
    {
        if (element is not FrameworkElement { IsLoaded: true } frameworkElement || element is Control { IsEnabled: false })
        {
            return false;
        }

        for (DependencyObject? ancestor = frameworkElement; ancestor is not null; ancestor = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(ancestor))
        {
            if (ancestor is UIElement { Visibility: Visibility.Collapsed })
            {
                return false;
            }
        }

        return true;
    }

    // True once the third-party licenses have been read into their page.
    private bool areThirdPartyLicensesShown;

    /// <summary>
    /// Fills the page Third-party licenses the first time it is shown: the software in
    /// the package that others wrote, each with its license (owner decisions 147 and
    /// 155). Changes nothing.
    /// </summary>
    /// <remarks>
    /// The text is the package's own file, at a fixed place in the app's folder; no
    /// path comes from input. It is shown by its headings
    /// (<see cref="DnsGuardian.Core.About.NoticesDocument"/>): the opening words, a card
    /// for each component with its links, and each long part, such as a license text,
    /// in a card that opens. Ordinary cards on an ordinary page: as rows of one card's
    /// list, on builds 0.1.1186.0 and 0.1.1187.0, they were drawn wrongly.
    /// </remarks>
    private void ShowThirdPartyLicensesOnce()
    {
        if (areThirdPartyLicensesShown)
        {
            return;
        }

        areThirdPartyLicensesShown = true;
        string noticesText;
        try
        {
            noticesText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md"));
        }
        catch (Exception unexpectedException) when (unexpectedException is IOException or UnauthorizedAccessException)
        {
            // An event handler must not let an exception escape: it would end the app.
            noticesText = "The third-party licenses could not be read from the app's folder.";
        }

        DnsGuardian.Core.About.NoticesOutline outline = DnsGuardian.Core.About.NoticesDocument.ReadOutline(noticesText);
        if (outline.Introduction.Count > 0)
        {
            ThirdPartyLicensesPage.Children.Add(CreateNoticesText(outline.Introduction, isSecondary: false));
        }

        foreach (DnsGuardian.Core.About.NoticesSection section in outline.Sections)
        {
            if (section.Subsections.Count == 0)
            {
                ThirdPartyLicensesPage.Children.Add(CreateNoticesCard(section.Title, section.Blocks));
                continue;
            }

            // A style, not a brush: a style's color follows the theme (App.xaml).
            ThirdPartyLicensesPage.Children.Add(new TextBlock { Text = section.Title, Style = (Style)Application.Current.Resources["DnsGuardianCardGroupHeadingStyle"] });
            if (section.Blocks.Count > 0)
            {
                ThirdPartyLicensesPage.Children.Add(CreateNoticesText(section.Blocks, isSecondary: false));
            }

            foreach (DnsGuardian.Core.About.NoticesSubsection subsection in section.Subsections)
            {
                ThirdPartyLicensesPage.Children.Add(CreateNoticesCard(subsection.Title, subsection.Blocks));
            }
        }
    }

    /// <summary>
    /// A card for one part of the licenses: its title with its text under it, or,
    /// for a long part such as a license text, a card that opens under its title.
    /// </summary>
    private static FrameworkElement CreateNoticesCard(string title, IReadOnlyList<DnsGuardian.Core.About.NoticesBlock> blocks)
    {
        const int MostCharactersShownOpen = 600;
        bool isLong = blocks.Sum(block => block.Text.Length) > MostCharactersShownOpen;
        return isLong
            ? CreateNoticesCardThatOpens(title, blocks)
            : new CommunityToolkit.WinUI.Controls.SettingsCard { Header = title, Description = CreateNoticesText(blocks, isSecondary: true) };
    }

    private static Expander CreateNoticesCardThatOpens(string title, IReadOnlyList<DnsGuardian.Core.About.NoticesBlock> blocks)
    {
        // The title is a text that wraps. Given as plain words it stood on one line
        // and was cut where the card ended: five titles at Text size 200% in the
        // smallest window (acceptance runs on builds 0.1.1189.0 and 0.1.1197.0, draft
        // 38). The card is then named in so many words, and the text is not a second
        // item for a screen reader.
        TextBlock titleText = new() { Text = title, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAccessibilityView(titleText, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Expander card = new()
        {
            Header = titleText,
            Content = CreateNoticesText(blocks, isSecondary: false),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(card, title);
        return card;
    }

    /// <summary>
    /// The paragraphs and list items of one part of the licenses. The text can be
    /// selected and copied. A link opens its address in the person's browser: the
    /// address is one the notices file names, always over https (NoticesDocument),
    /// and DNS Guardian itself contacts nothing.
    /// </summary>
    /// <remarks>
    /// A line that holds only links is a row of links that are controls of their own,
    /// which wraps where it does not fit. As words inside a line of text they could
    /// be reached by Tab and clicked, but a screen reader's own move onto one left the
    /// keyboard focus where it was, and Narrator's Enter opened nothing (acceptance
    /// run on build 0.1.1189.0, point GQ). The middle dots between them are not
    /// drawn: scan mode stopped on each.
    /// </remarks>
    private static StackPanel CreateNoticesText(IReadOnlyList<DnsGuardian.Core.About.NoticesBlock> blocks, bool isSecondary)
    {
        StackPanel text = new() { Spacing = 6 };
        foreach (DnsGuardian.Core.About.NoticesBlock block in blocks)
        {
            IReadOnlyList<DnsGuardian.Core.About.NoticesSpan> spansOfBlock = DnsGuardian.Core.About.NoticesDocument.ReadSpans(block.Text);
            if (DnsGuardian.Core.About.NoticesDocument.IsLineOfLinks(spansOfBlock))
            {
                Controls.WrappingRowPanel links = new() { Spacing = 16 };
                foreach (DnsGuardian.Core.About.NoticesSpan span in spansOfBlock.Where(span => span.LinkAddress is not null))
                {
                    // The app's link style by name. Inside a card's description the
                    // card's own style for links took its place: there the links were
                    // not underlined, and a long one was cut where the card ended
                    // instead of wrapping (acceptance run on build 0.1.1197.0, draft 45).
                    HyperlinkButton link = new()
                    {
                        Style = (Style)Application.Current.Resources["DnsGuardianLinkStyle"],
                        Content = span.Text,
                        NavigateUri = span.LinkAddress,
                        Padding = new Thickness(0),
                        MinHeight = 0,
                        MinWidth = 0,
                        BorderThickness = new Thickness(0),
                    };
                    if (isSecondary)
                    {
                        // The size of the card's small text, which the links stand under.
                        link.FontSize = 12;
                    }

                    links.Children.Add(link);
                }

                text.Children.Add(links);
                continue;
            }

            // Under a card's title the text is small and in the color of secondary
            // text, as every card's description is. A style, not a brush: a style's
            // color follows the theme (App.xaml).
            TextBlock blockText = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            if (isSecondary)
            {
                blockText.Style = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"];
            }

            if (block.Kind == DnsGuardian.Core.About.NoticesBlockKind.ListItem)
            {
                blockText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u2022 " });
            }

            foreach (DnsGuardian.Core.About.NoticesSpan span in spansOfBlock)
            {
                if (span.LinkAddress is null)
                {
                    blockText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = span.Text });
                    continue;
                }

                Microsoft.UI.Xaml.Documents.Hyperlink link = new() { NavigateUri = span.LinkAddress };
                link.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = span.Text });
                blockText.Inlines.Add(link);
            }

            text.Children.Add(blockText);
        }

        return text;
    }

    /// <summary>The name the files of a state's mark begin with, such as "StateSecured".</summary>
    internal static string GetStateIconName(DnsProtectionState state)
    {
        return state switch
        {
            DnsProtectionState.DnsSecured => "StateSecured",
            DnsProtectionState.DnsPartlySecured => "StatePartlySecured",
            DnsProtectionState.DnsNotSecured => "StateNotSecured",
            // DNS via Rule shares the mark of DNS via VPN: in both, something other than
            // the person's own connections is asked first and nothing is judged.
            DnsProtectionState.DnsViaVpn or DnsProtectionState.DnsViaRule => "StateViaVpn",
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

    /// <summary>
    /// Shows on Home, under the status row's text, where a running change stands, and
    /// has a screen reader say it. The action is not shown meanwhile.
    /// </summary>
    private void ShowDnsChangeProgress(DnsChangeProgress progress)
    {
        ChangeProgressTitleText.Text = progress.Title;
        ChangeProgressMessageText.Text = progress.Message;
        ChangeProgressRing.IsActive = true;
        RestFocusOnThePageIfItIsIn(RecommendationCard);
        RecommendationCard.Visibility = Visibility.Collapsed;
        HomeChangeProgressArea.Visibility = Visibility.Visible;
        AnnounceToScreenReader(ChangeProgressTitleText, $"{progress.Title}. {progress.Message}", "DnsGuardianDnsChange");
    }

    private void HideDnsChangeProgress()
    {
        ChangeProgressRing.IsActive = false;
        HomeChangeProgressArea.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Shows on Home what a DNS change came to. The card stays until it is closed or the
    /// next change starts. A screen reader reads an InfoBar when it opens.
    /// </summary>
    /// <param name="changeResult">The result to show.</param>
    /// <param name="offersRestore">
    /// True after a change that was made and kept and can be undone: the card then
    /// carries Restore previous settings.
    /// </param>
    /// <param name="holdsBackAction">
    /// True when the card stands in for Home's action until it is closed.
    /// </param>
    private void ShowDnsChangeResult(DnsChangeResult changeResult, bool offersRestore = false, bool holdsBackAction = false)
    {
        ChangeResultInfoBar.IsOpen = false;
        ChangeResultInfoBar.Severity = changeResult.Severity switch
        {
            DnsChangeResultSeverity.Error => InfoBarSeverity.Error,
            DnsChangeResultSeverity.Warning => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Informational,
        };
        // A change that was made and kept is one line with its undo on Home. What else
        // it said stands on Details (decision 171); every other result keeps its card.
        bool isKeptChange = offersRestore && changeResult.Severity == DnsChangeResultSeverity.Informational;
        ChangeResultInfoBar.Title = isKeptChange ? changeResult.Title + "." : changeResult.Title;
        ChangeResultInfoBar.Message = isKeptChange ? string.Empty : changeResult.Message;
        changeResultsShown++;
        ShowLastChangeOnDetails(isKeptChange && changeResult.Outcome == DnsChangeOutcome.Completed ? changeResult.Message : null);

        // The helper's own words are shown only when something needs attention. On a
        // result that needs none they add nothing the title has not said.
        // Nor on a change that was put back: the put-back worked, and nothing is left to
        // attend to. They stay where something failed and is still unresolved.
        bool isDetailShown = changeResult.TechnicalDetail is not null
            && changeResult.Severity != DnsChangeResultSeverity.Informational
            && changeResult.Outcome != DnsChangeOutcome.RolledBack;
        ChangeResultDetailText.Text = isDetailShown ? "Technical detail: " + changeResult.TechnicalDetail : string.Empty;
        ChangeResultDetailText.Visibility = isDetailShown ? Visibility.Visible : Visibility.Collapsed;
        RestoreFromResultButton.Visibility = offersRestore ? Visibility.Visible : Visibility.Collapsed;

        // A result that needs no attention is a plain card, as drawn; a warning or an
        // error keeps Windows' sign for it.
        ChangeResultInfoBar.IsIconVisible = changeResult.Severity != DnsChangeResultSeverity.Informational;
        ChangeResultInfoBar.IsOpen = true;
        isActionHeldBackByResult = holdsBackAction;
        ShowHomeActions();
        ShowOneHomeCard();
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

#if DNSGUARDIAN_SCREENSHOT_STATES
        // A developer's local build only (ScreenshotStates.cs). A rewritten observation
        // is shown like an early one: never compared, recorded or notified about.
        string screenshotFolderPath = global::Windows.Storage.ApplicationData.Current.LocalFolder.Path;
        observation = ScreenshotStates.Replace(observation, screenshotFolderPath);
        isEarlyObservation = true;

        // Anything simulated is marked in the title bar, so that it can never be taken
        // for the PC's real state.
        AppTitleBar.Subtitle = ScreenshotStates.IsActive(screenshotFolderPath) ? "Simulated" : "Preview";
        if (Content is FrameworkElement windowContent)
        {
            windowContent.RequestedTheme = ScreenshotStates.FindTheme(screenshotFolderPath);
        }
#endif

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);

        FindingsText.Text = DnsProtectionDescriber.DescribeFindings(evaluation);
        FindingsPanel.Visibility = evaluation.Findings.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        ShowExplanation(DnsExplainer.Explain(observation, evaluation));

        ConnectivityText.Text = DnsObservationDescriber.DescribeConnectivity(observation.WindowsConnectivityState);
        ActiveConnectionText.Text = DnsObservationDescriber.DescribeActiveConnections(observation);
        Ipv4DnsText.Text = DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetwork);
        Ipv6DnsText.Text = DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetworkV6);
        VpnIndicationText.Text = DnsObservationDescriber.DescribeVpnIndication(observation);

        // Read again with every observation. Until build 0.1.1141.0 this was read only at
        // start and at Check again, so after a name-resolution rule was removed the card on
        // Home kept the look of a change that is confirmed first until the next Check again.
        // It is a few local questions to Windows and three registry keys; nothing on the network.
        managedEnvironmentSignals = managedEnvironmentReader.ReadSignals();

#if DNSGUARDIAN_SCREENSHOT_STATES
        managedEnvironmentSignals = ScreenshotStates.ReplaceSignals(managedEnvironmentSignals, global::Windows.Storage.ApplicationData.Current.LocalFolder.Path);
#endif

        OrganizationManagementAssessment organizationAssessment = OrganizationManagementAssessor.Assess(managedEnvironmentSignals, observation);
        OrganizationSummaryText.Text = OrganizationManagementDescriber.DescribeSummary(organizationAssessment);
        OrganizationFindingsText.Text = OrganizationManagementDescriber.DescribeFindings(organizationAssessment);
        OrganizationFindingsText.Visibility = organizationAssessment.Findings.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ManagedEnvironmentDiagnosticsText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"Domain: {managedEnvironmentSignals.DomainJoinState}. Microsoft Entra ID: {managedEnvironmentSignals.EntraJoinState}. Device management: {(managedEnvironmentSignals.IsEnrolledInDeviceManagement is null ? "Unknown" : managedEnvironmentSignals.IsEnrolledInDeviceManagement.Value ? "Enrolled" : "NotEnrolled")}. Name-resolution rules set by policy: {managedEnvironmentSignals.PolicyNameResolutionRuleCount}; set on this PC: {managedEnvironmentSignals.LocalNameResolutionRuleCount}, of which under Windows' own label ({NameResolutionRule.WindowsOwnRuleLabel}) and not counted as a sign: {observation.NameResolutionRules.Count(rule => rule.IsWindowsOwnByItsName)}. DNS servers or suffixes set by policy: {(managedEnvironmentSignals.HasPolicyDnsClientSettings ? "yes" : "no")}. Assessment: {organizationAssessment.Likelihood}.");

        isOrganizationLikely = organizationAssessment.Likelihood == OrganizationManagementLikelihood.Likely;
        organizationSignsShown = DescribeSignsOfAnOrganization(organizationAssessment);
        // Also while a rule for every name is in effect: setting Quad9 on the connections
        // would not change who is asked first, so it is never the recommended action then.
        isUseQuad9ConfirmedFirst = organizationAssessment.Likelihood != OrganizationManagementLikelihood.NoIndication
            || evaluation.RuleForEveryName is not null;
        HomeSummary homeSummary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely);

        // Before anything of this reading is shown, also of an early one: a result of
        // Quad9's test belongs to the settings it was made for. On build 0.1.1143.0 the
        // early reading after a rule to Quad9 was removed was shown for about a second
        // with the test made while the rule stood ("Set Quad9 on this PC too").
        whatIsObservedNow = DescribeWhatWasObserved(homeSummary);
        doesWindowsReportNormalInternetAccessNow = observation.WindowsConnectivityState.HasNormalInternetAccess;
        ShowHome(homeSummary, OrganizationManagementDescriber.DescribeHomeCard(organizationAssessment));
        lastObservationShownAtUtc = observation.ObservedAtUtc;
        lastObservationShown = observation;
        ShowCheckedAndLastChange();
        ShowWhichChangesAreOffered();

        adaptersTextShown = DnsObservationDescriber.DescribeAllAdapters(observation);
        ShowAdapters(DnsObservationDescriber.DescribeAdapterFacts(observation));
        ChangeNotificationText.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"Windows network status changes: {observationMonitor.WindowsNetworkStatusChangeCount}. DNS configuration change signals: {observationMonitor.DnsConfigurationChangeSignalCount} (watching {dnsConfigurationChangeNotifier.WatchedKeyCount} places where Windows keeps DNS settings{(dnsConfigurationChangeNotifier.HasLostNotifications ? "; WARNING: some change notifications were lost" : string.Empty)}). Last check: {DnsObservationDescriber.DescribeTrigger(observation.Trigger)}.");

#if DNSGUARDIAN_SCREENSHOT_STATES
        string screenshotExtra = ScreenshotStates.FindExtra(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path);
        if (screenshotExtra == "ResultCard")
        {
            ShowDnsChangeResult(
                DnsChangeResultDescriber.DescribeProfileAfterChange(
                    new DnsChangeResult(DnsChangeOutcome.Completed, DnsChangeResultSeverity.Informational, "Quad9 is set", DnsChangeResultDescriber.KeptChangeWords, null),
                    DnsProfile.Quad9Secure,
                    lastObservationShown ?? observation),
                offersRestore: true);
        }
        else if (screenshotExtra == "ResultAutomaticDns")
        {
            ShowDnsChangeResult(
                new DnsChangeResult(DnsChangeOutcome.Completed, DnsChangeResultSeverity.Informational, "DNS now comes from the network", "Your Wi-Fi and Ethernet connections take their DNS servers from the network. Lookups are not encrypted unless the network provides that.", null),
                offersRestore: true,
                holdsBackAction: true);
        }
        else if (screenshotExtra == "ResultPutBack")
        {
            ShowDnsChangeResult(
                new DnsChangeResult(DnsChangeOutcome.RolledBack, DnsChangeResultSeverity.Warning, DnsChangeCoordinator.ChangeWasUndoneTitle, "Windows stopped reporting Internet access after Quad9 was set, so your previous settings were put back.", "The previous settings of 1 adapter(s) were put back and confirmed."),
                holdsBackAction: true);
        }
        else if (screenshotExtra == "ResultNothingChanged")
        {
            ShowDnsChangeResult(DnsChangeResult.CreateNothingWasChanged("You declined the Windows prompt."));
        }
        else
        {
            ChangeResultInfoBar.IsOpen = false;
            ShowOneHomeCard();
        }

        // The dialog before Use Windows Defaults, drawn without its button being chosen.
        // Whatever is answered, nothing follows.
        if (screenshotExtra == "AutomaticDnsDialog" && !isScreenshotDialogShown)
        {
            isScreenshotDialogShown = true;
            _ = ShowWithCancelFocusedAsync(CreateUseAutomaticDnsDialog());
        }
        else if (screenshotExtra != "AutomaticDnsDialog")
        {
            isScreenshotDialogShown = false;
        }

        // The two steps of a running change, drawn without running one.
        if (screenshotExtra is "WaitingForApproval" or "CheckingInternet")
        {
            ShowDnsChangeProgress(screenshotExtra == "WaitingForApproval" ? DnsChangeResultDescriber.WaitingForApproval : DnsChangeResultDescriber.CheckingInternetStillWorks);
        }
        else if (!isDnsChangeRunning)
        {
            HideDnsChangeProgress();
        }

        // A simulated test result is shown on Details' card as a real one would be.
        ShowQuad9TestResult();
#endif

        EvaluationShown?.Invoke(this, evaluation);

        if (!isEarlyObservation)
        {
            WatchForChanges(observation, evaluation, homeSummary);

            // Quad9's test, made by itself when the rule says one is due. After the
            // watch: it informs only and takes no part in what is compared or notified.
            ConsiderQuad9TestMadeByItself(observation, homeSummary);

            // The latest change may be the one just recorded.
            ShowCheckedAndLastChange();
            ShowWhichChangesAreOffered();
        }
    }

    /// <summary>The window's title with the state in it, once a state has been shown.</summary>
    private string? windowTitleWithTheState;

    /// <summary>
    /// Gives the window its title with the state. Called again when the title bar has
    /// loaded and when the window is shown or activated: after a start the title set
    /// with the first state was replaced by the title bar's own text, and the taskbar
    /// and Alt+Tab showed "DNS Guardian" until the next change of state (acceptance
    /// run on 0.1.1127.0, every start).
    /// </summary>
    private void ApplyWindowTitle()
    {
        // Not once the window is closing: a closed window refuses a title with an error.
        if (isExiting || windowTitleWithTheState is null)
        {
            return;
        }

        Title = windowTitleWithTheState;
        AppWindow.Title = windowTitleWithTheState;
    }

    /// <summary>
    /// Shows Home's words and marks for one observation. Reads nothing and changes nothing
    /// in Windows.
    /// </summary>
    private void ShowHome(HomeSummary homeSummary, OrganizationHomeCard? organizationCard)
    {
        currentStateIconName = GetStateIconName(homeSummary.StateAtTheTop ?? DnsProtectionState.NoInternet);

        foreach ((string stateIconName, BitmapIcon stateMark) in stateMarksAtTheTop)
        {
            stateMark.Visibility = stateIconName == currentStateIconName ? Visibility.Visible : Visibility.Collapsed;
        }

        StateTitleText.Text = homeSummary.StateTitle;
        StateSentenceText.Text = homeSummary.DescribeSentenceOnHome(FindQuad9TestReportForWhatIsObserved(out bool isQuad9TestPending), isQuad9TestPending);
        ShowCheckedAndLastChange();
        ShowHomeConnectionCards(homeSummary);

        // The state is in the window's title, so the taskbar and Alt+Tab carry it, and a
        // screen reader hears it when the window opens. The title bar the app draws
        // shows the app's name only (decision 42). Before that decision the title bar
        // had to be given the same text: in build 0.1.1033.0, with only the window's
        // title set, the state showed for a tenth of a second and then gave way to the
        // title bar's text. That was the visible text; the window's own title holds.
        windowTitleWithTheState = $"DNS Guardian - {homeSummary.StateTitle}";
        ApplyWindowTitle();

        // Nothing tells a screen reader when the words on Home change. Said once per
        // change, never on a repeat of the same state.
        string stateAnnouncement = $"{homeSummary.StateTitle}. {homeSummary.StateSentence.TrimEnd('.')}.";
        if (stateAnnouncement != lastAnnouncedState)
        {
            lastAnnouncedState = stateAnnouncement;
            AnnounceToScreenReader(StateTitleText, stateAnnouncement, "DnsGuardianProtectionState");
        }

        organizationCardForHome = organizationCard;
        OrganizationCardTitleText.Text = organizationCard?.Title ?? string.Empty;
        OrganizationCardMessageText.Text = organizationCard?.Message ?? string.Empty;

        // With signs of an organization or a VPN the change is confirmed first, so Use
        // Quad9 is not the button the eye is led to: it is an ordinary button, and
        // its card has no tag. The dialog after it is pressed says why.
        // While a change runs its progress is shown and the card is not, and after
        // some results the result card stands in for it.
        homeSummaryShown = homeSummary;
        ShowHomeActions();
        // The same holds on the DNS options page: the filled look marks the one
        // action the app recommends, and it does not recommend a change it will
        // first question.
        // Turn on (malware blocking) applies the same choice as Use Quad9, so it follows
        // the same rule.
        Style useQuad9ButtonStyle = (Style)Application.Current.Resources[isUseQuad9ConfirmedFirst ? "DefaultButtonStyle" : "AccentButtonStyle"];
        UseQuad9Button.Style = useQuad9ButtonStyle;
        TurnOnMalwareBlockingButton.Style = useQuad9ButtonStyle;

        // Unavailable until the first check. The app never gives it the keyboard focus
        // (decisions 144 and 146).
        CheckAgainButton.IsEnabled = true;

        // Details carries what Home does not spell out.
        WhySentenceText.Text = homeSummary.WhySentence;
        ConnectionCardsPanel.Children.Clear();

        // A rule for every name is asked before any connection, so its card stands
        // above them, with a pointer to the test that looks behind it.
        if (homeSummary.RuleForEveryNameCard is HomeRuleCard ruleForEveryNameCard)
        {
            ConnectionCardsPanel.Children.Add(CreateRuleCard(ruleForEveryNameCard));
            ConnectionCardsPanel.Children.Add(new TextBlock
            {
                Text = HomeRuleCard.AskQuad9Caption,
                // A style, not a brush: a style's color follows the theme (App.xaml).
                Style = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 0, 0, 8),
            });
        }

        loggingLineHostsOnDetails.Clear();
        LookupPathStrip stripForConnectionLines = DescribeThePathNow(homeSummary);
        HomeConnectionGroup? groupOfCardBefore = null;
        foreach (HomeEvidenceRow evidenceRow in homeSummary.EvidenceRows)
        {
            // The same two headings as on Home, and only with a VPN or virtual network.
            if (homeSummary.HasVpnOrVirtualNetwork && evidenceRow.Group != groupOfCardBefore)
            {
                ConnectionCardsPanel.Children.Add(CreateConnectionGroupHeading(homeSummary.DescribeGroupHeading(evidenceRow.Group)));
            }

            groupOfCardBefore = evidenceRow.Group;
            ConnectionCardsPanel.Children.Add(CreateConnectionCard(homeSummary, stripForConnectionLines, evidenceRow, homeSummary.DescribeTransportFor(evidenceRow, FindQuad9TestReportForWhatIsObserved(out _)?.Transport ?? DnsGuardian.Core.Quad9Test.LookupTransport.NotReported)));
        }

        // Rules for particular names that lead to no VPN: listed here, and nowhere else.
        if (homeSummary.OtherNameResolutionRules.Count > 0)
        {
            ConnectionCardsPanel.Children.Add(CreateConnectionGroupHeading(HomeRuleCard.OtherRulesHeading));
            foreach (HomeRuleCard ruleCard in homeSummary.OtherNameResolutionRules)
            {
                ConnectionCardsPanel.Children.Add(CreateRuleCard(ruleCard));
            }
        }

        // On Home this sentence is the reason on the card with Use Windows Defaults, so it is not said twice.
        bool isSecondaryLineOnDetails = homeSummary.SecondaryLine.Length > 0 && !homeSummary.OffersUseAutomaticDns;
        SecondaryLineText.Text = isSecondaryLineOnDetails ? homeSummary.SecondaryLine : string.Empty;
        SecondaryLineText.Visibility = isSecondaryLineOnDetails ? Visibility.Visible : Visibility.Collapsed;

        ShowOneHomeCard();
    }

    /// <summary>
    /// Fills the strip on Home that draws the path a lookup takes: this PC, the stops,
    /// the DNS service, with a mark on each stretch, a line per path when a VPN or a
    /// rule is involved, and under it one or two sentences that say the same. It
    /// stands where the connection cards stood; they are on Details, which the strip
    /// opens (request 13, part B).
    /// </summary>
    /// <remarks>
    /// The strip is one element for the keyboard and for a screen reader, which reads
    /// the sentences: nothing is conveyed by the drawing alone. In a window too
    /// narrow for the drawing, at a large Text size, the labels wrap first; when
    /// there is still not room, the drawing gives way and the sentence remains.
    /// </remarks>
    private void ShowHomeConnectionCards(HomeSummary homeSummary)
    {
        // The page "How a lookup travels" borrows the marks Home's drawing keeps, so it is
        // drawn again once this drawing has taken them back.
        DispatcherQueue.TryEnqueue(RefreshLookupViewIfOpen);
        LookupPathStrip strip = DescribeThePathNow(homeSummary);

        HomeConnectionCardsPanel.Margin = new Thickness(0);
        DetailsHomeCard.Visibility = Visibility.Collapsed;
        if (strip.Lines.Count == 0 && strip.Explainer.Count == 0)
        {
            // Before the first reading, and with every adapter off, there is no path
            // to draw; Details is still reached. The card with the path goes: when it
            // has the keyboard focus the page takes it first (decision 158 b).
            HideTheOpenReadableStretchPanel();
            if (homeStripCard is not null)
            {
                RestFocusOnThePageIfItIsIn(homeStripCard);
            }

            HomeConnectionCardsPanel.Children.Clear();
            HomeLoggingLineHost.Visibility = Visibility.Collapsed;
            DetailsHomeCard.Visibility = Visibility.Visible;
            return;
        }

        int indexOfEyeWithFocus = FindIndexOfEyeWithFocus();
        if (indexOfEyeWithFocus >= 0)
        {
            indexOfEyeWaitingForFocus = indexOfEyeWithFocus;
        }

        FrameworkElement drawing = CreateLookupPathDrawing(strip, out double widthTheDrawingNeeds, out List<(FrameworkElement Stretch, int Position)> stretchesToReveal);
        StackPanel stripContent = new() { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        stripContent.Children.Add(drawing);
        Border hairlineAboveTheExplainer = CreatePathHairline();
        if (strip.LinesNotShown > 0)
        {
            stripContent.Children.Add(new TextBlock
            {
                Text = LookupPathStrip.DescribeLinesNotShown(strip.LinesNotShown),
                // A style, not a brush: a style's color follows the theme (App.xaml).
                Style = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"],
            });
        }

        // One short explainer, centered at the bottom of the card, under a hairline.
        // Where the sentence would only repeat the header there is none (request 17,
        // part D), and no hairline; that sentence then shows only in place of the
        // drawing, so that the card is never empty.
        bool hasExplainer = strip.Explainer.Count > 0 || strip.WhoCanRecordEachName.Length > 0;
        stripContent.Children.Add(hairlineAboveTheExplainer);

        StackPanel explainer = new() { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (string sentence in strip.Explainer.Count > 0 ? strip.Explainer : strip.ExplainerInPlaceOfTheDrawing)
        {
            explainer.Children.Add(CreatePathExplainerLine(sentence, strip.HasOrderNumbers));
        }

        if (strip.WhoCanRecordEachName.Length > 0)
        {
            explainer.Children.Add(CreatePathExplainerLine(strip.WhoCanRecordEachName, hasOrderNumbers: false));
        }

        stripContent.Children.Add(explainer);
        hairlineAboveTheExplainer.Visibility = hasExplainer ? Visibility.Visible : Visibility.Collapsed;
        explainer.Visibility = hasExplainer ? Visibility.Visible : Visibility.Collapsed;

        // The drawing gives way when the card is narrower than it needs, as at Text
        // size 200% in the smallest window. The card's width does not depend on the
        // drawing, so this cannot go back and forth.
        stripContent.SizeChanged += (_, sizeChange) =>
        {
            drawing.Visibility = sizeChange.NewSize.Width >= widthTheDrawingNeeds ? Visibility.Visible : Visibility.Collapsed;
            bool isDrawingShown = drawing.Visibility == Visibility.Visible;
            hairlineAboveTheExplainer.Visibility = isDrawingShown && hasExplainer ? Visibility.Visible : Visibility.Collapsed;
            explainer.Visibility = hasExplainer || !isDrawingShown ? Visibility.Visible : Visibility.Collapsed;
        };

        // The card places its header at the left, as wide as its words. Made as wide
        // as the card's text column, the drawing has the room there is.
        stripContent.Loaded += (_, _) =>
        {
            if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(stripContent) is FrameworkElement headerPlace)
            {
                headerPlace.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        };

        // The card itself is made once and kept; a reading replaces what it shows and
        // what a screen reader is told of it. Made anew at every reading, the card
        // that had the keyboard focus was taken away with it, and the focus went
        // elsewhere on the page (acceptance run on build 0.1.1169.0, point FS).
        if (homeStripCard is null)
        {
            // The frame round it is the card's (PathCardFrame in MainWindow.xaml): it
            // also holds the two lines under the path, so this part has no frame of
            // its own. It keeps a card's ordinary fill, and so a card's ordinary
            // highlight under the pointer. Square: the card's head is above it.
            homeStripCard = new Controls.PageLinkCard
            {
                Tag = nameof(AppPage.Details),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
            };
            homeStripCard.Chosen += OnPageLinkClicked;
            // The name says where the card leads: it opens the page Details (owner, 2026-12-12).
            AutomationProperties.SetName(homeStripCard, "Details: the path a lookup takes");
        }

        // One element for a screen reader: every text inside is hidden from it, and
        // the card's description says all of them (seen in build 0.1.1121.0: the
        // stops' names were read as texts of their own).
        HideTextsFromScreenReader(stripContent);
        HideTheOpenReadableStretchPanel();
        if (indexOfEyeWithFocus >= 0)
        {
            // The page takes the focus before the old eye is taken away, so that Windows
            // does not choose where it goes (decision 158 b). A new eye takes it on Loaded.
            RestFocusOnThePage(isHomeShown: true);
        }

        homeStripCard.Header = stripContent;
        AutomationProperties.SetFullDescription(homeStripCard, $"{strip.SpokenSentence} {strip.WhoCanRecordEachName}".Trim());
        GiveFocusToTheNewEye();
        ShowHomeLoggingLine(strip);
        if (!HomeConnectionCardsPanel.Children.Contains(homeStripCard))
        {
            HomeConnectionCardsPanel.Children.Clear();
            HomeConnectionCardsPanel.Children.Add(homeStripCard);
        }

        // The path draws itself in (option C) when the drawing is a new one or a
        // reading has just ended; never while "Asking Quad9…" turns, which is no
        // reading yet. A drawing made again for the same reading, as at another
        // Text size, carries on a reveal still under way and is otherwise shown whole.
        string drawingKey = string.Join('|', strip.Lines.Select(line => line.SpokenSentence + line.EndMark));
        bool isReadingStillToCome = strip.Lines.Any(line => line.EndMark == PathEndMark.BeingChecked);
        pathStretchesToReveal = stretchesToReveal;
        if (!isReadingStillToCome)
        {
            // A reading makes the drawing several times in a few moments (the state,
            // then Quad9's test). A drawing made again for the same reading carries
            // on the reveal that is under way (stretches already begun are left drawn), so that the
            // later one does not show the whole path at once in the middle of it.
            long millisecondsRevealed = pathRevealStartedAtTick is long startedAtTick ? Environment.TickCount64 - startedAtTick : long.MaxValue;
            if (isPathRevealDue || drawingKey != pathDrawingKeyShown)
            {
                isPathRevealDue = false;
                pathRevealStartedAtTick = Environment.TickCount64;
                PlayPathReveal(TimeSpan.Zero);
            }
            else if (millisecondsRevealed < (PathRevealTimePerStretch * stretchesToReveal.Count).TotalMilliseconds)
            {
                PlayPathReveal(TimeSpan.FromMilliseconds(millisecondsRevealed));
            }
        }

        pathDrawingKeyShown = isReadingStillToCome ? pathDrawingKeyShown : drawingKey;
    }

    /// <summary>Home's card with the path a lookup takes, once there has been a path to draw.</summary>
    private Controls.PageLinkCard? homeStripCard;

    /// <summary>The stretches of the drawing now shown, with their place in the order they are revealed across the drawing.</summary>
    private List<(FrameworkElement Stretch, int Position)> pathStretchesToReveal = [];

    /// <summary>What the drawing last revealed was a drawing of, so that a drawing made again for the same reading is not revealed again.</summary>
    private string? pathDrawingKeyShown;

    /// <summary>True from the end of a reading (Check again's, or one made by itself) until the next drawing, which is then revealed even if it is the same.</summary>
    private bool isPathRevealDue;

    /// <summary>
    /// When the reveal now under way, or last made, began, in <see cref="Environment.TickCount64"/> milliseconds, or null before
    /// any reveal: a step of the system clock must not make a reveal's age negative.
    /// </summary>
    private long? pathRevealStartedAtTick;

    /// <summary>How long one stretch takes to be revealed, and how long the next waits for it.</summary>
    private static readonly TimeSpan PathRevealTimePerStretch = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Reveals each stretch of the path from its start to its end, one after the other
    /// across the whole drawing, row 1 first, as the reading has just been made (option C). Only a clip over the
    /// stretch, with its mark and token, moves: the stops, their labels, the end mark
    /// and the state mark are not touched. Once, never looped. With Windows' animation
    /// effects off nothing is done, and the drawing is shown at once. Focus and what a
    /// screen reader is told do not change.
    /// </summary>
    /// <param name="alreadyRevealed">How long the reveal has been under way, for a drawing made again in the middle of it.</param>
    private void PlayPathReveal(TimeSpan alreadyRevealed)
    {
        if (!WindowsUiSettings.AnimationsEnabled)
        {
            return;
        }

        foreach ((FrameworkElement stretch, int position) in pathStretchesToReveal)
        {
            RevealStretch(stretch, position, alreadyRevealed);
        }
    }

    /// <summary>
    /// Hides a stretch with a clip and takes the clip away from its start to its end
    /// after the stretches before it in the drawing (none if it is already under way), with Windows' decelerate curve. The
    /// clip is removed when it ends, so that nothing stays cut (the glow's round ends
    /// reach past the stretch).
    /// </summary>
    private static void RevealStretch(FrameworkElement stretch, int position, TimeSpan alreadyRevealed)
    {
        TimeSpan start = (PathRevealTimePerStretch * position) - alreadyRevealed;
        // A stretch already under way is left as it is, drawn: the reveal's curve is not
        // linear in time, so starting it again part-way would pull it back and redraw it.
        if (start < TimeSpan.Zero)
        {
            return;
        }

        void StartTheClip()
        {
            Microsoft.UI.Composition.Visual visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(stretch);
            Microsoft.UI.Composition.Compositor compositor = visual.Compositor;
            Microsoft.UI.Composition.InsetClip clip = compositor.CreateInsetClip();
            clip.RightInset = (float)stretch.ActualWidth;
            visual.Clip = clip;

            Microsoft.UI.Composition.ScalarKeyFrameAnimation uncover = compositor.CreateScalarKeyFrameAnimation();
            uncover.InsertKeyFrame(1f, 0f, compositor.CreateCubicBezierEasingFunction(new System.Numerics.Vector2(0.1f, 0.9f), new System.Numerics.Vector2(0.2f, 1f)));
            uncover.Duration = PathRevealTimePerStretch;
            uncover.DelayTime = start;
            uncover.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;

            Microsoft.UI.Composition.CompositionScopedBatch batch = compositor.CreateScopedBatch(Microsoft.UI.Composition.CompositionBatchTypes.Animation);
            clip.StartAnimation("RightInset", uncover);
            batch.End();
            batch.Completed += (_, _) => visual.Clip = null;
        }

        // A drawing just made, or a page just shown, has no size until it is laid out.
        if (stretch.ActualWidth > 0)
        {
            StartTheClip();
            return;
        }

        void StartAtFirstSize(object sender, SizeChangedEventArgs sizeChange)
        {
            stretch.SizeChanged -= StartAtFirstSize;
            StartTheClip();
        }

        stretch.SizeChanged += StartAtFirstSize;
    }

    /// <summary>Hides every text under an element from a screen reader, which is given the same words another way.</summary>
    private static void HideTextsFromScreenReader(DependencyObject parent)
    {
        if (parent is TextBlock text)
        {
            AutomationProperties.SetAccessibilityView(text, AccessibilityView.Raw);
        }

        if (parent is Panel panel)
        {
            foreach (UIElement child in panel.Children)
            {
                HideTextsFromScreenReader(child);
            }
        }
        else if (parent is Border { Child: UIElement borderChild })
        {
            HideTextsFromScreenReader(borderChild);
        }
    }

    /// <summary>
    /// The result of Quad9's test made for the settings as they are now, or null: when
    /// none was made yet, while the first one for these settings is running, and when
    /// the last was made for an earlier observation. While these same settings are
    /// asked about again, the answer already held is still returned.
    /// </summary>
    /// <param name="isTestPending">
    /// True when there is no such result and one is coming: Windows reports normal
    /// Internet access, so a test for these settings is running, waits for its ten
    /// seconds, or is made when the window is opened (Quad9TestSchedule). Home then
    /// shows the end of the path as being checked, not as not known. A test that
    /// answers nothing still ends with a result, "no result", so this does not last.
    /// </param>
    private DnsGuardian.Core.Quad9Test.Quad9TestReport? FindQuad9TestReportForWhatIsObserved(out bool isTestPending)
    {
#if DNSGUARDIAN_SCREENSHOT_STATES
        // A developer's local build only (ScreenshotStates.cs): a test result named in
        // the state file is shown as if the test had been made. No lookup is made.
        if (ScreenshotStates.FindQuad9TestResult(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, out isTestPending) is DnsGuardian.Core.Quad9Test.Quad9TestReport simulatedReport)
        {
            quad9TestedAt ??= DateTimeOffset.Now;
            return simulatedReport;
        }

        if (isTestPending)
        {
            return null;
        }
#endif
        DnsGuardian.Core.Quad9Test.Quad9TestReport? report = whatWasObservedAtQuad9Test == whatIsObservedNow ? quad9TestReport : null;
        isTestPending = report is null && doesWindowsReportNormalInternetAccessNow;
        return report;
    }

    /// <summary>True while a test made for the settings as they are now waits for its reply.</summary>
    private bool IsQuad9TestRunningForWhatIsObserved()
    {
#if DNSGUARDIAN_SCREENSHOT_STATES
        // A developer's local build only: the state file can name a test as running.
        ScreenshotStates.FindQuad9TestResult(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, out bool isSimulatedTestRunning);
        if (isSimulatedTestRunning)
        {
            return true;
        }
#endif
        return quad9TestRunning is not null && whatWasObservedAtQuad9Test == whatIsObservedNow;
    }


    /// <summary>
    /// Draws the strip's rows (request 16): for each row its order mark when it has
    /// one, the connection it belongs to, then a stretch and a stop in turn, the DNS
    /// service last. Rows are divided by hairlines. Every part is hidden from a
    /// screen reader: the card's sentences say it all.
    /// </summary>
    /// <param name="strip">What to draw.</param>
    /// <param name="widthTheDrawingNeeds">The narrowest the drawing can be shown without cutting anything, at the Text size in use. It counts the widest token over a stretch.</param>
    /// <param name="stretchesInTheOrderTheyAreRevealed">Each stretch with its place in the order of the reveal after a reading: across the whole drawing, so row 1 goes before row 2.</param>
    private StackPanel CreateLookupPathDrawing(LookupPathStrip strip, out double widthTheDrawingNeeds, out List<(FrameworkElement Stretch, int Position)> stretchesInTheOrderTheyAreRevealed)
    {
        pathImageIconsTaken.Clear();
        readableEyesDrawn = [];
        const double OrderMarkWidth = 28;
        const double StopWidth = 76;
        const double ShortestStretch = 36;
        // Everything grows with Windows' Text size. What holds text, or the text in it
        // is cut: the stops, the order marks, the shortest stretch (it holds a pill)
        // and the plate. And the pictures: at Text size 200% they were smaller than
        // the capital letters of the labels under them (owner, 2026-12-10, on build
        // 0.1.1130.0). The mark at the top of Home and the icons on cards do not.
        double textScale = new global::Windows.UI.ViewManagement.UISettings().TextScaleFactor;
        double stopWidth = StopWidth * textScale;
        double orderMarkWidth = OrderMarkWidth * textScale;
        double shortestStretch = ShortestStretch * textScale;

        // The tokens over the path (PathTokens). The widest over a stretch sets how
        // short a stretch may be: it is the room of its token, with a margin so that
        // no two tokens, with those over the stops beside it, come closer than 8 units.
        // A row's height for tokens is the height of one.
        global::Windows.Foundation.Size sampleNameTokenSize = MeasurePathToken(new PathToken(PathTokenKind.NameAsked, string.Empty));
        double widestStretchToken = strip.Lines.SelectMany(line => line.Stretches)
            .Select(PathTokens.ForStretch)
            .Where(token => token.Kind != PathTokenKind.None)
            .Select(token => MeasurePathToken(token).Width)
            .DefaultIfEmpty(0)
            .Max();

        // The sample name over a row's start and end is wider than a stop at Text size
        // 100%; the stops are made as wide, so that the drawing's narrowest width counts
        // them and every row's columns line up.
        stopWidth = Math.Max(stopWidth, sampleNameTokenSize.Width);
        if (widestStretchToken > 0)
        {
            shortestStretch = Math.Max(shortestStretch, widestStretchToken + (24 * textScale));
        }

        double tokenRowHeight = sampleNameTokenSize.Height + (6 * textScale);
        stretchesInTheOrderTheyAreRevealed = [];

        // The place for the order mark is kept in every row when any row has one, so
        // that the rows line up. A single path has no mark and needs no place.
        bool hasOrderMarks = strip.HasOrderNumbers;
        int mostStopsInARow = strip.Lines.Count == 0 ? 0 : strip.Lines.Max(line => line.Stops.Count);
        widthTheDrawingNeeds = (hasOrderMarks ? orderMarkWidth : 0) + (stopWidth * (mostStopsInARow + 1)) + (shortestStretch * mostStopsInARow);

        StackPanel rows = new() { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAccessibilityView(rows, AccessibilityView.Raw);
        for (int rowIndex = 0; rowIndex < strip.Lines.Count; rowIndex++)
        {
            LookupPathLine line = strip.Lines[rowIndex];
            if (rowIndex > 0)
            {
                rows.Children.Add(CreatePathHairline());
            }

            // The tokens stand in a row above the pictures.
            PathToken startToken = PathTokens.ForStart(line);
            PathToken endToken = PathTokens.ForEnd(line);

            Grid row = new();
            row.RowDefinitions.Add(new RowDefinition { Height = new GridLength(tokenRowHeight) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(hasOrderMarks ? orderMarkWidth : 0) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (line.OrderNumber is int orderNumber)
            {
                Border orderMark = CreatePathOrderMark(orderNumber, textScale);
                Grid.SetRow(orderMark, 1);
                row.Children.Add(orderMark);
            }

            // What the row starts with: the connection it belongs to. A rule for every
            // name has no icon of its own on Details; a filter stands for it here.
            string startGlyph = line.StartCategory is DnsGuardian.Core.Adapters.AdapterCategory category ? GetConnectionKindGlyph(category) : "";
            FrameworkElement start = CreatePathStop(line.StartLabel, CreatePathGlyph(startGlyph, PathIconSize * textScale), stopWidth, textScale, line.StartHoverText);
            Grid.SetColumn(start, 1);
            Grid.SetRow(start, 1);
            row.Children.Add(start);
            AddPathTokenOverColumn(row, startToken, 1);

            for (int index = 0; index < line.Stops.Count; index++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = shortestStretch });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // Only the first stretch of a row can be pressed: it is where someone on the network can read.
                FrameworkElement stretch = CreatePathStretch(line.Stretches[index], textScale, tokenRowHeight, index == 0 ? line : null);
                Grid.SetColumn(stretch, (index * 2) + 2);
                Grid.SetRowSpan(stretch, 2);
                row.Children.Add(stretch);
                stretchesInTheOrderTheyAreRevealed.Add((stretch, stretchesInTheOrderTheyAreRevealed.Count));

                // The last stop is the DNS service, with the mark its lookups earn; the
                // stop before it is the first stop on the network, with a picture for
                // what it is (FindFirstStopGlyph).
                PathStop stop = line.Stops[index];
                bool isTheDnsService = index == line.Stops.Count - 1;
                FrameworkElement sign = isTheDnsService ? CreatePathEndMark(line.EndMark, textScale) : CreatePathGlyph(FindFirstStopGlyph(stop.Place), PathIconSize * textScale);
                // "Asking Quad9…" is a little wider than a stop. It may reach past the
                // stop on both sides, so that it stays on one line: on two it made the
                // row a line higher while it showed, and the cards under it moved down
                // and back (acceptance run on build 0.1.1179.0, point GL).
                double labelReach = stop.Kind == PathStopKind.BeingChecked ? 10 * textScale : 0;
                FrameworkElement stopElement = CreatePathStop(stop.Label, sign, stopWidth, textScale, stop.HoverText, labelReach);
                Grid.SetColumn(stopElement, (index * 2) + 3);
                Grid.SetRow(stopElement, 1);
                row.Children.Add(stopElement);
                if (isTheDnsService)
                {
                    AddPathTokenOverColumn(row, endToken, (index * 2) + 3);
                }
            }

            rows.Children.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// The picture of the first stop on the network, from Windows' own icon font. The
    /// router keeps the box on the network it had (E8CE): the Ethernet glyph would
    /// repeat the row's own start. A DNS server that is not the router is a computer
    /// beside its screen (E977), as in the owner's drawing of 2026-12-13. "This
    /// network", which no drawing shows, is several points joined (F0B9): no one device.
    /// </summary>
    private static string FindFirstStopGlyph(PathStopPlace? place)
    {
        return place switch
        {
            PathStopPlace.DnsServerOnTheNetwork => "\uE977",
            PathStopPlace.ThisNetwork => "\uF0B9",
            _ => "\uE8CE",
        };
    }

    /// <summary>
    /// The height of the line of icons in a row at Text size 100%, which a stretch shares
    /// so that its line meets their middle. Both are multiplied by Text size alike. It
    /// is the size of the mark at the end of a row, the tallest thing in the line
    /// (40, where decision 54 had 36: decision 172).
    /// </summary>
    private const double PathRowHeight = 40;

    /// <summary>The size of an icon that stands by itself in a row, at Text size 100%: half as large again as when it stood in a circle.</summary>
    private const double PathIconSize = 24;

    /// <summary>
    /// A glyph of the strip at a size the caller has already multiplied by Text size.
    /// Windows' own scaling of the glyph is switched off, so the size is the same
    /// whether or not Windows would have scaled it.
    /// </summary>
    private static FontIcon CreatePathGlyph(string glyph, double size)
    {
        return new FontIcon { Glyph = glyph, FontSize = size, IsTextScaleFactorEnabled = false };
    }

    /// <summary>A hairline between two rows of the strip, and above its explainer.</summary>
    private static Border CreatePathHairline()
    {
        // A style, not a brush: a style's color follows the theme (App.xaml).
        return new Border { Style = (Style)Application.Current.Resources["DnsGuardianPathHairlineStyle"] };
    }

    /// <summary>
    /// The order mark of a row: its number in a filled circle. Text in a shape, so it
    /// does not depend on color.
    /// </summary>
    /// <param name="orderNumber">The row's number.</param>
    /// <param name="textScale">Windows' Text size, as a factor: the circle grows with its digit.</param>
    private static Border CreatePathOrderMark(int orderNumber, double textScale)
    {
        double diameter = 20 * textScale;
        return new Border
        {
            Style = (Style)Application.Current.Resources["DnsGuardianPathFilledShapeStyle"],
            Width = diameter,
            Height = diameter,
            CornerRadius = new CornerRadius(diameter / 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,

            // Its middle at the middle of the row's icons, also when it is the taller.
            Margin = new Thickness(0, ((PathRowHeight * textScale) - diameter) / 2, 0, 0),
            Child = new TextBlock
            {
                Text = orderNumber.ToString(CultureInfo.CurrentCulture),
                Style = (Style)Application.Current.Resources["DnsGuardianPathOnFilledShapeTextStyle"],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    /// <summary>A place in a row: a sign that stands by itself, without a circle, and its name under it.</summary>
    /// <param name="label">The name under the sign.</param>
    /// <param name="sign">The picture.</param>
    /// <param name="width">The place's width.</param>
    /// <param name="textScale">Windows' Text size, as a factor.</param>
    /// <param name="hoverText">The text shown when the pointer rests on the picture, or null for none.</param>
    /// <param name="labelReach">How far the name may reach past the place on each side; 0 for a name that wraps inside it.</param>
    private static StackPanel CreatePathStop(string label, FrameworkElement sign, double width, double textScale, string? hoverText, double labelReach = 0)
    {
        Grid signPlace = new() { Height = PathRowHeight * textScale, HorizontalAlignment = HorizontalAlignment.Center };
        sign.VerticalAlignment = VerticalAlignment.Center;
        signPlace.Children.Add(sign);

        // Hover text on the picture (owner, 2026-12-10): facts that Details shows, and
        // none more. Windows' own tooltip, so it follows Text size and the contrast
        // theme. The picture is not a control: it takes no keyboard focus, the card
        // stays one element that opens Details, and the card's description for a
        // screen reader is unchanged. The transparent ground makes the whole picture
        // answer to the pointer, not only its drawn strokes.
        if (!string.IsNullOrEmpty(hoverText))
        {
            signPlace.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            ToolTipService.SetToolTip(signPlace, new ToolTip
            {
                Content = new TextBlock { Text = hoverText, TextWrapping = TextWrapping.Wrap },
            });
        }

        StackPanel stop = new() { Spacing = 4, Width = width };
        stop.Children.Add(signPlace);
        stop.Children.Add(new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(-labelReach, 0, -labelReach, 0),
        });
        return stop;
    }

    /// <summary>
    /// The mark at the end of a row: the app's own DNS lock, earned by how the lookup
    /// arrives, whoever the provider is. The state marks, in the shapes and colors of
    /// the states and, in a contrast theme, in Windows' colors as the state at the top
    /// is. Where the app has judged nothing there is no lock shape: inside a VPN or
    /// behind a rule the DNS square, and when not known a plate with the letters DNS
    /// as a dashed outline.
    /// </summary>
    /// <param name="endMark">The mark the row's last stretch earns.</param>
    /// <param name="textScale">Windows' Text size, as a factor: the plate grows with its letters.</param>
    private FrameworkElement CreatePathEndMark(PathEndMark endMark, double textScale)
    {
        if (endMark == PathEndMark.BeingChecked)
        {
            return CreatePathRing(24 * textScale);
        }

        if (FindPathEndMarkStateIconName(endMark) is string stateIconName)
        {
            // Smaller than the state at the top, which stays the headline.
            Grid lockMark = TakePathIcon(stateIconName, StateMarkImage, PathRowHeight * textScale);
            if (endMark != PathEndMark.Encrypted)
            {
                return lockMark;
            }

            // The halo shows behind the DNS Secured lock only. Its negative margin
            // leaves the lock's own size as the layout's, so the halo takes no room
            // and nothing in the row moves.
            double halo = 64 * textScale;
            double haloOverhang = (halo - lockMark.Width) / 2;
            Microsoft.UI.Xaml.Shapes.Ellipse haloShape = new()
            {
                Width = halo,
                Height = halo,
                Margin = new Thickness(-haloOverhang),
                Style = (Style)Application.Current.Resources["DnsGuardianPathHaloStyle"],
                IsHitTestVisible = false,
            };
            Grid lockWithHalo = new() { Width = lockMark.Width, Height = lockMark.Height };
            lockWithHalo.Children.Add(haloShape);
            lockWithHalo.Children.Add(lockMark);
            return lockWithHalo;
        }

        // Not known: a plate with the letters DNS as a dashed outline.
        double plateWidth = 46 * textScale;
        double plateHeight = 26 * textScale;
        TextBlock letters = new()
        {
            Text = "DNS",
            Style = (Style)Application.Current.Resources["DnsGuardianPathUnknownPlateTextStyle"],
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        Grid plate = new() { Width = plateWidth, Height = plateHeight };
        Microsoft.UI.Xaml.Shapes.Rectangle outline = new()
        {
            Style = (Style)Application.Current.Resources["DnsGuardianPathUnknownPlateOutlineStyle"],
            RadiusX = 5,
            RadiusY = 5,
        };
        Microsoft.UI.Xaml.Media.DoubleCollection dashes = [];
        dashes.Add(3);
        dashes.Add(2);
        outline.StrokeDashArray = dashes;
        plate.Children.Add(outline);
        plate.Children.Add(letters);
        return plate;
    }

    /// <summary>The state icon name of the mark that ends a row, or null where the row ends in no state's mark.</summary>
    private static string? FindPathEndMarkStateIconName(PathEndMark endMark)
    {
        return endMark switch
        {
            PathEndMark.Encrypted => "StateSecured",
            PathEndMark.EncryptedWithFallback => "StatePartlySecured",
            PathEndMark.PlainDns => "StateNotSecured",

            // Where the app cannot see: the DNS square, the same mark as the state DNS
            // via VPN has at the top, so the two are one mark (owner, 2026-12-10).
            PathEndMark.NotSeenInto => "StateViaVpn",
            _ => null,
        };
    }

    /// <summary>
    /// An image icon for the drawing being made, in a holder of its own: the next of the
    /// icons kept from earlier drawings (<see cref="pathImageIcons"/>), or a new one, which
    /// is kept from then on.
    /// </summary>
    /// <param name="stateIconName">The state's icon name, as <see cref="GetStateIconName"/> gives it.</param>
    /// <param name="imageKind"><see cref="StateMarkImage"/> or <see cref="StateLineIconImage"/>.</param>
    /// <param name="size">The icon's width and height, already multiplied by Text size.</param>
    /// <returns>The holder, as large as the icon; it takes the icon from the drawing it was last in.</returns>
    private Grid TakePathIcon(string stateIconName, string imageKind, double size)
    {
        string imageName = stateIconName + imageKind;
        if (!pathImageIcons.TryGetValue(imageName, out List<BitmapIcon>? keptIcons))
        {
            keptIcons = [];
            pathImageIcons[imageName] = keptIcons;
        }

        int alreadyTaken = pathImageIconsTaken.GetValueOrDefault(imageName);
        pathImageIconsTaken[imageName] = alreadyTaken + 1;
        if (alreadyTaken == keptIcons.Count)
        {
            keptIcons.Add(CreateStateIcon(stateIconName, imageKind));
        }

        // An element has one parent, so the icon first leaves the drawing it was last in,
        // which the drawing being made replaces. Windows does not say where that is: for
        // an element in a panel made in code and not on screen, as a drawing replaced
        // before it was drawn is, Parent and VisualTreeHelper.GetParent are null, and
        // adding it elsewhere fails and closes the app. So the holder is kept here.
        BitmapIcon icon = keptIcons[alreadyTaken];
        if (pathImageIconHolders.Remove(icon, out Grid? previousHolder))
        {
            previousHolder.Children.Remove(icon);
        }

        icon.Width = size;
        icon.Height = size;
        Grid holder = new() { Width = size, Height = size };
        holder.Children.Add(icon);
        pathImageIconHolders[icon] = holder;
        return holder;
    }

    /// <summary>The image of a state's mark, with its letters, at the top of Home and at the end of a path's row.</summary>
    private const string StateMarkImage = "Mark";

    /// <summary>The image of a state's line icon, without letters, as on the path's stretches.</summary>
    private const string StateLineIconImage = "LineIcon";

    /// <summary>
    /// One of a state's images (<c>build/New-StateIcons.ps1</c>) as an icon that paints the
    /// image's shape in the state's brush, so its color follows the theme.
    /// </summary>
    /// <param name="stateIconName">The state's icon name, as <see cref="GetStateIconName"/> gives it.</param>
    /// <param name="imageKind"><see cref="StateMarkImage"/> or <see cref="StateLineIconImage"/>.</param>
    private static BitmapIcon CreateStateIcon(string stateIconName, string imageKind)
    {
        return new BitmapIcon
        {
            UriSource = new Uri($"ms-appx:///Assets/{stateIconName}{imageKind}.png"),
            ShowAsMonochrome = true,
            Style = (Style)Application.Current.Resources[$"DnsGuardian{stateIconName}IconStyle"],
        };
    }

    /// <summary>
    /// The explainer at the bottom of the strip: one short sentence to a line, centered.
    /// A number that stands for a row is set in bold, as the row's mark is.
    /// </summary>
    private static TextBlock CreatePathExplainerLine(string sentence, bool hasOrderNumbers)
    {
        TextBlock line = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        if (!hasOrderNumbers)
        {
            line.Text = sentence;
            return line;
        }

        // Only single digits that stand alone, or before "'s", are row numbers
        // ("Windows uses 1's answer if it has one, and may ask 2 at the same time.").
        string[] words = sentence.Split(' ');
        for (int index = 0; index < words.Length; index++)
        {
            string word = words[index];
            string separator = index < words.Length - 1 ? " " : string.Empty;
            bool isRowNumber = word.Length >= 1 && char.IsAsciiDigit(word[0])
                && (word[1..].All(character => character is '.' or ',') || word[1..] == "'s");
            if (isRowNumber)
            {
                line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = word[..1], FontWeight = Microsoft.UI.Text.FontWeights.Bold });
                line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = word[1..] + separator });
            }
            else
            {
                line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = word + separator });
            }
        }

        return line;
    }

    /// <summary>
    /// One stretch of the path: a line with its mark in the middle. Each mark has its
    /// own shape and its line its own style, so that nothing depends on color: a lock
    /// on a solid line, the Partly Secured lock, an eye on a dotted line, a question
    /// mark on a dashed line, and the letters VPN, or the word Rule, in a pill.
    /// </summary>
    /// <param name="mark">What the stretch is.</param>
    /// <param name="textScale">Windows' Text size, as a factor: the mark and the row's height grow with it.</param>
    /// <param name="tokenRowHeight">The height above the line kept for the stretch's token.</param>
    /// <returns>The token over the line, and the line with its mark under it: one element, which the reveal after a reading shows as one.</returns>
    /// <param name="lineWhoseEyeIsAButton">The row, when this is its first stretch: a readable one then draws its eye as the button that opens the panel. Null otherwise.</param>
    private Grid CreatePathStretch(PathStretchMark mark, double textScale, double tokenRowHeight, LookupPathLine? lineWhoseEyeIsAButton = null)
    {
        string lineStyleName = mark switch
        {
            PathStretchMark.Encrypted or PathStretchMark.InsideEncryptingVpn => "DnsGuardianPathSecuredLineStyle",
            PathStretchMark.EncryptedWithFallback => "DnsGuardianPathPartlySecuredLineStyle",
            PathStretchMark.Readable => "DnsGuardianPathNotSecuredLineStyle",
            PathStretchMark.InsideVpn or PathStretchMark.ByRule => "DnsGuardianPathNeutralLineStyle",

            // Being checked shares the grey dashed line of not known; its mark differs.
            _ => "DnsGuardianPathNotKnownLineStyle",
        };
        FrameworkElement markElement = mark switch
        {
            PathStretchMark.Encrypted => CreatePathMarkIcon("Secured", textScale),
            PathStretchMark.EncryptedWithFallback => CreatePathMarkIcon("PartlySecured", textScale),
            PathStretchMark.Readable when lineWhoseEyeIsAButton is not null => CreateReadableStretchEye(CreatePathMarkIcon("NotSecured", textScale), lineWhoseEyeIsAButton),
            PathStretchMark.Readable => CreatePathMarkIcon("NotSecured", textScale),
            PathStretchMark.InsideVpn => CreatePathPill("VPN"),
            PathStretchMark.InsideEncryptingVpn => CreatePathPill("VPN", isEncrypted: true),
            PathStretchMark.ByRule => CreatePathPill("Rule"),
            PathStretchMark.BeingChecked => CreatePathRing(16 * textScale),
            _ => CreatePathMarkIcon("NoInternet", textScale),
        };

        Grid stretch = new() { Height = PathRowHeight * textScale, VerticalAlignment = VerticalAlignment.Top, ColumnSpacing = 4 };
        stretch.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stretch.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        stretch.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bool hasGlow = mark is PathStretchMark.Encrypted or PathStretchMark.InsideEncryptingVpn;
        foreach (int column in (int[])[0, 2])
        {
            if (hasGlow)
            {
                // Under the line, wider and soft: where the lookup is encrypted the path is lit.
                Microsoft.UI.Xaml.Shapes.Line glowHalf = new()
                {
                    X1 = 0,
                    X2 = 1,
                    Stretch = Microsoft.UI.Xaml.Media.Stretch.Fill,
                    VerticalAlignment = VerticalAlignment.Center,
                    Style = (Style)Application.Current.Resources["DnsGuardianPathGlowLineStyle"],
                };
                Grid.SetColumn(glowHalf, column);
                stretch.Children.Add(glowHalf);
            }

            // Stretched to its column: a line from 0 to 1 that fills the width.
            Microsoft.UI.Xaml.Shapes.Line lineHalf = new()
            {
                X1 = 0,
                X2 = 1,
                Stretch = Microsoft.UI.Xaml.Media.Stretch.Fill,
                VerticalAlignment = VerticalAlignment.Center,
                Style = (Style)Application.Current.Resources[lineStyleName],
            };

            // The line's pattern is set here and not in the style: Windows cannot
            // share one pattern between several lines, and only the first would get it.
            double[]? pattern = mark switch
            {
                PathStretchMark.Readable => [1, 1.5],
                PathStretchMark.EncryptedWithFallback => [6, 2],
                PathStretchMark.NotKnown or PathStretchMark.BeingChecked => [3, 3],
                _ => null,
            };
            if (pattern is not null)
            {
                Microsoft.UI.Xaml.Media.DoubleCollection dashes = [];
                foreach (double length in pattern)
                {
                    dashes.Add(length);
                }

                lineHalf.StrokeDashArray = dashes;
            }

            Grid.SetColumn(lineHalf, column);
            stretch.Children.Add(lineHalf);
        }

        markElement.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(markElement, 1);
        stretch.Children.Add(markElement);

        Grid stretchWithToken = new() { VerticalAlignment = VerticalAlignment.Top };
        stretchWithToken.RowDefinitions.Add(new RowDefinition { Height = new GridLength(tokenRowHeight) });
        stretchWithToken.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        PathToken token = PathTokens.ForStretch(mark);
        if (token.Kind != PathTokenKind.None)
        {
            FrameworkElement tokenElement = CreatePathToken(token);
            tokenElement.VerticalAlignment = VerticalAlignment.Top;
            stretchWithToken.Children.Add(tokenElement);
        }

        Grid.SetRow(stretch, 1);
        stretchWithToken.Children.Add(stretch);
        return stretchWithToken;
    }

    /// <summary>Puts a token in the row above the pictures, over one column of the row.</summary>
    private static void AddPathTokenOverColumn(Grid row, PathToken token, int column)
    {
        if (token.Kind == PathTokenKind.None)
        {
            return;
        }

        FrameworkElement tokenElement = CreatePathToken(token);
        tokenElement.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(tokenElement, column);
        row.Children.Add(tokenElement);
    }

    /// <summary>The size a token takes, which sets how narrow the drawing may be and how tall its row of tokens is.</summary>
    private static global::Windows.Foundation.Size MeasurePathToken(PathToken token)
    {
        FrameworkElement tokenElement = CreatePathToken(token);
        tokenElement.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return tokenElement.DesiredSize;
    }

    /// <summary>
    /// A token over the path (option B): what someone on this stretch could read of a
    /// lookup, drawn as caption-size text in an outline. Dots in the outline's color
    /// for a name that cannot be read, the sample name for one that can. What the
    /// token is does not depend on color: the dots or the name, and a solid, dashed
    /// or dotted outline. It grows with Text size, and a screen reader skips it: the
    /// row's spoken sentence already says encrypted or readable.
    /// </summary>
    private static Grid CreatePathToken(PathToken token)
    {
        (string text, string outlineStyleName, string textStyleName, double[]? outlinePattern) = token.Kind switch
        {
            PathTokenKind.NameHidden => (PathTokens.HiddenName, "DnsGuardianPathTokenSecuredOutlineStyle", "DnsGuardianPathTokenSecuredTextStyle", (double[]?)null),
            PathTokenKind.NameHiddenUnlessFallback => (PathTokens.HiddenName, "DnsGuardianPathTokenPartlySecuredOutlineStyle", "DnsGuardianPathTokenPartlySecuredTextStyle", new double[] { 3, 2 }),
            PathTokenKind.NameReadable => (PathTokens.SampleName, "DnsGuardianPathTokenNotSecuredOutlineStyle", "CaptionTextBlockStyle", new double[] { 1, 2 }),
            _ => (PathTokens.SampleName, "DnsGuardianPathTokenPlainOutlineStyle", "CaptionTextBlockStyle", null),
        };

        Microsoft.UI.Xaml.Shapes.Rectangle outline = new()
        {
            Style = (Style)Application.Current.Resources[outlineStyleName],
            RadiusX = 4,
            RadiusY = 4,
        };
        if (outlinePattern is not null)
        {
            // Set here, not in the style: Windows cannot share one pattern between several shapes.
            Microsoft.UI.Xaml.Media.DoubleCollection dashes = [];
            foreach (double length in outlinePattern)
            {
                dashes.Add(length);
            }

            outline.StrokeDashArray = dashes;
        }

        TextBlock words = new()
        {
            Text = text,
            Style = (Style)Application.Current.Resources[textStyleName],
            Margin = new Thickness(6, 1, 6, 2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAccessibilityView(words, AccessibilityView.Raw);

        // The transparent ground lets the whole token answer to the pointer.
        Grid tokenElement = new()
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        tokenElement.Children.Add(outline);
        tokenElement.Children.Add(words);
        if (!string.IsNullOrEmpty(token.HoverText))
        {
            ToolTipService.SetToolTip(tokenElement, new ToolTip
            {
                Content = new TextBlock { Text = token.HoverText, TextWrapping = TextWrapping.Wrap },
            });
        }

        return tokenElement;
    }

    /// <summary>
    /// A turning ring: Quad9's test, which will say what belongs here, is running or
    /// still to be made (owner decision 145). Windows' own progress ring, so it follows
    /// the theme and a contrast theme. It is no element of its own for a screen
    /// reader: the card's description says "being checked" in words.
    /// </summary>
    private static readonly global::Windows.UI.ViewManagement.UISettings WindowsUiSettings = new();

    private static ProgressRing CreatePathRing(double size)
    {
        // With Windows' animation effects off the ring does not turn: it shows a still
        // arc. Windows' own ring turns regardless (seen on build 0.1.1179.0, point GL).
        bool areAnimationEffectsOn = WindowsUiSettings.AnimationsEnabled;
        ProgressRing ring = new()
        {
            IsActive = true,
            IsIndeterminate = areAnimationEffectsOn,
            Value = areAnimationEffectsOn ? 0 : 30,
            Width = size,
            Height = size,
            MinWidth = size,
            MinHeight = size,
        };
        AutomationProperties.SetAccessibilityView(ring, AccessibilityView.Raw);
        return ring;
    }

    /// <summary>The lock, the Partly Secured lock, the eye or the question mark, in the color of its state.</summary>
    private FrameworkElement CreatePathMarkIcon(string stateName, double textScale)
    {
        double size = 16 * textScale;
        if (stateName is "Secured" or "PartlySecured")
        {
            // Images, which take their state's style when they are made (CreateStateIcon).
            return TakePathIcon($"State{stateName}", StateLineIconImage, size);
        }

        IconElement glyph = CreatePathGlyph(stateName == "NotSecured" ? "\uE890" : "\uE897", 14 * textScale);

        // A style, not a brush: a style's color follows the theme (App.xaml).
        glyph.Style = (Style)Application.Current.Resources[$"DnsGuardianState{stateName}IconStyle"];
        glyph.Width = size;
        glyph.Height = size;
        return glyph;
    }

    /// <summary>A few letters in a pill: the mark of a stretch the app cannot see into.</summary>
    /// <param name="letters">The letters.</param>
    /// <param name="isEncrypted">True for a tunnel that always encrypts: the pill is then in the color of an encrypted stretch.</param>
    private static Border CreatePathPill(string letters, bool isEncrypted = false)
    {
        return new Border
        {
            // Styles, not brushes: a style's color follows the theme (App.xaml).
            Style = (Style)Application.Current.Resources[isEncrypted ? "DnsGuardianPathEncryptedPillStyle" : "DnsGuardianPathPillStyle"],
            Child = new TextBlock
            {
                Text = letters,
                Style = (Style)Application.Current.Resources[isEncrypted ? "DnsGuardianPathEncryptedPillTextStyle" : "CaptionTextBlockStyle"],
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            },
        };
    }

    /// <summary>
    /// A connection's name for its card, with its tag beside it when it has one
    /// ("Preferred", "Asked for some names"). The tag moves under the name when the
    /// two do not fit beside each other.
    /// </summary>
    private static FrameworkElement CreateConnectionTitle(HomeEvidenceRow evidenceRow, Style? titleStyle)
    {
        TextBlock nameText = new() { Text = evidenceRow.ConnectionName, TextWrapping = TextWrapping.Wrap };
        if (titleStyle is not null)
        {
            nameText.Style = titleStyle;
        }

        if (evidenceRow.LookupsTag.Length == 0)
        {
            return nameText;
        }

        Controls.WrappingRowPanel titleRow = new();
        titleRow.Children.Add(nameText);
        titleRow.Children.Add(CreateTag(evidenceRow.LookupsTag));
        return titleRow;
    }

    /// <summary>A small outlined tag, as "Recommended" on the DNS options page is drawn.</summary>
    private static Border CreateTag(string tagText)
    {
        return new Border
        {
            // A style, not a brush: a style's color follows the theme (App.xaml).
            Style = (Style)Application.Current.Resources["DnsGuardianTagStyle"],
            Child = new TextBlock { Text = tagText, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] },
        };
    }

    /// <summary>The heading over one of the two groups of connection cards.</summary>
    private static TextBlock CreateConnectionGroupHeading(string headingText)
    {
        TextBlock heading = new()
        {
            Text = headingText,
            Style = (Style)Application.Current.Resources["DnsGuardianCardGroupHeadingStyle"],
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        return heading;
    }

    /// <summary>
    /// The glyph for a kind of connection, the one Windows Settings and the
    /// notification area use for it (Segoe Fluent Icons). It says what the connection
    /// is, not where its lookups go: the card's words name the provider.
    /// </summary>
    private static string GetConnectionKindGlyph(DnsGuardian.Core.Adapters.AdapterCategory category)
    {
        return category switch
        {
            DnsGuardian.Core.Adapters.AdapterCategory.PhysicalEthernet => "\uE839",
            DnsGuardian.Core.Adapters.AdapterCategory.PhysicalWifi => "\uE701",
            DnsGuardian.Core.Adapters.AdapterCategory.VpnOrTunnel or DnsGuardian.Core.Adapters.AdapterCategory.Virtual => "\uE705",
            DnsGuardian.Core.Adapters.AdapterCategory.MobileBroadband => "\uEC3B",
            DnsGuardian.Core.Adapters.AdapterCategory.Bluetooth => "\uE702",
            _ => "\uE968",
        };
    }

    /// <summary>
    /// The small mark of one connection's own state: the eye or the lock in the shape
    /// and color of that state, as the Details cards have had it. The card's words say
    /// the same, so the state is never carried by the mark alone.
    /// </summary>
    /// <remarks>
    /// For a VPN or virtual network the mark is neutral unless Windows holds required
    /// encryption for it: lookups to a tunnel's DNS server may be encrypted by the
    /// tunnel itself, which DNS Guardian cannot see (owner, 2026-12-10).
    /// </remarks>
    private static IconElement CreateConnectionStateMark(HomeEvidenceRow evidenceRow)
    {
        IconElement stateMark;
        if (evidenceRow.IsStateMarkNeutral)
        {
            // The sign for information, in the gray of the state that judges nothing.
            // A style, not a brush: a style's color follows the theme (App.xaml).
            stateMark = new FontIcon
            {
                Style = (Style)Application.Current.Resources["DnsGuardianStateNoInternetIconStyle"],
                Glyph = "\uE946",
                FontSize = 16,
            };
        }
        else
        {
            string stateName = GetLineStyleName(evidenceRow.LineKind);

            // DNS Not Secured, and settings that could not be confirmed, show an eye:
            // lookups can be seen. The other kinds show their lock, without letters at
            // this size.
            stateMark = stateName == "NotSecured"
                ? new FontIcon { Glyph = "\uE890", FontSize = 14 }
                : new BitmapIcon { UriSource = new Uri($"ms-appx:///Assets/State{stateName}LineIcon.png"), ShowAsMonochrome = true };

            // Styles, not brushes: a style's color follows the theme (App.xaml).
            stateMark.Style = (Style)Application.Current.Resources[$"DnsGuardianState{stateName}IconStyle"];
        }

        stateMark.Width = 16;
        stateMark.Height = 16;
        AutomationProperties.SetAccessibilityView(stateMark, AccessibilityView.Raw);
        return stateMark;
    }

    // ---- The window's size while Home is shown (owner, 2026-12-10) -------------------------
    // 640 units wide and as tall as Home's content (DnsGuardian.Core.Windowing.HomeWindowFit).

    /// <summary>
    /// True once the person has resized the window by hand. Their size is then kept until the
    /// app exits: the app never makes it smaller, and makes it larger only where Home needs
    /// more room than it gives (decision 181).
    /// </summary>
    private bool hasPersonResizedTheWindow;

    /// <summary>True while the person drags the window's edge or title bar (WM_ENTERSIZEMOVE to WM_EXITSIZEMOVE).</summary>
    private bool isPersonMovingOrSizingTheWindow;

    /// <summary>The size Home was last fitted to. The window never shrinks below it (owner, 2026-12-22, decision 181).</summary>
    private HomeFittedSize? homeFittedSize;

    /// <summary>True while the app itself is resizing or moving the window, so that the change is not taken for the person's.</summary>
    private bool isTheAppSizingTheWindow;

    /// <summary>Where the app last put the window.</summary>
    private global::Windows.Graphics.PointInt32 windowPositionSetByTheApp;

    /// <summary>
    /// The tray icon the window was placed at, while the window is still there. Fitting
    /// then keeps that corner where it is, so the bottom edge stays and the top moves.
    /// Null once the person has moved the window.
    /// </summary>
    private ScreenRectangle? iconRectangleTheWindowIsPlacedAt;

    private bool isFitOfWindowToHomeQueued;
    private (double ContentHeight, double RoomForIt) lastMeasuresFittedFor;

    private uint GetDpiOfTheWindow()
    {
        return global::Windows.Win32.PInvoke.GetDpiForWindow(new global::Windows.Win32.Foundation.HWND(global::WinRT.Interop.WindowNative.GetWindowHandle(this)));
    }

    /// <summary>Gives the window a size, and where asked a place, and remembers the place as the app's own.</summary>
    private void SizeWindowByTheApp(int width, int height, global::Windows.Graphics.PointInt32? position = null)
    {
        global::Windows.Graphics.SizeInt32 size = new(width, height);
        isTheAppSizingTheWindow = true;
        try
        {
            if (position is global::Windows.Graphics.PointInt32 knownPosition)
            {
                windowPositionSetByTheApp = knownPosition;
                AppWindow.MoveAndResize(new global::Windows.Graphics.RectInt32(knownPosition.X, knownPosition.Y, width, height));
            }
            else
            {
                windowPositionSetByTheApp = AppWindow.Position;
                AppWindow.Resize(size);
            }
        }
        finally
        {
            isTheAppSizingTheWindow = false;
        }

        CheckSoonThatThePageFollowedTheWindow();
    }

    // How long after a resize of the app's own the page is looked at. Windows' window
    // for the content had its new size within a tenth of a second where it followed.
    private static readonly TimeSpan TimeFromAResizeToThePageSizeCheck = TimeSpan.FromMilliseconds(250);

    // The extra resizes made in a row for a page that did not follow. A page that
    // still has another size after these is left as it is, so that a size this check
    // misjudges can never keep the window moving.
    private const int MostExtraResizesForThePageToFollow = 3;

    private DispatcherQueueTimer? pageSizeCheckTimer;
    private int extraResizesMadeForThePageToFollow;
    private global::Windows.Graphics.SizeInt32? windowSizeToPutBackAfterTheExtraResize;

    /// <summary>
    /// After a resize of the window, the app's own or any other: a moment later,
    /// checks that the page has the window's size, and resizes the window once more
    /// where it has not.
    /// </summary>
    /// <remarks>
    /// Why the page can keep an earlier size, and what was seen, is told at
    /// <see cref="DnsGuardian.Core.Windowing.PageSizeCheck"/>. The extra resize is one
    /// pixel wider and, at the next look, back: a resize of one pixel was seen to
    /// bring the page to the window's size every time (developer's guest, build
    /// 0.1.1203.0), as closing and reopening the window did.
    /// </remarks>
    private void CheckSoonThatThePageFollowedTheWindow()
    {
        if (isExiting)
        {
            return;
        }

        if (pageSizeCheckTimer is null)
        {
            pageSizeCheckTimer = DispatcherQueue.CreateTimer();
            pageSizeCheckTimer.Interval = TimeFromAResizeToThePageSizeCheck;
            pageSizeCheckTimer.IsRepeating = false;
            pageSizeCheckTimer.Tick += (_, _) => CheckThatThePageFollowedTheWindow();
        }

        pageSizeCheckTimer.Stop();
        pageSizeCheckTimer.Start();
    }

    private void CheckThatThePageFollowedTheWindow()
    {
        if (isExiting
            || !AppWindow.IsVisible
            || AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Restored }
            || PageScrollViewer.XamlRoot is not XamlRoot xamlRoot)
        {
            windowSizeToPutBackAfterTheExtraResize = null;
            return;
        }

        // The second half of an extra resize: back to the size the window had, unless
        // something else has resized it meanwhile. That resize is looked at in its turn.
        if (windowSizeToPutBackAfterTheExtraResize is global::Windows.Graphics.SizeInt32 sizeToPutBack)
        {
            windowSizeToPutBackAfterTheExtraResize = null;
            if (AppWindow.Size.Width == sizeToPutBack.Width + 1 && AppWindow.Size.Height == sizeToPutBack.Height)
            {
                SizeWindowByTheApp(sizeToPutBack.Width, sizeToPutBack.Height);
            }
            else
            {
                CheckSoonThatThePageFollowedTheWindow();
            }

            return;
        }

        bool hasThePageNotFollowed = DnsGuardian.Core.Windowing.PageSizeCheck.HasThePageNotFollowedTheWindow(
            AppWindow.ClientSize.Width,
            AppWindow.ClientSize.Height,
            xamlRoot.Size.Width,
            xamlRoot.Size.Height,
            xamlRoot.RasterizationScale);
        if (!hasThePageNotFollowed)
        {
            extraResizesMadeForThePageToFollow = 0;
            return;
        }

        if (extraResizesMadeForThePageToFollow >= MostExtraResizesForThePageToFollow)
        {
            return;
        }

        extraResizesMadeForThePageToFollow++;
        windowSizeToPutBackAfterTheExtraResize = AppWindow.Size;
        SizeWindowByTheApp(AppWindow.Size.Width + 1, AppWindow.Size.Height);
    }

    /// <summary>
    /// Called when the window's size or place changed. A place the app did not set
    /// means the window is no longer at the tray corner. A size the app did not set is
    /// fitted again; one the person set is only made larger (<see cref="FitWindowToHome"/>).
    /// </summary>
    private void NoteAChangeOfTheWindowByThePerson(bool didSizeChange, bool didPositionChange)
    {
        // A maximized or minimized window is left alone, and says nothing about the
        // size the person wants when it is restored.
        if (isTheAppSizingTheWindow || AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Restored })
        {
            return;
        }

        if (didPositionChange && (AppWindow.Position.X != windowPositionSetByTheApp.X || AppWindow.Position.Y != windowPositionSetByTheApp.Y))
        {
            iconRectangleTheWindowIsPlacedAt = null;
        }

        // A size the app did not set: Windows resized the window, for a screen with
        // another display scale or for a new smallest size, or the person did. Fitted
        // again; a window the person resized is only made larger, and nothing is
        // resized while they drag it (WatchWindowMessages).
        if (didSizeChange)
        {
            QueueFitOfWindowToHome();
        }
    }

    /// <summary>The largest width of a page's column at Text size 100%, in the units a person sees.</summary>
    private const double LargestPageWidth = 900;

    /// <summary>
    /// Lets the page's column grow with Windows' Text size, as the window does. At a
    /// fixed 900 units a window 1280 wide at Text size 200% had its content in the left
    /// two thirds, and the lines broke as in a narrower window (guest check of build
    /// 0.1.1135.0).
    /// </summary>
    private void SetLargestPageWidth()
    {
        PageColumn.MaxWidth = LargestPageWidth * textScaleSettings.TextScaleFactor;
    }

    /// <summary>
    /// Sets how small a breadcrumb that does not fit may be drawn: as small as makes its
    /// text the size of body text, at the Text size in use.
    /// </summary>
    /// <remarks>
    /// The two sizes are measured, not reckoned. Windows enlarges large text less than
    /// small text, so a page's title is twice the size of body text at Text size 100%
    /// and about one and a half times at 200%. At a fixed half, the page's name was
    /// smaller than the text under it at 200% in the smallest window (acceptance run
    /// on build 0.1.1203.0, point HK).
    /// </remarks>
    private void SetSmallestBreadcrumbScale()
    {
        // Windows' own size for body text, and the breadcrumb's (App.xaml). Should
        // either not be found, the sizes they have today stand in.
        double sizeOfBodyText = Application.Current.Resources.TryGetValue("ControlContentThemeFontSize", out object? bodySize) && bodySize is double foundBodySize ? foundBodySize : 14;
        double sizeOfATitle = Application.Current.Resources.TryGetValue("BreadcrumbBarItemThemeFontSize", out object? titleSize) && titleSize is double foundTitleSize ? foundTitleSize : 28;
        double heightOfBodyText = MeasureHeightOfALine(sizeOfBodyText);
        double heightOfATitle = MeasureHeightOfALine(sizeOfATitle);
        if (heightOfBodyText > 0 && heightOfATitle > heightOfBodyText)
        {
            PageBreadcrumbPlace.SmallestScale = heightOfBodyText / heightOfATitle;
        }
    }

    /// <summary>The height Windows gives a line of text of a font size, at the Text size in use.</summary>
    private static double MeasureHeightOfALine(double fontSize)
    {
        TextBlock line = new() { Text = "X", FontSize = fontSize };
        line.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return line.DesiredSize.Height;
    }

    // Kept in a field so that it is not collected while Windows holds a pointer to it.
    private global::Windows.Win32.UI.Shell.SUBCLASSPROC? windowMessageWatcher;

    /// <summary>
    /// Watches window messages that WinUI does not report.
    /// <para>
    /// WM_SIZING notes when the person resizes the window by hand. Windows sends it only
    /// while a person drags an edge or resizes with the keyboard, never for a size a
    /// program sets, so nothing has to be guessed from the sizes themselves. Guessing
    /// went wrong: after Text size went to 200% the window stopped being fitted for
    /// the rest of the run (guest check of build 0.1.1135.0).
    /// </para>
    /// <para>
    /// WM_ENTERSIZEMOVE and WM_EXITSIZEMOVE frame a drag of the window by the person. The
    /// app resizes nothing in between, since Windows' drag would undo it at the next move
    /// of the pointer, and fits the window to Home once the drag ends.
    /// </para>
    /// <para>
    /// WM_ENDSESSION says that Windows is ending the app: at sign-out, at shutdown, and
    /// when it updates or removes the package. The app then ends by itself, a moment
    /// later (<see cref="WindowsIsEndingTheApp"/>). Without this the close request that follows
    /// sent the window to the notification area like a click on Close, the app kept
    /// running, and Windows ended it by force after half a minute and recorded an
    /// "Application Hang" (<see cref="EndOfSessionMessage"/>).
    /// </para>
    /// Every other message is passed on unchanged, and so is WM_SIZING.
    /// </summary>
    private void WatchWindowMessages()
    {
        windowMessageWatcher = (windowHandle, message, wParam, lParam, _, _) =>
        {
            if (message == global::Windows.Win32.PInvoke.WM_SIZING)
            {
                hasPersonResizedTheWindow = true;
            }
            else if (message == global::Windows.Win32.PInvoke.WM_ENTERSIZEMOVE)
            {
                isPersonMovingOrSizingTheWindow = true;
            }
            else if (message == global::Windows.Win32.PInvoke.WM_EXITSIZEMOVE)
            {
                isPersonMovingOrSizingTheWindow = false;
                QueueFitOfWindowToHome();
            }

            if (!isExiting && !isBeingEndedByWindows && EndOfSessionMessage.MeansWindowsIsEndingTheApp(message, wParam.Value))
            {
                // Windows sends this message from another process and waits for the
                // answer. While it waits, the calls that close a window are refused:
                // ending the app right here was seen to crash it (0x800710DD in combase,
                // 2026-12-12). So the way out is taken a moment later, from the app's
                // own message loop, and this message is answered first.
                isBeingEndedByWindows = true;
                bool isOnlyThisAppBeingEnded = EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(message, wParam.Value, lParam.Value);
                DispatcherQueue.TryEnqueue(() => EndForWindows(isOnlyThisAppBeingEnded));
            }

            return global::Windows.Win32.PInvoke.DefSubclassProc(windowHandle, message, wParam, lParam);
        };
        global::Windows.Win32.PInvoke.SetWindowSubclass(
            new global::Windows.Win32.Foundation.HWND(global::WinRT.Interop.WindowNative.GetWindowHandle(this)),
            windowMessageWatcher,
            WindowMessageWatcherSubclassIdentifier,
            0);
    }

    private const nuint WindowMessageWatcherSubclassIdentifier = 2;

    /// <summary>
    /// Ends the app because Windows said it is ending it. At once, with one exception:
    /// when Windows is ending only this app, as for an update of its package, and a DNS
    /// change has been applied and waits for its check, the app first lets that change
    /// end, for at most <see cref="EndOfSessionMessage.LongestWaitForARunningDnsChange"/>.
    /// </summary>
    /// <remarks>
    /// Without the wait, a change the person had just approved was put back by the helper
    /// the moment the app was gone, and nothing said so (acceptance run on build
    /// 0.1.1155.0, step ac8). The wait changes nothing about the change itself: it is
    /// kept or put back by the same rule as always, and then the app ends. When the time
    /// is over first the app ends as before, the helper puts the change back, and History
    /// says at the next start that it was not kept. At a sign-out or a shutdown the app
    /// does not wait: there Windows would show the person a screen that names the app as
    /// what holds them up. Windows ends the helper with the session too, so such a
    /// change stays in place, unchecked, and the next start records it as DNS Guardian's
    /// own (TakeUpNoteOfChangeTheAppWasEndedDuring).
    /// </remarks>
    /// <param name="isOnlyThisAppBeingEnded">True for an update or removal of the package; false when the session ends.</param>
    private void EndForWindows(bool isOnlyThisAppBeingEnded)
    {
        if (isExiting)
        {
            return;
        }

        if (!isOnlyThisAppBeingEnded || !isDnsChangeAwaitingItsCheck)
        {
            WindowsIsEndingTheApp?.Invoke(this, EventArgs.Empty);
            return;
        }

        isEndingForWindowsAfterTheDnsChange = true;
        endForWindowsTimer = DispatcherQueue.CreateTimer();
        endForWindowsTimer.Interval = EndOfSessionMessage.LongestWaitForARunningDnsChange;
        endForWindowsTimer.IsRepeating = false;
        endForWindowsTimer.Tick += (_, _) => EndForWindowsAfterTheWait();
        endForWindowsTimer.Start();
    }

    /// <summary>Ends the app after the wait in <see cref="EndForWindows"/>: the change has ended, or the time is over.</summary>
    private void EndForWindowsAfterTheWait()
    {
        endForWindowsTimer?.Stop();
        endForWindowsTimer = null;
        if (!isEndingForWindowsAfterTheDnsChange || isExiting)
        {
            return;
        }

        isEndingForWindowsAfterTheDnsChange = false;
        WindowsIsEndingTheApp?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Fits the window to Home once the layout in progress is done. Several requests become one.</summary>
    private void QueueFitOfWindowToHome()
    {
        if (isFitOfWindowToHomeQueued || isExiting)
        {
            return;
        }

        isFitOfWindowToHomeQueued = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            isFitOfWindowToHomeQueued = false;
            FitWindowToHome();
        });
    }

    /// <summary>
    /// Asks for a fit when Home's content has become taller or shorter than the room it
    /// has: a state change, a row added or removed, a card dismissed, Text size changed.
    /// Runs after every layout, so it only compares two numbers.
    /// </summary>
    private void OnLayoutUpdatedFitWindowToHome(object? sender, object eventArguments)
    {
        if (currentPage != AppPage.Home || PageScrollViewer.Content is not FrameworkElement content)
        {
            return;
        }

        (double, double) measures = (content.DesiredSize.Height, PageScrollViewer.ViewportHeight);
        if (measures != lastMeasuresFittedFor)
        {
            lastMeasuresFittedFor = measures;
            QueueFitOfWindowToHome();
        }
    }

    /// <summary>
    /// Makes the window 640 units wide, multiplied by Text size, and as tall as Home's content, within the
    /// smallest height and the work area, and makes that size the smallest the window may be
    /// given (decision 181). Only while Home is shown in a window that is visible and not
    /// maximized. A window the person resized is only made larger, where Home needs more room
    /// than it has. Other pages never resize the window; they scroll inside it.
    /// </summary>
    private void FitWindowToHome()
    {
        if (isExiting
            || currentPage != AppPage.Home
            || !AppWindow.IsVisible
            || AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Restored } overlappedPresenter
            || PageScrollViewer.Content is not FrameworkElement content
            || PageScrollViewer.ViewportHeight <= 0)
        {
            return;
        }

        Microsoft.UI.Windowing.DisplayArea? displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
        if (displayArea is null)
        {
            return;
        }

        double displayScale = GetDpiOfTheWindow() / 96.0;
        int margin = (int)(NotificationAreaCornerMargin * displayScale);
        ScreenRectangle workArea = new(displayArea.WorkArea.X, displayArea.WorkArea.Y, displayArea.WorkArea.Width, displayArea.WorkArea.Height);
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale, textScaleSettings.TextScaleFactor, workArea.Width, workArea.Height);

        // The content's own wish, measured at the width it has, against the room the
        // page gives it now.
        double heightTheContentLacks = content.DesiredSize.Height - PageScrollViewer.ViewportHeight;
        WindowSizeInPixels fitted = HomeWindowFit.Choose(AppWindow.Size.Height, heightTheContentLacks, displayScale, textScaleSettings.TextScaleFactor, smallestSize, workArea.Width, workArea.Height, margin);

        // The smallest size follows Home before the window is resized: Windows keeps every
        // resize at or above the smallest size, so where Home became shorter it is lowered first.
        homeFittedSize = new HomeFittedSize(fitted.Width / displayScale, fitted.Height / displayScale, textScaleSettings.TextScaleFactor);
        ApplySmallestWindowSize(overlappedPresenter, SmallestWindowSize.Choose(displayScale, textScaleSettings.TextScaleFactor, workArea.Width, workArea.Height, homeFittedSize));
        if (isPersonMovingOrSizingTheWindow)
        {
            return;
        }

        WindowSizeInPixels size = hasPersonResizedTheWindow
            ? new WindowSizeInPixels(Math.Max(AppWindow.Size.Width, fitted.Width), Math.Max(AppWindow.Size.Height, fitted.Height))
            : fitted;
        if (size.Width == AppWindow.Size.Width && size.Height == AppWindow.Size.Height)
        {
            return;
        }

        // At the tray corner the corner stays: the bottom edge stays where it is and
        // the top moves.
        if (iconRectangleTheWindowIsPlacedAt is ScreenRectangle iconRectangle)
        {
            ScreenRectangle placement = NotificationAreaWindowPlacement.PlaceAtIconCorner(
                workArea,
                iconCenterX: iconRectangle.Left + (iconRectangle.Width / 2),
                iconCenterY: iconRectangle.Top + (iconRectangle.Height / 2),
                size.Width,
                size.Height,
                margin);
            SizeWindowByTheApp(placement.Width, placement.Height, new global::Windows.Graphics.PointInt32(placement.Left, placement.Top));
            return;
        }

        // Elsewhere the top left corner stays, unless the window would then reach past
        // the work area: it is moved back onto it.
        int left = Math.Max(workArea.Left, Math.Min(AppWindow.Position.X, workArea.Left + workArea.Width - size.Width));
        int top = Math.Max(workArea.Top, Math.Min(AppWindow.Position.Y, workArea.Top + workArea.Height - margin - size.Height));
        SizeWindowByTheApp(size.Width, size.Height, new global::Windows.Graphics.PointInt32(left, top));
    }

    /// <summary>
    /// Tells Windows the smallest size the window may be given, for the display scale,
    /// the Text size, the screen and Home's fitted size as they are now, and makes the
    /// window that large when it is smaller. See <see cref="SmallestWindowSize"/> for the rule.
    /// </summary>
    private void SetSmallestWindowSize()
    {
        if (AppWindow.Presenter is not OverlappedPresenter overlappedPresenter)
        {
            return;
        }

        double displayScale = global::Windows.Win32.PInvoke.GetDpiForWindow(new global::Windows.Win32.Foundation.HWND(global::WinRT.Interop.WindowNative.GetWindowHandle(this))) / 96.0;
        Microsoft.UI.Windowing.DisplayArea? displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(
            displayScale,
            textScaleSettings.TextScaleFactor,
            displayArea?.WorkArea.Width ?? 0,
            displayArea?.WorkArea.Height ?? 0,
            homeFittedSize);
        ApplySmallestWindowSize(overlappedPresenter, smallestSize);

        // Windows applies the smallest size when the window is next resized. A window
        // that is already smaller, because Text size was just raised, is widened now.
        // A maximized or minimized window is left as it is, and so is one being dragged.
        if (overlappedPresenter.State == OverlappedPresenterState.Restored
            && AppWindow.IsVisible
            && !isPersonMovingOrSizingTheWindow
            && (AppWindow.Size.Width < smallestSize.Width || AppWindow.Size.Height < smallestSize.Height))
        {
            // Not the person's resize: remembered as the app's own.
            SizeWindowByTheApp(
                Math.Max(AppWindow.Size.Width, smallestSize.Width),
                Math.Max(AppWindow.Size.Height, smallestSize.Height));
        }
    }

    /// <summary>Tells Windows the smallest size the window may be given, in pixels. It does not resize the window.</summary>
    private static void ApplySmallestWindowSize(OverlappedPresenter overlappedPresenter, WindowSizeInPixels smallestSize)
    {
        // Set only when it differs: this runs on every move of the window and every fit of Home.
        if (overlappedPresenter.PreferredMinimumWidth != smallestSize.Width)
        {
            overlappedPresenter.PreferredMinimumWidth = smallestSize.Width;
        }

        if (overlappedPresenter.PreferredMinimumHeight != smallestSize.Height)
        {
            overlappedPresenter.PreferredMinimumHeight = smallestSize.Height;
        }
    }

    /// <summary>
    /// Ends the title-bar text with an ellipsis before it would reach the window
    /// buttons. The title bar control does not trim its text itself: at the minimum
    /// width "DNS Guardian - DNS Not Secured" ran under the buttons (local build of
    /// 2026-12-08).
    /// </summary>
    private void TrimTitleBarText()
    {
        // Found once and kept: a collapsed text is no longer among the title bar's
        // visible parts, and this runs on every layout pass. A Store build has no
        // subtitle, and an empty one would match some other empty text.
        bool isSubtitleExpected = AppTitleBar.Subtitle.Length > 0;
        if (titleBarTitleTextBlock is null || (isSubtitleExpected && titleBarSubtitleTextBlock is null))
        {
            List<TextBlock> textBlocks = [];
            CollectTextBlocks(AppTitleBar, textBlocks);
            titleBarTitleTextBlock ??= textBlocks.FirstOrDefault(textBlock => textBlock.Text == AppTitleBar.Title);
            if (isSubtitleExpected)
            {
                titleBarSubtitleTextBlock ??= textBlocks.FirstOrDefault(textBlock => textBlock.Text == AppTitleBar.Subtitle);
            }
        }

        TextBlock? titleTextBlock = titleBarTitleTextBlock;
        TextBlock? subtitleTextBlock = titleBarSubtitleTextBlock;
        if (titleTextBlock is null || AppTitleBar.ActualWidth <= 0)
        {
            return;
        }

        // Windows gives the width of its buttons in pixels.
        double displayScale = Content.XamlRoot?.RasterizationScale ?? 1;
        double widthOfWindowButtons = AppWindow.TitleBar.RightInset / displayScale;
        double leftEdgeOfTitle = titleTextBlock.TransformToVisual(AppTitleBar).TransformPoint(default).X;
        const double GapBeforeWindowButtons = 4;
        const double GapBeforeSubtitle = 12;
        double widthForText = AppTitleBar.ActualWidth - widthOfWindowButtons - leftEdgeOfTitle - GapBeforeWindowButtons;

        // The app's name comes first. "Preview" is shown only where both fit whole: at
        // Text size 200% on a page with Back its rectangle reached into Minimize, and
        // the name was cut to "DN..." to make room for it (build 0.1.1107.0, issue 29).
        double widthOfSubtitle = 0;
        if (subtitleTextBlock is not null)
        {
            double widthOfWholeSubtitle = MeasureWholeTitleBarText(subtitleTextBlock) + GapBeforeSubtitle;
            bool isThereRoomForBoth = MeasureWholeTitleBarText(titleTextBlock) + widthOfWholeSubtitle <= widthForText;
            Visibility visibilityWanted = isThereRoomForBoth ? Visibility.Visible : Visibility.Collapsed;
            if (subtitleTextBlock.Visibility != visibilityWanted)
            {
                subtitleTextBlock.Visibility = visibilityWanted;
            }

            widthOfSubtitle = isThereRoomForBoth ? widthOfWholeSubtitle : 0;
        }

        double maxWidthWanted = Math.Max(40, widthForText - widthOfSubtitle);
        if (titleTextBlock.TextTrimming != TextTrimming.CharacterEllipsis)
        {
            titleTextBlock.TextTrimming = TextTrimming.CharacterEllipsis;
        }

        // Set only when it differs: this runs on every layout pass of the title bar.
        if (Math.Abs(titleTextBlock.MaxWidth - maxWidthWanted) > 0.5)
        {
            titleTextBlock.MaxWidth = maxWidthWanted;
        }
    }

    /// <summary>
    /// The width a title-bar text needs to be shown whole, at the Text size in use.
    /// Measured on a copy, because the text itself is held to a largest width.
    /// </summary>
    private double MeasureWholeTitleBarText(TextBlock titleBarText)
    {
        (string, double, double) measuredFor = (titleBarText.Text, titleBarText.FontSize, textScaleSettings.TextScaleFactor);
        if (titleBarTextWidths.TryGetValue(measuredFor, out double knownWidth))
        {
            return knownWidth;
        }

        TextBlock copy = new()
        {
            Text = titleBarText.Text,
            FontSize = titleBarText.FontSize,
            FontFamily = titleBarText.FontFamily,
            FontWeight = titleBarText.FontWeight,
        };
        copy.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = Math.Ceiling(copy.DesiredSize.Width);
        titleBarTextWidths[measuredFor] = width;
        return width;
    }

    /// <summary>
    /// Tells Windows which theme the window's content has, so that minimize, maximize
    /// and close are drawn to be seen on it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Windows draws those three buttons, and picks their color when the app starts.
    /// When Windows went from light to dark while the app ran, the content followed and
    /// the buttons stayed black on the dark bar (issue 21, build 0.1.1086.0). Naming
    /// the theme mended that direction.
    /// </para>
    /// <para>
    /// It did not mend the other: with the theme named Light after Dark, the buttons
    /// stayed white on the light bar, in an active window (issue 28; seen again on
    /// local build 0.1.718.0, where the brightest point of the buttons was 255 on a
    /// bar of 243). So the color of the three symbols is named as well, for a window
    /// that is in front and for one that is not. Their look under the pointer is left
    /// to Windows.
    /// </para>
    /// <para>
    /// In a contrast theme no color is named: the theme's own colors apply.
    /// </para>
    /// </remarks>
    private void MatchWindowButtonsToTheme()
    {
        if (Content is not FrameworkElement windowContent)
        {
            return;
        }

        bool isDark = windowContent.ActualTheme == ElementTheme.Dark;
        AppWindowTitleBar titleBar = AppWindow.TitleBar;
        titleBar.PreferredTheme = isDark
            ? Microsoft.UI.Windowing.TitleBarTheme.Dark
            : Microsoft.UI.Windowing.TitleBarTheme.Light;

        if (contrastThemeSettings.HighContrast)
        {
            titleBar.ButtonForegroundColor = null;
            titleBar.ButtonInactiveForegroundColor = null;
            return;
        }

        // The colors Windows itself uses for these symbols in each mode.
        titleBar.ButtonForegroundColor = isDark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        titleBar.ButtonInactiveForegroundColor = isDark
            ? global::Windows.UI.Color.FromArgb(0xFF, 0x71, 0x71, 0x71)
            : global::Windows.UI.Color.FromArgb(0xFF, 0x9B, 0x9B, 0x9B);
    }

    /// <summary>How often the window buttons' colors are tried before the attempt is given up.</summary>
    private const int MaximumTriesToMatchWindowButtons = 4;

    /// <summary>
    /// Matches the window buttons to the theme a moment later, and never lets a failure
    /// end the app.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why not at once, in the theme-change event: at that moment Windows is redrawing
    /// the title bar itself, on another thread. Setting a button color then was answered
    /// with the error "surface being rendered" (0x88980801), the exception left the
    /// event handler, and Windows ended the app without a message. Read from a crash
    /// dump of build 0.1.1148.0 (issue 33): the failing call was
    /// <c>AppWindowTitleBar.ButtonForegroundColor</c>, made from here inside
    /// <c>ActualThemeChanged</c>.
    /// </para>
    /// <para>
    /// So the colors are set from the window's message queue, after the event has
    /// returned, and tried again a few times when Windows still refuses. If it refuses
    /// every time, the buttons keep the colors they had: a wrong color until the next
    /// theme change, which is far better than an app that is gone.
    /// </para>
    /// <para>
    /// This does not cover the second way the app was seen to end at a theme change
    /// (issue 27): there the same dump analysis shows Windows App SDK's own title-bar
    /// code failing on a thread of its own, with none of DNS Guardian's code involved.
    /// </para>
    /// </remarks>
    private void MatchWindowButtonsToThemeSoon(int triesLeft)
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (isExiting || TryMatchWindowButtonsToTheme() || triesLeft <= 1)
            {
                return;
            }

            DispatcherQueueTimer retryTimer = DispatcherQueue.CreateTimer();
            retryTimer.Interval = TimeSpan.FromMilliseconds(300);
            retryTimer.IsRepeating = false;
            retryTimer.Tick += (timer, _) =>
            {
                timer.Stop();
                MatchWindowButtonsToThemeSoon(triesLeft - 1);
            };
            retryTimer.Start();
        });
    }

    private bool TryMatchWindowButtonsToTheme()
    {
        // Whatever Windows answers, a color of three symbols is not worth the app.
#pragma warning disable CA1031
        try
        {
            MatchWindowButtonsToTheme();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
#pragma warning restore CA1031
    }

    private static void CollectTextBlocks(DependencyObject parent, List<TextBlock> textBlocks)
    {
        int childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int childIndex = 0; childIndex < childCount; childIndex++)
        {
            DependencyObject child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, childIndex);
            if (child is TextBlock textBlock)
            {
                textBlocks.Add(textBlock);
            }

            CollectTextBlocks(child, textBlocks);
        }
    }

    private static string GetLineStyleName(EvidenceLineKind lineKind)
    {
        return lineKind switch
        {
            EvidenceLineKind.EncryptionRequired => "Secured",
            EvidenceLineKind.FallbackAllowed => "PartlySecured",
            EvidenceLineKind.NotReached => "NoInternet",
            _ => "NotSecured",
        };
    }

    /// <summary>
    /// Draws one connection for the Details page: the icon of its kind, its name, who
    /// answers, the mark of its own state, and its facts as rows with the label on the
    /// left, so that a VPN's card and a Wi-Fi or Ethernet card can be compared line by
    /// line. A screen reader gets the whole card as one sentence.
    /// </summary>
    private Border CreateConnectionCard(HomeSummary homeSummary, LookupPathStrip pathStrip, HomeEvidenceRow evidenceRow, DnsGuardian.Core.Quad9Test.LookupTransport testLookupTransport)
    {
        // Styles, not brushes: a style's color follows the theme (App.xaml).
        Style secondaryCaptionStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"];
        Style secondaryTextStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryTextBlockStyle"];

        Grid headerGrid = new() { ColumnSpacing = 8 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        FontIcon kindIcon = new() { Glyph = GetConnectionKindGlyph(evidenceRow.Category), FontSize = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        AutomationProperties.SetAccessibilityView(kindIcon, AccessibilityView.Raw);
        headerGrid.Children.Add(kindIcon);

        // This one sentence is what a screen reader reads for the whole card.
        TextBlock connectionNameText = new()
        {
            Text = evidenceRow.ConnectionName,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetName(connectionNameText, evidenceRow.DescribeSpokenSentence(testLookupTransport));
        // Kept so that the sentence can be said again when the test lookup's result arrives.
        connectionNameText.Tag = evidenceRow;
        FrameworkElement connectionTitle = connectionNameText;
        if (evidenceRow.LookupsTag.Length > 0)
        {
            Controls.WrappingRowPanel titleRow = new();
            titleRow.Children.Add(connectionNameText);
            titleRow.Children.Add(CreateTag(evidenceRow.LookupsTag));
            connectionTitle = titleRow;
        }

        Grid.SetColumn(connectionTitle, 1);
        headerGrid.Children.Add(connectionTitle);

        TextBlock providerLabelText = new()
        {
            Text = evidenceRow.ProviderLabel,
            Style = secondaryTextStyle,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Right,
            MaxWidth = 180,
        };
        AutomationProperties.SetAccessibilityView(providerLabelText, AccessibilityView.Raw);
        Grid.SetColumn(providerLabelText, 2);
        headerGrid.Children.Add(providerLabelText);

        IconElement stateMark = CreateConnectionStateMark(evidenceRow);
        stateMark.VerticalAlignment = VerticalAlignment.Top;
        stateMark.Margin = new Thickness(0, 2, 0, 0);
        Grid.SetColumn(stateMark, 3);
        headerGrid.Children.Add(stateMark);

        StackPanel cardPanel = new() { Spacing = 8 };
        cardPanel.Children.Add(headerGrid);

        Grid factsGrid = new() { ColumnSpacing = 12, RowSpacing = 4 };
        factsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 88 });
        factsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (HomeConnectionFact fact in evidenceRow.DescribeFacts(testLookupTransport))
        {
            int rowIndex = factsGrid.RowDefinitions.Count;
            factsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock labelText = new() { Text = fact.Label, Style = secondaryTextStyle, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAccessibilityView(labelText, AccessibilityView.Raw);
            Grid.SetRow(labelText, rowIndex);
            factsGrid.Children.Add(labelText);

            TextBlock valueText = new() { Text = fact.Value, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

            // The DDR line's words depend on how the last test lookup left this PC, which is
            // known only after the test: the row is kept on the text, to be said again then.
            if (fact.Label == DesignatedResolverDiscoveryDescriber.DetailsLabel)
            {
                valueText.Tag = evidenceRow;
            }

            AutomationProperties.SetAccessibilityView(valueText, AccessibilityView.Raw);
            Grid.SetRow(valueText, rowIndex);
            Grid.SetColumn(valueText, 1);
            factsGrid.Children.Add(valueText);
        }

        cardPanel.Children.Add(factsGrid);
        AddWhatWindowsDoesWithTheServers(cardPanel, homeSummary, pathStrip, evidenceRow);

        if (evidenceRow.NamesAskedFor.Count > 0)
        {
            // The names the rules are for, closed until asked for. They are settings
            // of this PC, shown here and nowhere else.
            string namesHeader = evidenceRow.NamesAskedFor.Count == 1 ? "The name" : $"The {evidenceRow.NamesAskedFor.Count} names";
            Expander namesExpander = new()
            {
                Header = namesHeader,
                Content = new TextBlock
                {
                    Text = string.Join("\n", evidenceRow.NamesAskedFor),
                    Style = secondaryCaptionStyle,
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetName(namesExpander, $"{namesHeader} {evidenceRow.ConnectionName} is asked for");
            cardPanel.Children.Add(namesExpander);
        }

        if (evidenceRow.Note.Length > 0)
        {
            TextBlock noteText = new() { Text = evidenceRow.Note, Style = secondaryCaptionStyle, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            cardPanel.Children.Add(noteText);
        }

        return new Border { Style = (Style)Application.Current.Resources["DnsGuardianCardStyle"], Child = cardPanel };
    }

    /// <summary>
    /// Draws one name-resolution rule for the Details page: its title, its tag when it
    /// has one, and its facts as rows, in the form of a connection's card. A screen
    /// reader gets the whole card as one sentence.
    /// </summary>
    private static Border CreateRuleCard(HomeRuleCard ruleCard)
    {
        // Styles, not brushes: a style's color follows the theme (App.xaml).
        Style secondaryTextStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryTextBlockStyle"];

        TextBlock titleText = new()
        {
            Text = ruleCard.Title,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetName(titleText, $"{ruleCard.SpokenSentence} {string.Join(". ", ruleCard.Facts.Select(fact => $"{fact.Label}: {fact.Value}"))}.");

        Controls.WrappingRowPanel titleRow = new();
        titleRow.Children.Add(titleText);

        Grid factsGrid = new() { ColumnSpacing = 12, RowSpacing = 4 };
        factsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 88 });
        factsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (HomeConnectionFact fact in ruleCard.Facts)
        {
            int rowIndex = factsGrid.RowDefinitions.Count;
            factsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock labelText = new() { Text = fact.Label, Style = secondaryTextStyle, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAccessibilityView(labelText, AccessibilityView.Raw);
            Grid.SetRow(labelText, rowIndex);
            factsGrid.Children.Add(labelText);

            TextBlock valueText = new() { Text = fact.Value, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            AutomationProperties.SetAccessibilityView(valueText, AccessibilityView.Raw);
            Grid.SetRow(valueText, rowIndex);
            Grid.SetColumn(valueText, 1);
            factsGrid.Children.Add(valueText);
        }

        StackPanel cardPanel = new() { Spacing = 8 };
        cardPanel.Children.Add(titleRow);
        cardPanel.Children.Add(factsGrid);
        return new Border { Style = (Style)Application.Current.Resources["DnsGuardianCardStyle"], Child = cardPanel };
    }

    /// <summary>
    /// The two small lines under the path on Home: when DNS was last checked, before Check again,
    /// and the latest change DNS Guardian saw, short, before the link to History. The
    /// longer sentence about that change describes the History card on Details.
    /// </summary>
    private void ShowCheckedAndLastChange()
    {
        if (lastObservationShownAtUtc is null)
        {
            return;
        }

        DateTimeOffset now = DateTimeOffset.Now;
        DnsConfigurationChangeEvent? latestChange = monitoringState.RecentChanges.Count > 0 ? monitoringState.RecentChanges[^1] : null;
        HeaderSmallLine.Text = HomeDescriber.DescribeChecked(lastObservationShownAtUtc.Value, now, CultureInfo.CurrentCulture);

        // The last change is a line of its own under "Checked". A middle dot divides it
        // from the link; the spaces around the dot do not break, so the link stays with
        // the words before it when the line wraps.
        const char spaceThatDoesNotBreak = (char)0x00A0;
        const char middleDot = (char)0x00B7;
        string latestChangeWords = $"{HomeDescriber.DescribeLastChangeOnHome(latestChange, now, CultureInfo.CurrentCulture)}{spaceThatDoesNotBreak}{middleDot}";
        HeaderLastChangeWords.Text = latestChangeWords;

        // The drawn text's last run only keeps room for the link, which stands over
        // it (MainWindow.xaml): the link's own words after a space that does not
        // break, so the link is never alone at the start of a line. A screen reader
        // is given the words alone, by the text that is not drawn. The space before
        // the link is a run of its own, a little wider than a space (MainWindow.xaml).
        HeaderLastChangeGapBeforeTheLink.Text = spaceThatDoesNotBreak.ToString();
        HeaderLastChangeRoomForTheLink.Text = HistoryLink.Content?.ToString() ?? string.Empty;
        HeaderLastChangeLine.Text = latestChangeWords;
        HistoryDetailsCard.Description = HomeDescriber.DescribeLastChange(latestChange, now, CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// When the app's note says a DNS change was waiting for its check, and no change is
    /// running, the app was ended during that check. This says what became of the
    /// change, from what Windows holds now, and removes the note. Nothing is changed and
    /// nothing is asked: the change is not taken up again
    /// (<see cref="DnsChangeAwaitingItsCheck"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not in place (the helper put it back): History gets one row that says the change
    /// was not kept.
    /// </para>
    /// <para>
    /// In place (Windows ended the helper too, as at a sign-out): the note is returned,
    /// and the caller records what this reading finds changed as DNS Guardian's own
    /// change, at the time it was made, without a notification, and offers the previous
    /// settings. Without that the app called its own change one made outside DNS
    /// Guardian while it was not running (acceptance run on build 0.1.1158.0, step af3).
    /// </para>
    /// <para>
    /// Called only where a reading is compared and recorded, which is never while a
    /// change runs, so a note found here is always one left by an earlier run of the app.
    /// </para>
    /// </remarks>
    /// <returns>The note when the change it is about was found in place; otherwise null.</returns>
    private DnsChangeAwaitingItsCheck? TakeUpNoteOfChangeTheAppWasEndedDuring(DnsObservation observation)
    {
        if (appPreferences.ChangeAwaitingItsCheck is not DnsChangeAwaitingItsCheck uncheckedChange)
        {
            return null;
        }

        UncheckedChangeFinding finding = uncheckedChange.Find(observation);
        if (finding == UncheckedChangeFinding.NotYetKnown)
        {
            // No connection to read yet, as at a sign-in before the network is up. The
            // note waits for a reading that has one.
            return null;
        }

        SavePreferences(appPreferences with { ChangeAwaitingItsCheck = null });
        if (finding == UncheckedChangeFinding.InPlace)
        {
            return uncheckedChange;
        }

        if (finding == UncheckedChangeFinding.NotInPlace)
        {
            monitoringState = monitoringState.WithChangeThatWasNotKept(observation, uncheckedChange.TimeForHistory(observation));
            monitoringStateStore.TrySave(monitoringState);
            ShowRecentChanges();
            ShowCheckedAndLastChange();
        }

        return null;
    }

    /// <summary>
    /// Compares what was just observed with what was seen before, records any change of DNS
    /// configuration in the history, and asks for a notification when protection materially
    /// changed. This never changes DNS: a change that is seen is reported, not repaired.
    /// </summary>
    private void WatchForChanges(DnsObservation observation, DnsProtectionEvaluation evaluation, HomeSummary homeSummary)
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

        // A change the app was ended during and that is still in place is DNS Guardian's
        // own: this reading is treated as the one at the end of that change.
        DnsChangeAwaitingItsCheck? changeFoundInPlace = TakeUpNoteOfChangeTheAppWasEndedDuring(observation);
        if (changeFoundInPlace is not null)
        {
            isNextObservationAfterOwnChange = true;
            isAwaitingStateAfterOwnChange = true;
        }

        bool wasChangeMadeByDnsGuardian = isNextObservationAfterOwnChange;
        bool isResultOfUsersOwnChange = isAwaitingStateAfterOwnChange;
        isNextObservationAfterOwnChange = false;
        isAwaitingStateAfterOwnChange = isAwaitingStateAfterOwnChange && evaluation.State == DnsProtectionState.NoInternet;

        DnsMonitoringStep monitoringStep = DnsProtectionWatch.Advance(monitoringState, observation, evaluation, wasChangeMadeByDnsGuardian, isResultOfUsersOwnChange);
        monitoringState = monitoringStep.NewState;

        // When something else changed a connection DNS Guardian had changed, there is
        // no longer anything of DNS Guardian's to restore on it.
        KeptDnsChange? keptChange = KeptDnsChange.AfterChangesWereNoticed(appPreferences.KeptChange, monitoringStep.NewChanges);
        bool isHistoryRedated = false;
        if (changeFoundInPlace is not null)
        {
            // The rows are written now and belong to the moment the change was made.
            // The helper saved the settings from before it, so they can be restored.
            DateTimeOffset appliedAtUtc = changeFoundInPlace.TimeForHistory(observation);
            monitoringState = monitoringState.WithOwnChangesDatedAt(monitoringStep.NewChanges, appliedAtUtc);
            keptChange = KeptDnsChange.AfterChangeFoundInPlace(keptChange, observation, appliedAtUtc);
            isHistoryRedated = monitoringStep.NewChanges.Count > 0;
        }

        if (!ReferenceEquals(keptChange, appPreferences.KeptChange))
        {
            SavePreferences(appPreferences with { KeptChange = keptChange });
        }

        if (monitoringStep.ShouldSave || isHistoryRedated)
        {
            // When the file cannot be written the history still works until the app is
            // closed, which is all that is lost.
            monitoringStateStore.TrySave(monitoringState);
        }

        if (monitoringStep.NewChanges.Count > 0)
        {
            ShowRecentChanges();
        }

        // A result card that speaks of settings something else has since changed is
        // closed: it would go on saying "Quad9 is set on Ethernet" (DnsChangeResultCard).
        if (ChangeResultInfoBar.IsOpen
            && DnsChangeResultCard.IsOutdatedBy(
                monitoringStep.NewChanges,
                observation.ManagementCandidates.Select(connection => connection.Configuration.AdapterId).ToHashSet()))
        {
            ChangeResultInfoBar.IsOpen = false;
            ShowLastChangeOnDetails(null);
            ShowOneHomeCard();
        }

        if (monitoringStep.Notification is not null && appPreferences.ShowNotifications)
        {
            bool isWarning = monitoringStep.Notification.Kind != ProtectionNotificationKind.ProtectionImproved;
            NotificationRequested?.Invoke(this, new UserNotification(monitoringStep.Notification.Title, monitoringStep.Notification.Message, isWarning, GetStateIconName(evaluation.State)));
        }

        // What a VPN or virtual network does to lookups is said by notifications of
        // its own: when one starts to be asked first, when one starts to be asked for
        // some names, and once when one with its own DNS is seen for the first time.
        // These only inform: nothing is changed or put back because a VPN connected.
        IReadOnlyList<ProtectionNotification> vpnNotifications = vpnNotificationTracker.Advance(
            monitoringStep.NewChanges,
            homeSummary,
            observation,
            evaluation,
            isStateAlreadyAnnounced: monitoringStep.Notification is not null);
        ReadAgainWhenAHeldNotificationIsDue();
        if (appPreferences.ShowNotifications)
        {
            foreach (ProtectionNotification vpnNotification in vpnNotifications)
            {
                // A warning only when a VPN is no longer asked first and the person's
                // own connections, which come first again, are not secured.
                bool isWarning = vpnNotification.Kind is ProtectionNotificationKind.VpnNoLongerAskedFirst or ProtectionNotificationKind.RuleForEveryNameGone
                    && evaluation.State is DnsProtectionState.DnsNotSecured or DnsProtectionState.DnsPartlySecured;
                NotificationRequested?.Invoke(this, new UserNotification(vpnNotification.Title, vpnNotification.Message, isWarning, GetStateIconName(evaluation.StateAtTheTop)));
            }
        }
    }

    /// <summary>
    /// When a notification about who is asked first was held back so as not to repeat,
    /// reads Windows again once the time it was held for is over. That is a fresh read
    /// and nothing else: what is true by then is compared and said, or nothing is.
    /// </summary>
    private void ReadAgainWhenAHeldNotificationIsDue()
    {
        heldNotificationTimer?.Stop();
        if (vpnNotificationTracker.HeldBackUntilUtc is not DateTimeOffset heldBackUntilUtc)
        {
            return;
        }

        TimeSpan wait = heldBackUntilUtc - TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(1);
        heldNotificationTimer ??= DispatcherQueue.CreateTimer();
        heldNotificationTimer.IsRepeating = false;
        heldNotificationTimer.Interval = wait > TimeSpan.FromSeconds(1) ? wait : TimeSpan.FromSeconds(1);
        heldNotificationTimer.Tick -= OnHeldNotificationDue;
        heldNotificationTimer.Tick += OnHeldNotificationDue;
        heldNotificationTimer.Start();
    }

    private void OnHeldNotificationDue(DispatcherQueueTimer sender, object eventArguments)
    {
        sender.Stop();
        if (!isExiting)
        {
            observationMonitor.ObserveAfterSettling(ObservationTrigger.HeldNotificationDue);
        }
    }

    /// <summary>
    /// Fills the History page: a heading per day and one row per change, newest first.
    /// Only how the stored history is shown; nothing is stored differently.
    /// </summary>
    private void ShowRecentChanges()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        string? dayOfRowsAbove = null;

        RecentChangesPanel.Children.Clear();
        foreach (DnsConfigurationChangeEvent change in monitoringState.RecentChanges.Reverse().Take(MaximumChangesShown))
        {
            string day = HomeDescriber.DescribeDayHeading(change.ObservedAtUtc, now, CultureInfo.CurrentCulture);
            if (day != dayOfRowsAbove)
            {
                TextBlock dayHeading = new()
                {
                    Text = day,
                    Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                    Margin = new Thickness(2, dayOfRowsAbove is null ? 0 : 8, 0, 0),
                };
                AutomationProperties.SetHeadingLevel(dayHeading, AutomationHeadingLevel.Level2);
                RecentChangesPanel.Children.Add(dayHeading);
                dayOfRowsAbove = day;
            }

            string time = change.ObservedAtUtc.ToOffset(now.Offset).ToString("t", CultureInfo.CurrentCulture);
            RecentChangesPanel.Children.Add(CreateChangeRow(
                DnsConfigurationChangeDescriber.DescribeForList(change, DnsProvider.BuiltIn, isOrganizationLikely),
                day,
                time));
        }

        if (RecentChangesPanel.Children.Count == 0)
        {
            RecentChangesPanel.Children.Add(new TextBlock { Text = "No changes of DNS settings have been seen yet.", TextWrapping = TextWrapping.Wrap });
        }
    }

    /// <summary>
    /// Draws one change: an icon for the setting it led to, who answered before and
    /// after, the connection and what is known of who made the change, and the time.
    /// The row opens to show the addresses and settings. A screen reader reads the
    /// whole of it as one sentence, whether the row is open or not.
    /// </summary>
    private static Expander CreateChangeRow(DnsChangeListRow row, string day, string time)
    {
        // Styles, not brushes: a style's color follows the theme (App.xaml).
        Style secondaryCaptionStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"];
        Style secondaryTextStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryTextBlockStyle"];

        string stateName = row.LevelAfter switch
        {
            RecordedEncryptionLevel.EncryptionRequired => "Secured",
            RecordedEncryptionLevel.FallbackAllowed => "PartlySecured",
            _ => "NotSecured",
        };

        // The eye says that lookups can be seen; the two locks are the line icons. A
        // VPN or virtual network without required encryption gets the sign for
        // information, in the gray that judges nothing, as its card on Home has.
        IconElement resultIcon = row.IsMarkNeutral ? new FontIcon { Glyph = "\uE946", FontSize = 18 }
            : stateName == "NotSecured" ? new FontIcon { Glyph = "\uE890", FontSize = 18 }
            : new BitmapIcon { UriSource = new Uri($"ms-appx:///Assets/State{stateName}LineIcon.png"), ShowAsMonochrome = true };
        resultIcon.Style = (Style)Application.Current.Resources[row.IsMarkNeutral ? "DnsGuardianStateNoInternetIconStyle" : $"DnsGuardianState{stateName}IconStyle"];
        resultIcon.Width = 22;
        resultIcon.Height = 22;
        resultIcon.VerticalAlignment = VerticalAlignment.Center;

        TextBlock whoAnswersText = new() { TextWrapping = TextWrapping.Wrap };
        if (row.Headline is null)
        {
            whoAnswersText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $"{row.AnsweredBefore} \u2192 " });
            whoAnswersText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = row.AnswersAfter, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        }
        else
        {
            // A change DNS Guardian made and put back: nothing went from one to another.
            whoAnswersText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = row.Headline, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        }

        TextBlock connectionAndOriginText = new()
        {
            Text = row.ConnectionAndOrigin,
            Style = secondaryCaptionStyle,
            TextWrapping = TextWrapping.Wrap,
        };

        TextBlock timeText = new()
        {
            Text = time,
            Style = secondaryCaptionStyle,
            VerticalAlignment = VerticalAlignment.Center,
        };

        // The time shares the first line, so that the second has the row's full width.
        Grid headerGrid = new() { ColumnSpacing = 12, RowSpacing = 2, Padding = new Thickness(0, 8, 0, 8) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRowSpan(resultIcon, 2);
        Grid.SetColumn(whoAnswersText, 1);
        Grid.SetColumn(timeText, 2);
        Grid.SetRow(connectionAndOriginText, 1);
        Grid.SetColumn(connectionAndOriginText, 1);
        Grid.SetColumnSpan(connectionAndOriginText, 2);
        headerGrid.Children.Add(resultIcon);
        headerGrid.Children.Add(whoAnswersText);
        headerGrid.Children.Add(timeText);
        headerGrid.Children.Add(connectionAndOriginText);

        Grid detailGrid = new() { ColumnSpacing = 12, RowSpacing = 8 };
        detailGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 40 });
        detailGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int detailRow = 0;
        if (row.Rules.Count > 0)
        {
            // Name-resolution rules that appeared or are gone: each with all of its
            // names and its DNS servers, in place of "From" and "To" (owner,
            // 2026-12-11). A rule can have very many names, so the row's own name does
            // not repeat them and these lines stay readable one by one.
            foreach (RuleInChangeListRow rule in row.Rules)
            {
                AddChangeDetail(
                    detailGrid,
                    detailRow++,
                    rule.Label,
                    string.Empty,
                    (DnsServersOfOneKind[])[new DnsServersOfOneKind("Names", rule.Names), new DnsServersOfOneKind("DNS servers", rule.DnsServers)],
                    rule.WhereItIsSet,
                    dnsOverHttpsAddresses: null,
                    secondaryCaptionStyle,
                    secondaryTextStyle,
                    isSaidByTheRowsOwnName: false);
            }
        }
        else
        {
            if (row.AddressesBefore is not null)
            {
                AddChangeDetail(detailGrid, detailRow++, "From", row.AddressesBefore, row.ServersBefore, row.SettingsBefore ?? string.Empty, row.DnsOverHttpsAddressesBefore, secondaryCaptionStyle, secondaryTextStyle);
            }

            AddChangeDetail(detailGrid, detailRow++, "To", row.AddressesAfter, row.ServersAfter, row.SettingsAfter, row.DnsOverHttpsAddressesAfter, secondaryCaptionStyle, secondaryTextStyle);
        }

        // For a change that was not kept because the app was ended before its check:
        // what happened, which the row's two lines alone do not say. A screen reader
        // has it in the row's own name, like every other line of an opened row.
        if (row.WhatHappened is not null)
        {
            detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock whatHappenedLabel = new() { Text = "What happened", Style = secondaryTextStyle, TextWrapping = TextWrapping.Wrap };
            TextBlock whatHappenedValue = new() { Text = row.WhatHappened, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Grid.SetRow(whatHappenedLabel, detailRow);
            Grid.SetRow(whatHappenedValue, detailRow);
            Grid.SetColumn(whatHappenedValue, 1);
            AutomationProperties.SetAccessibilityView(whatHappenedLabel, AccessibilityView.Raw);
            AutomationProperties.SetAccessibilityView(whatHappenedValue, AccessibilityView.Raw);
            detailGrid.Children.Add(whatHappenedLabel);
            detailGrid.Children.Add(whatHappenedValue);
            detailRow++;
        }

        // For a change DNS Guardian did not make: that the program is not known, said
        // plainly beside what is known of how the change came about (request 14).
        if (row.WhichProgram is not null)
        {
            detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock whichProgramLabel = new() { Text = "Which program", Style = secondaryTextStyle, TextWrapping = TextWrapping.Wrap };
            TextBlock whichProgramValue = new() { Text = row.WhichProgram, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Grid.SetRow(whichProgramLabel, detailRow);
            Grid.SetRow(whichProgramValue, detailRow);
            Grid.SetColumn(whichProgramValue, 1);

            // In a row about rules a screen reader reads the lines one by one, so it
            // reads these two as well. Build 0.1.1147.0 hid them there too, and
            // Narrator went from "Set on this PC" straight to the next row.
            if (row.Rules.Count == 0)
            {
                AutomationProperties.SetAccessibilityView(whichProgramLabel, AccessibilityView.Raw);
                AutomationProperties.SetAccessibilityView(whichProgramValue, AccessibilityView.Raw);
            }

            detailGrid.Children.Add(whichProgramLabel);
            detailGrid.Children.Add(whichProgramValue);
        }

        Expander changeExpander = new()
        {
            Header = headerGrid,
            Content = detailGrid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };

        // One sentence with everything, in place of the parts.
        AutomationProperties.SetName(changeExpander, $"{day} {time}. {row.SpokenSentence}");
        foreach (UIElement part in (UIElement[])[resultIcon, whoAnswersText, connectionAndOriginText, timeText])
        {
            AutomationProperties.SetAccessibilityView(part, AccessibilityView.Raw);
        }

        return changeExpander;
    }

    private static void AddChangeDetail(Grid detailGrid, int rowIndex, string label, string addresses, IReadOnlyList<DnsServersOfOneKind> serversByKind, string settings, string? dnsOverHttpsAddresses, Style secondaryCaptionStyle, Style secondaryTextStyle, bool isSaidByTheRowsOwnName = true)
    {
        detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        TextBlock labelText = new() { Text = label, Style = secondaryTextStyle };
        Grid.SetRow(labelText, rowIndex);

        StackPanel valuePanel = new() { Spacing = 2 };
        if (serversByKind.Count == 0)
        {
            valuePanel.Children.Add(new TextBlock { Text = addresses, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        }

        // A connection's servers by kind, as Windows Settings lists them: the kind as
        // a small label, its addresses under it.
        foreach (DnsServersOfOneKind servers in serversByKind)
        {
            valuePanel.Children.Add(new TextBlock { Text = servers.Label, Style = secondaryCaptionStyle, TextWrapping = TextWrapping.Wrap });
            valuePanel.Children.Add(new TextBlock { Text = servers.Text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        }

        valuePanel.Children.Add(new TextBlock { Text = settings, Style = secondaryCaptionStyle, TextWrapping = TextWrapping.Wrap });

        // The DNS over HTTPS address of this entry: the evidence when something set an
        // encrypted server nobody recognizes.
        if (dnsOverHttpsAddresses is not null)
        {
            valuePanel.Children.Add(new TextBlock { Text = dnsOverHttpsAddresses, Style = secondaryCaptionStyle, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        }
        Grid.SetRow(valuePanel, rowIndex);
        Grid.SetColumn(valuePanel, 1);

        // The row's own name already says all of this to a screen reader, except for
        // a row about rules, whose lines are then read one by one.
        if (isSaidByTheRowsOwnName)
        {
            AutomationProperties.SetAccessibilityView(labelText, AccessibilityView.Raw);
            foreach (UIElement valueText in valuePanel.Children)
            {
                AutomationProperties.SetAccessibilityView(valueText, AccessibilityView.Raw);
            }
        }

        detailGrid.Children.Add(labelText);
        detailGrid.Children.Add(valuePanel);
    }

    private void OnClearChangeHistoryClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // Only the list of past changes is removed. What was last seen is kept, so that the
        // next change is still noticed.
        monitoringState = monitoringState with { RecentChanges = [] };
        monitoringStateStore.TrySave(monitoringState);
        ShowRecentChanges();
        ShowWhichChangesAreOffered();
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

        SavePreferences(appPreferences with { ShowNotifications = ShowNotificationsSwitch.IsOn });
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

    private void SavePreferences(AppPreferences newPreferences)
    {
        appPreferences = newPreferences;
        if (!appPreferencesStore.TrySave(newPreferences))
        {
            PreferencesProblemInfoBar.IsOpen = true;
        }
    }

    /// <summary>
    /// Called when the user chose Exit. Returns true when the app may end now. Exiting
    /// changes nothing in Windows and asks nothing: the settings applied through DNS
    /// Guardian are Windows settings and stay.
    /// </summary>
    /// <remarks>
    /// The one time the app does not end at once is while a DNS change is running: the
    /// change is watched from this process, and ends within about half a minute. The
    /// window is then brought forward, where Home says where the change stands.
    /// </remarks>
    public bool MayExitNow()
    {
        if (!isDnsChangeRunning)
        {
            return true;
        }

        ShowAndBringToFront();
        AnnounceToScreenReader(ChangeProgressTitleText, "A DNS change is still running. Exit when it has finished.", "DnsGuardianDnsChange");
        return false;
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
            Style captionStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"];
            profilePanel.Children.Add(new TextBlock
            {
                Text = $"DNS servers: {string.Join(", ", profile.AllResolvers)}.",
                Style = captionStyle,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
            profilePanel.Children.Add(new TextBlock
            {
                Text = $"DNS over HTTPS address: {profile.DnsOverHttpsTemplate}. Encryption required.",
                Style = captionStyle,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });

            ProvidersPanel.Children.Add(profilePanel);
        }
    }

    /// <summary>
    /// Fills the two sections of Details that are written from what was observed. What
    /// else the explanation holds (who answers, the reasons, the observed facts) is
    /// already on Details and on Technical details, and is not repeated.
    /// </summary>
    private void ShowExplanation(DnsExplanation explanation)
    {
        ExplanationMeaningText.Text = explanation.WhatThisMeans;
        ExplanationSuggestionsText.Text = string.Join(Environment.NewLine + Environment.NewLine, explanation.WhatYouCanDo);
    }

    /// <summary>
    /// Fills the About block on Settings: the installed version and the publisher, both
    /// in the package's own words, and the four documents. A document with an address
    /// is a link, which Windows opens in the default browser when the user selects it;
    /// nothing is contacted otherwise.
    /// </summary>
    private void ShowAbout()
    {
        try
        {
            // The version first: it is what a person is asked for when they report a
            // problem, and it could only be read on Technical details or in Windows'
            // list of installed apps before (owner's request, 2026-12-13).
            PackageVersion packageVersion = Package.Current.Id.Version;
            InstalledVersionText.Text = DnsGuardian.Core.About.InstalledVersion.Describe(packageVersion.Major, packageVersion.Minor, packageVersion.Build, packageVersion.Revision);

            string publisherName = global::Windows.ApplicationModel.Package.Current.PublisherDisplayName;
            PublisherText.Text = $"Published by {publisherName}.";
        }
        catch (InvalidOperationException)
        {
            // Not running from an installed package: there is no version and no
            // publisher to name.
            InstalledVersionText.Visibility = Visibility.Collapsed;
            PublisherText.Visibility = Visibility.Collapsed;
        }

        PublishedAddressesText.Inlines.Clear();

        // While no document is published, one sentence says so for all four, which
        // keeps the block to two lines.
        IReadOnlyList<DnsGuardian.Core.About.PublishedAddress> documents = DnsGuardian.Core.About.PublishedAddresses.All;
        if (DnsGuardian.Core.About.PublishedAddresses.FindNotPublished(documents).Count == documents.Count)
        {
            PublishedAddressesText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = DnsGuardian.Core.About.PublishedAddresses.NoneIsPublishedSentence });
            return;
        }

        foreach (DnsGuardian.Core.About.PublishedAddress publishedAddress in DnsGuardian.Core.About.PublishedAddresses.All)
        {
            if (PublishedAddressesText.Inlines.Count > 0)
            {
                PublishedAddressesText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " · " });
            }

            Uri? link = DnsGuardian.Core.About.PublishedAddresses.FindLink(publishedAddress);
            if (link is null)
            {
                PublishedAddressesText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $"{publishedAddress.Name} (not published yet)" });
            }
            else
            {
                Microsoft.UI.Xaml.Documents.Hyperlink hyperlink = new() { NavigateUri = link };
                hyperlink.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = publishedAddress.Name });
                PublishedAddressesText.Inlines.Add(hyperlink);
            }
        }
    }

    private static string DescribeBuild()
    {
        string processDescription = Environment.IsPrivilegedProcess
            ? "WARNING: this app is running elevated, which it never should in normal use"
            : "running without administrator rights";
#if DNSGUARDIAN_SCREENSHOT_STATES
        processDescription += ". WARNING: this is a developer's build that can show states the PC is not in, for screenshots. Do not use it";
#endif

        try
        {
            PackageVersion packageVersion = Package.Current.Id.Version;
            string installedVersion = DnsGuardian.Core.About.InstalledVersion.Describe(packageVersion.Major, packageVersion.Minor, packageVersion.Build, packageVersion.Revision);
            return $"{installedVersion}, installed package {Package.Current.Id.FullName}, {processDescription}.";
        }
        catch (InvalidOperationException)
        {
            // Thrown when the app runs without package identity (for example straight from the build folder).
            return $"Not running from an installed package, {processDescription}.";
        }
    }

    /// <summary>
    /// Names the components from others that this process runs on, each with the
    /// version loaded now, for the Build card on About (owner's request,
    /// 2026-12-13; the card came from Technical details with decision 156). Read from the components themselves; nothing is contacted and
    /// nothing is typed here, so the line cannot name a version that is not in use.
    /// </summary>
    /// <remarks>
    /// The Windows App SDK's runtime travels inside the app's own package, so the version in
    /// use is the one the app was built with. It is read from the runtime files the app
    /// loaded, because the framework-package query the SDK offers has no answer for a
    /// runtime that is not a separate package.
    /// </remarks>
    private static string DescribeComponentsInUse()
    {
        // ".NET 11.0.0" as the runtime describes itself; the name is ours, once.
        const string dotNetName = ".NET";
        string dotNetDescription = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
        string dotNetVersion = dotNetDescription.StartsWith(dotNetName, StringComparison.Ordinal)
            ? dotNetDescription[dotNetName.Length..]
            : dotNetDescription;

        string? windowsAppSdkVersion;
        try
        {
            // The product version of the Windows App SDK runtime the process loaded, "2.7"
            // for Windows App SDK 2.7.x. It names no patch level, and none is guessed.
            string runtimeFilePath = Path.Combine(AppContext.BaseDirectory, "Microsoft.WindowsAppRuntime.dll");
            windowsAppSdkVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(runtimeFilePath).ProductVersion;
        }
        catch (Exception exception) when (exception is FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            // The runtime did not say. The line then says so; no version is guessed.
            windowsAppSdkVersion = null;
        }

        // The toolkit's version as its own assembly states it.
        System.Reflection.Assembly toolkitAssembly = typeof(CommunityToolkit.WinUI.Controls.SettingsCard).Assembly;
        string? toolkitVersion = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(toolkitAssembly)?.InformationalVersion
            ?? toolkitAssembly.GetName().Version?.ToString();

        return DnsGuardian.Core.About.ComponentsInUse.Describe(
            (DnsGuardian.Core.About.ComponentInUse[])
            [
                new(dotNetName, dotNetVersion),
                new("Windows App SDK", windowsAppSdkVersion),
                new("Windows Community Toolkit", toolkitVersion),
            ]);
    }

    private async void OnUseQuad9Clicked(object sender, RoutedEventArgs routedEventArguments)
    {
        await ApplyProfileChosenByUserAsync(DnsProfile.Quad9Secure);
    }

    /// <summary>
    /// <c>Turn off</c> in the row Malware blocking of the Quad9 card: applies the profile
    /// Quad9 without malware blocking, after the confirmation below.
    /// </summary>
    private async void OnUseQuad9WithoutMalwareBlockingClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // This gives up a protection, so it is confirmed before Windows shows its own
        // prompt. The dialog guards against choosing it by accident; it is not a security
        // boundary, because the helper applies this built-in profile without it.
        ContentDialog confirmationDialog = new()
        {
            XamlRoot = Content.XamlRoot,
            Title = "Use Quad9 without malware blocking?",
            Content = CreateQuestionWords("Your lookups are still set to be encrypted, but Quad9 no longer blocks websites known to spread malware or steal passwords. Choose this only when Quad9 blocks a website you are sure is safe."),
            PrimaryButtonText = "Use without blocking",
            PrimaryButtonStyle = (Style)Application.Current.Resources["DnsGuardianQuestionShieldButtonStyle"],
            CloseButtonText = "Cancel",
        };

        try
        {
            if (await ShowWithCancelFocusedAsync(confirmationDialog) != ContentDialogResult.Primary)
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

        DnsChangeResult? changeResult = await RunDnsChangeAsync(
            () => dnsChangeCoordinator.ApplyProfileAsync(profile, ReportChangeAppliedAndWatched),
            DnsChangeKind.SetProvider,
            profileBeingApplied: profile);
        if (changeResult?.Outcome is not (DnsChangeOutcome.Completed or DnsChangeOutcome.NoChangeNeeded))
        {
            return false;
        }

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
        DnsObservation currentObservation = observationMonitor.ObserveNow(ObservationTrigger.OwnDnsChange);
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
            Content = CreateQuestionWords(warning),
            PrimaryButtonText = "Change anyway",
            PrimaryButtonStyle = (Style)Application.Current.Resources["DnsGuardianQuestionShieldButtonStyle"],
            CloseButtonText = "Cancel",
        };

        try
        {
            return await ShowWithCancelFocusedAsync(warningDialog) == ContentDialogResult.Primary;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another dialog is already open in this window. Nothing is changed.
            return false;
        }
    }

    private async void OnRestorePreviousSettingsClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        await RunDnsChangeAsync(() => dnsChangeCoordinator.RestorePreviousSettingsAsync(), DnsChangeKind.RestorePreviousSettings);
    }

    private async void OnUseAutomaticDnsClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // This lowers protection, so it is confirmed before Windows shows its own prompt.
        if (await ShowWithCancelFocusedAsync(CreateUseAutomaticDnsDialog()) != ContentDialogResult.Primary)
        {
            return;
        }

        await RunDnsChangeAsync(() => dnsChangeCoordinator.UseAutomaticDnsAsync(ReportChangeAppliedAndWatched), DnsChangeKind.UseAutomaticDns);
    }

    /// <summary>
    /// The words of one of the app's questions: a text that wraps and can be selected,
    /// in an area that scrolls where the question is taller than the window lets it be.
    /// </summary>
    /// <remarks>
    /// Without the scrolling area the question "Use Quad9 without malware blocking?"
    /// lost its last word, "safe.", at Text size 200% in the smallest window, and
    /// nothing brought it into view (acceptance run on build 0.1.1202.0, draft 46).
    /// The area is a Tab stop while there is something to scroll, and only then, so
    /// that the arrow keys, Page Down and End bring the rest into view: with the
    /// wheel alone a person using the keyboard could not read the end (acceptance
    /// run on build 0.1.1206.0, draft 49). Where the words fit, Tab goes between
    /// the buttons as before.
    /// </remarks>
    private static ScrollViewer CreateQuestionWords(string words)
    {
        ScrollViewer area = new()
        {
            Content = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Text = words },
            IsTabStop = false,
            UseSystemFocusVisuals = true,
        };
        AutomationProperties.SetName(area, "Message");
        area.LayoutUpdated += (_, _) =>
        {
            bool isThereMoreToScrollTo = area.ScrollableHeight > 0;
            if (area.IsTabStop != isThereMoreToScrollTo)
            {
                area.IsTabStop = isThereMoreToScrollTo;
            }
        };
        return area;
    }

    /// <summary>
    /// Shows one of the app's questions with Cancel as the default button, so that it
    /// has the keyboard focus and a stray Enter changes nothing, and with no button filled.
    /// </summary>
    /// <remarks>
    /// Windows fills a dialog's default button with the accent color. Every question
    /// the app asks is about a choice that lowers protection or may break something,
    /// and the filled look is kept for the one action the app recommends
    /// (docs/ux-brief.md, section 6, decision 35). DialogButtonResources.xaml draws the
    /// default button as an ordinary one. Cancel stays the default button, because
    /// that is what makes Windows put the focus on it reliably: giving it the focus
    /// from code after the dialog opened did not always hold (local build of 2026-12-08).
    /// </remarks>
    private async Task<ContentDialogResult> ShowWithCancelFocusedAsync(ContentDialog dialog)
    {
        // Windows shows one such question at a time, and a second one asked meanwhile
        // (from the tray menu, with the window's own question still open) is an error.
        // The second is answered as cancelled: the first is still there to be answered.
        if (isQuestionShown)
        {
            return ContentDialogResult.None;
        }

        isQuestionShown = true;
        try
        {
            return await ShowQuestionAsync(dialog);
        }
        finally
        {
            isQuestionShown = false;
        }
    }

    private async Task<ContentDialogResult> ShowQuestionAsync(ContentDialog dialog)
    {
        dialog.DefaultButton = ContentDialogButton.Close;
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///DialogButtonResources.xaml") });

        // The question's own button wraps its name where the button is narrower than
        // the name: at Text size 200% in the smallest window "Use Windows Defaults"
        // was cut to "Use Windows D" (acceptance run on build 0.1.1189.0, draft 39).
        dialog.PrimaryButtonStyle ??= (Style)Application.Current.Resources["DnsGuardianQuestionButtonStyle"];
        if (Content is FrameworkElement windowContent)
        {
            dialog.RequestedTheme = windowContent.ActualTheme;
        }

        return await dialog.ShowAsync();
    }

    /// <summary>
    /// The question asked before going back to automatic DNS. The choice that lowers
    /// protection is never the filled button, and Cancel has the keyboard focus.
    /// </summary>
    private ContentDialog CreateUseAutomaticDnsDialog()
    {
        return new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = "Use Windows Defaults?",
            Content = CreateQuestionWords("Your Wi-Fi and Ethernet connections will take their DNS servers from the network. Lookups are then usually not encrypted. Your current settings are saved first."),
            PrimaryButtonText = "Use Windows Defaults",
            PrimaryButtonStyle = (Style)Application.Current.Resources["DnsGuardianQuestionShieldButtonStyle"],
            CloseButtonText = "Cancel",
        };
    }

    /// <summary>
    /// Called by the coordinator, on any thread, when a change has been applied and the
    /// watch of the connection begins. Home then says so, and shows the state Windows
    /// reports with the change in place. That reading is only shown: nothing is
    /// compared, recorded or notified about while a change runs (WatchForChanges).
    /// </summary>
    private void ReportChangeAppliedAndWatched()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (isDnsChangeRunning && !isExiting)
            {
                // Noted before anything else: if the app is ended during the check, the
                // next start finds this note and History says what became of the change.
                isDnsChangeAwaitingItsCheck = true;
                SavePreferences(appPreferences with
                {
                    ChangeAwaitingItsCheck = new DnsChangeAwaitingItsCheck(TimeProvider.System.GetUtcNow(), profileOfRunningChange?.ProfileId),
                });

                ShowObservation(observationMonitor.ObserveNow(ObservationTrigger.OwnDnsChange));
                ShowDnsChangeProgress(DnsChangeResultDescriber.CheckingInternetStillWorks);
            }
        });
    }

    /// <summary>
    /// Runs one DNS change the user chose. Wherever it was started, the window shows Home
    /// from then on: where the change stands is said in the place of Secure my DNS.
    /// Afterwards Windows is read again, so that Home shows what Windows reports,
    /// whatever the helper said, and the result is shown as a card.
    /// </summary>
    /// <param name="runChangeAsync">Starts the change through the coordinator.</param>
    /// <param name="changeKind">
    /// Which change this is. It decides what the result card carries and what the app
    /// notes for itself; it decides nothing about the change.
    /// </param>
    /// <param name="profileBeingApplied">
    /// The provider being set, or null for other changes. A provider reported as set is
    /// checked against what Windows shows before the result says so (PRD section 21).
    /// </param>
    /// <returns>The helper's result, or null when the change could not be run at all.</returns>
    private async Task<DnsChangeResult?> RunDnsChangeAsync(Func<Task<DnsChangeResult>> runChangeAsync, DnsChangeKind changeKind, DnsProfile? profileBeingApplied = null)
    {
        DnsChangeResult? changeResult = null;
        DnsChangeResult resultToShow;

        // Names the connection in the history when the change is put back and the
        // connection is gone by then, as with a cable pulled.
        DnsObservation? observationBeforeChange = lastObservationShown;

        // A change can start from Home, from the DNS options page or from a card. The window
        // does not leave Home while it runs: the state, the progress and then the
        // result are all there. Buttons that would start another change are
        // unavailable until it ends.
        pagesBehindCurrentPage.Clear();
        ShowPage(AppPage.Home);

        SetDnsChangeButtonsEnabled(false);
        ChangeResultInfoBar.IsOpen = false;
        ShowLastChangeOnDetails(null);
        profileOfRunningChange = profileBeingApplied;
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

        // The change has ended, however it ended, so it no longer waits for its check.
        // The note goes before Windows is read again: a note that is found at a reading
        // means the app was ended during a check (RecordChangeThatWasNotKept).
        isDnsChangeAwaitingItsCheck = false;
        profileOfRunningChange = null;
        if (appPreferences.ChangeAwaitingItsCheck is not null)
        {
            SavePreferences(appPreferences with { ChangeAwaitingItsCheck = null });
        }

        // The next observation shows where the change ended. What it differs in from
        // before the change is DNS Guardian's own doing only when the helper reported
        // that it changed the settings and left them changed.
        ownChangeFinishedAtUtc = TimeProvider.System.GetUtcNow();
        isNextObservationAfterOwnChange = changeResult?.Outcome is DnsChangeOutcome.Completed or DnsChangeOutcome.RollbackFailed;
        isAwaitingStateAfterOwnChange = isNextObservationAfterOwnChange;

        SetDnsChangeButtonsEnabled(true);
        HideDnsChangeProgress();

        // Shown and recorded at once rather than when the UI thread gets to it: if the
        // app were exited first, the change would be found at the next start and
        // reported as someone else's.
        DnsObservation observationAfterChange = observationMonitor.ObserveNow(ObservationTrigger.OwnDnsChange);
        ShowObservation(observationAfterChange);

        if (profileBeingApplied is not null)
        {
            resultToShow = DnsChangeResultDescriber.DescribeProfileAfterChange(resultToShow, profileBeingApplied, observationAfterChange);
        }

        // Home carries the state the change led to, with the result beside it.
        ShowPage(AppPage.Home);
        bool wasRestore = changeKind == DnsChangeKind.RestorePreviousSettings;
        if (changeResult is not null)
        {
            // The app's own note of what there is to restore. The helper does not read it.
            KeptDnsChange? keptChange = KeptDnsChange.AfterOwnChange(appPreferences.KeptChange, changeResult.Outcome, wasRestore, observationAfterChange);
            if (!ReferenceEquals(keptChange, appPreferences.KeptChange))
            {
                SavePreferences(appPreferences with { KeptChange = keptChange });
            }
        }

        // A change that was put back leaves the settings as they were, so nothing
        // would show that it happened. It gets one entry in the history.
        if (changeResult?.Outcome == DnsChangeOutcome.RolledBack)
        {
            monitoringState = monitoringState.WithChangeThatWasPutBack(observationAfterChange, observationBeforeChange);
            monitoringStateStore.TrySave(monitoringState);
            ShowRecentChanges();
            ShowCheckedAndLastChange();
        }

        ShowWhichChangesAreOffered();

        ShowDnsChangeResult(
            resultToShow,
            offersRestore: !wasRestore && changeResult?.Outcome == DnsChangeOutcome.Completed,
            holdsBackAction: changeResult?.Outcome == DnsChangeOutcome.RolledBack
                || (changeKind == DnsChangeKind.UseAutomaticDns && changeResult?.Outcome == DnsChangeOutcome.Completed));

        // Windows said during the check that it is ending the app, and the app stayed
        // only to let the change end (EndForWindows). It has ended and is recorded.
        // The way out is taken from the app's own message loop, a moment later, as
        // always when Windows ends the app (WatchWindowMessages).
        if (isEndingForWindowsAfterTheDnsChange)
        {
            DispatcherQueue.TryEnqueue(EndForWindowsAfterTheWait);
            return changeResult;
        }

        // After Quad9 was set and kept, Quad9 is asked once whether it answers and how
        // the lookup arrived, and the result says it: on Details after a kept change,
        // on the card of a result that needs attention. This is a second lookup, made
        // after the change was kept: the lookup the keep-or-put-back rule uses, and the
        // rule, are untouched (request 11, part B2, second way).
        if (changeKind == DnsChangeKind.SetProvider && changeResult?.Outcome == DnsChangeOutcome.Completed)
        {
            _ = ShowQuad9TestWithTheResultAsync(resultToShow);
        }

        return changeResult;
    }

    /// <summary>
    /// After Quad9 was set and kept, says what Quad9's test found, if the result is
    /// still the one shown: after a kept change as the words on Details, after a result
    /// that needs attention as the last sentence of its card. The test is the one made
    /// by itself for the settings as they now are; when that one waits for its ten
    /// seconds to end, one is made here.
    /// </summary>
    private async Task ShowQuad9TestWithTheResultAsync(DnsChangeResult resultShown)
    {
        int resultCard = changeResultsShown;
        DnsGuardian.Core.Quad9Test.Quad9TestReport? report = quad9TestRunning is not null
            ? await quad9TestRunning
            : await MakeQuad9TestAsync(isMadeByItself: false);
        if (report is null || isExiting || resultCard != changeResultsShown || !ChangeResultInfoBar.IsOpen)
        {
            return;
        }

        if (resultShown.Severity == DnsChangeResultSeverity.Informational)
        {
            ShowLastChangeOnDetails(DnsChangeResultDescriber.DescribeKeptChangeAfterQuad9Test(report));
        }
        else
        {
            ChangeResultInfoBar.Message = $"{resultShown.Message} {report.Sentence}".Trim();
        }
    }

    /// <summary>
    /// What a kept change said besides its one line on Home, shown on Details until the
    /// line is closed, outdated or another change starts. Null hides it. Quad9's own
    /// check page is linked from the card "Checked with Quad9" on that page.
    /// </summary>
    private void ShowLastChangeOnDetails(string? message)
    {
        LastChangeResultText.Text = message ?? string.Empty;
        LastChangeResultText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// A text that is the same exactly when what Home shows of Windows' settings is the
    /// same: the state, each connection with who answers and how it is set, and the
    /// rule for every name. A test's result belongs to the observation it was made for.
    /// </summary>
    private static string DescribeWhatWasObserved(HomeSummary homeSummary)
    {
        IEnumerable<string> connections = homeSummary.EvidenceRows.Select(row =>
            $"{row.ConnectionName}|{row.ProviderLabel}|{row.SettingSentence}|{row.AddressLine}|{row.LookupsTag}");
        return string.Join("\n", (string[])[homeSummary.StateAtTheTop?.ToString() ?? string.Empty, homeSummary.WhereTheRuleForEveryNameSends ?? string.Empty, .. connections]);
    }

    /// <summary>
    /// After a settled reading of Windows: makes Quad9's test by itself when the rule
    /// says one is due (<see cref="DnsGuardian.Core.Quad9Test.Quad9TestSchedule"/>), and stops showing a
    /// result that was made for an earlier observation. Never from a timer of its own:
    /// the one wait, for the rest of ten seconds, ends in a single test. Only while
    /// the window is open: a test that is due while it is not is made at the reading
    /// that follows its being opened.
    /// </summary>
    private void ConsiderQuad9TestMadeByItself(DnsObservation observation, HomeSummary homeSummary)
    {
        whatIsObservedNow = DescribeWhatWasObserved(homeSummary);
        ShowQuad9TestResult();

        DnsGuardian.Core.Quad9Test.Quad9TestDecision decision = DnsGuardian.Core.Quad9Test.Quad9TestSchedule.Decide(
            observation.WindowsConnectivityState.HasNormalInternetAccess,
            isWindowOpen: AppWindow.IsVisible,
            whatIsObservedNow,
            whatWasObservedAtQuad9Test,
            isDueWhateverWasObserved: DnsGuardian.Core.Quad9Test.Quad9TestSchedule.IsDueWhateverWasObserved(observation.Trigger),
            isQuad9TestOwed,
            lastQuad9TestMadeByItselfAtUtc,
            TimeProvider.System.GetUtcNow());

        if (decision == DnsGuardian.Core.Quad9Test.Quad9TestDecision.RunNow)
        {
            _ = MakeQuad9TestAsync(isMadeByItself: true);
        }
        else if (decision == DnsGuardian.Core.Quad9Test.Quad9TestDecision.RunWhenTheWindowIsOpened)
        {
            // Opening the window reads Windows again (ShowAndBringToFront), and that
            // reading finds this test owed.
            isQuad9TestOwed = true;
        }
        else if (decision == DnsGuardian.Core.Quad9Test.Quad9TestDecision.RunWhenTheWaitIsOver && lastQuad9TestMadeByItselfAtUtc is DateTimeOffset lastTestAtUtc)
        {
            isQuad9TestOwed = true;
            TimeSpan wait = lastTestAtUtc + DnsGuardian.Core.Quad9Test.Quad9TestSchedule.ShortestTimeBetweenTests - TimeProvider.System.GetUtcNow();
            quad9TestTimer ??= DispatcherQueue.CreateTimer();
            quad9TestTimer.Stop();
            quad9TestTimer.IsRepeating = false;
            quad9TestTimer.Interval = wait > TimeSpan.FromMilliseconds(200) ? wait : TimeSpan.FromMilliseconds(200);
            quad9TestTimer.Tick -= OnQuad9TestWaitIsOver;
            quad9TestTimer.Tick += OnQuad9TestWaitIsOver;
            quad9TestTimer.Start();
        }
    }

    /// <summary>The wait since the last test is over: the one that waited is made, once, if it is still allowed.</summary>
    private void OnQuad9TestWaitIsOver(DispatcherQueueTimer sender, object eventArguments)
    {
        sender.Stop();
        if (isExiting || !isQuad9TestOwed)
        {
            return;
        }

        // Windows may have lost Internet access meanwhile, or the window may have been
        // closed. The test then stays owed and is made after the next reading that
        // finds Internet access with the window open.
        if (AppWindow.IsVisible && lastObservationShown?.WindowsConnectivityState.HasNormalInternetAccess == true)
        {
            _ = MakeQuad9TestAsync(isMadeByItself: true);
        }
    }

    /// <summary>
    /// Makes Quad9's test for what is observed now and keeps its result for as long as
    /// that observation stands. It informs only: no notification, nothing in the
    /// history, no part in the state, and never a change of DNS.
    /// </summary>
    /// <param name="isMadeByItself">True for a test not started by the person. It counts towards the limit of one in ten seconds.</param>
    private async Task<DnsGuardian.Core.Quad9Test.Quad9TestReport?> MakeQuad9TestAsync(bool isMadeByItself)
    {
        string whatWasObserved = whatIsObservedNow;
        if (isMadeByItself)
        {
            lastQuad9TestMadeByItselfAtUtc = TimeProvider.System.GetUtcNow();
            isQuad9TestOwed = false;
        }

        // Noted at the start, so that further readings of the same settings do not
        // start a second test while this one waits for its reply.
        // An answer already held for these same settings stays shown while they are
        // asked about again, as after Check again: Quad9 answers within half a second
        // as a rule, and the end of the path would only flicker to "being checked" and
        // back (0 of 8 presses showed it at all, acceptance run on build 0.1.1179.0,
        // point GJ). An answer for other settings is dropped at once.
        if (whatWasObservedAtQuad9Test != whatWasObserved)
        {
            quad9TestReport = null;
        }

        whatWasObservedAtQuad9Test = whatWasObserved;
        Task<DnsGuardian.Core.Quad9Test.Quad9TestReport?> test = RunQuad9TestAsync();
        quad9TestRunning = test;
        ShowQuad9TestResult();

        DnsGuardian.Core.Quad9Test.Quad9TestReport? report = await test;
        if (ReferenceEquals(quad9TestRunning, test))
        {
            quad9TestRunning = null;
        }

        if (isExiting)
        {
            return report;
        }

        // A reply for settings that have changed meanwhile is not shown as current.
        if (whatWasObserved == whatIsObservedNow && whatWasObservedAtQuad9Test == whatWasObserved)
        {
            quad9TestReport = report ?? new DnsGuardian.Core.Quad9Test.Quad9TestReport(
                DnsGuardian.Core.Quad9Test.Quad9TestOutcome.NoResult,
                DnsGuardian.Core.Quad9Test.Quad9ProtocolTest.DescribeOutcome(DnsGuardian.Core.Quad9Test.Quad9TestOutcome.NoResult, null),
                (string[])[DnsGuardian.Core.Quad9Test.Quad9ProtocolTest.CaptionUnderEveryResult, DnsGuardian.Core.Quad9Test.Quad9ProtocolTest.CaptionAboutForgedAnswers]);
            quad9TestedAt = DateTimeOffset.Now;
        }

        // A reading has ended: the path is drawn in again, also when it reads as before.
        isPathRevealDue = true;
        ShowQuad9TestResult();
        return report;
    }

    /// <summary>
    /// Lets Windows make the test lookup and says what came of it. Null only when the
    /// lookup could not be started at all. Changes nothing.
    /// </summary>
    private async Task<DnsGuardian.Core.Quad9Test.Quad9TestReport?> RunQuad9TestAsync()
    {
        // A plain lookup went through the VPN that is asked first, if there is one.
        string? nameOfVpnAskedFirst = homeSummaryShown?.StateAtTheTop == DnsProtectionState.DnsViaVpn ? homeSummaryShown.NameOfVpnAskedFirst : null;

        // Its tunnel always encrypts when Windows reports WireGuard's own driver for it.
        // The sentence then names it as Home does, by its device, with the adapter's
        // name beside it.
        HomeEvidenceRow? vpnAskedFirst = nameOfVpnAskedFirst is null
            ? null
            : homeSummaryShown?.EvidenceRows.FirstOrDefault(row => row.IsVpnAskedFirst);
        bool doesTheVpnAskedFirstAlwaysEncrypt = vpnAskedFirst is { IsTunnelThatAlwaysEncrypts: true };
        string? deviceOfVpnAskedFirst = vpnAskedFirst is null || vpnAskedFirst.Source == DnsGuardian.Core.Adapters.AdapterSourceDescriber.NotIdentified
            ? null
            : vpnAskedFirst.Source;

        // The connection asked first is one of the person's own, the one Windows
        // prefers, and Windows holds no encryption for it: not while a VPN or a rule
        // for every name is asked first, and not without Internet access.
        HomeEvidenceRow? ownConnectionAskedFirst = homeSummaryShown?.EvidenceRows.FirstOrDefault(row => row.Group == HomeConnectionGroup.WifiAndEthernet);
        bool doesWindowsHoldNoEncryptionForIt = homeSummaryShown?.StateAtTheTop == DnsProtectionState.DnsNotSecured
            && ownConnectionAskedFirst?.LineKind == EvidenceLineKind.NotEncrypted;

        // Only with a first stop on the local network, usually the router, is the DNS
        // service behind it asked to name itself when Quad9 did not answer.
        bool isFirstStopOnTheLocalNetwork = homeSummaryShown?.StateAtTheTop is DnsProtectionState.DnsSecured or DnsProtectionState.DnsPartlySecured or DnsProtectionState.DnsNotSecured
            && ownConnectionAskedFirst?.DestinationKind == HomeDestinationKind.LocalNetwork;
        try
        {
            return await DnsGuardian.Core.Quad9Test.Quad9ProtocolTest.RunAsync(dnsTestLookup, isFirstStopOnTheLocalNetwork, nameOfVpnAskedFirst, DnsChangeCoordinator.MaximumAnswerCheckTime, doesWindowsHoldNoEncryptionForIt, doesTheVpnAskedFirstAlwaysEncrypt: doesTheVpnAskedFirstAlwaysEncrypt, deviceOfVpnAskedFirst: deviceOfVpnAskedFirst);
        }
        catch (Exception unexpectedException) when (unexpectedException is InvalidOperationException or System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            // An event handler must not let an exception escape: it would end the app.
            return null;
        }
    }

    /// <summary>
    /// Shows on the card "Checked with Quad9" what is known now: "Asking…" while a
    /// test runs, the result of the test made for the settings as they are with its
    /// time, or else what the test is. A result made for an earlier observation is
    /// not shown. When the result says Quad9 answered, the link to Quad9's own check
    /// page is shown with it (request 17, parts F and H).
    /// </summary>
    private void ShowQuad9TestResult()
    {
        // The strip on Home, the sentence under the state and the card with Use
        // Quad9 follow the test as well.
        if (homeSummaryShown is not null)
        {
            ShowHomeConnectionCards(homeSummaryShown);
            RefillTheLoggingLinesOnDetails(homeSummaryShown);
            StateSentenceText.Text = homeSummaryShown.DescribeSentenceOnHome(FindQuad9TestReportForWhatIsObserved(out bool isQuad9TestPending), isQuad9TestPending);
            ShowHomeActions();
        }

        askQuad9Description ??= AskQuad9SentenceText.Text;
        DnsGuardian.Core.Quad9Test.Quad9TestReport? reportShown = FindQuad9TestReportForWhatIsObserved(out _);
        ShowHowTheTestLookupLeft(reportShown);
        if (IsQuad9TestRunningForWhatIsObserved())
        {
            AskQuad9SentenceText.Text = "Asking…";
            AskQuad9CaptionText.Visibility = Visibility.Collapsed;
            Quad9CheckPageArea.Visibility = Visibility.Collapsed;
            return;
        }

        if (reportShown is not null && quad9TestedAt is DateTimeOffset testedAt)
        {
            AskQuad9SentenceText.Text = reportShown.Sentence;
            AskQuad9CaptionText.Text = $"Tested today at {testedAt.ToString("t", CultureInfo.CurrentCulture)}. {string.Join(" ", reportShown.Captions)}";
            AskQuad9CaptionText.Visibility = Visibility.Visible;
        }
        else
        {
            AskQuad9SentenceText.Text = askQuad9Description;
            AskQuad9CaptionText.Visibility = Visibility.Collapsed;
        }

        bool isLinkShown = DnsGuardian.Core.Quad9Test.Quad9CheckPage.IsLinkShown(reportShown);
        Quad9CheckPageArea.Visibility = isLinkShown ? Visibility.Visible : Visibility.Collapsed;
        if (isLinkShown)
        {
            // Asked of Windows each time the card is filled: the default can change
            // while the app runs. Nothing of it is kept.
            string? browserName = DefaultBrowserName.Read();
            Quad9CheckPageOpensInRun.Text = " " + DnsGuardian.Core.Quad9Test.Quad9CheckPage.DescribeWhereItOpens(browserName);
            Quad9CheckPageCautionText.Text = DnsGuardian.Core.Quad9Test.Quad9CheckPage.DescribeCaution(browserName);
            Quad9CheckPageWhatANoMeansText.Text = DnsGuardian.Core.Quad9Test.Quad9CheckPage.WhatANoMeans;
        }
    }

    /// <summary>
    /// Says on Technical details how Windows reported that the last test lookup left this
    /// PC, and says the DDR line of each connection card on Details again with it. The
    /// report informs only: no state, notification or history entry depends on it.
    /// </summary>
    private void ShowHowTheTestLookupLeft(DnsGuardian.Core.Quad9Test.Quad9TestReport? reportShown)
    {
        DnsGuardian.Core.Quad9Test.LookupTransport transport = reportShown?.Transport ?? DnsGuardian.Core.Quad9Test.LookupTransport.NotReported;
        TestLookupTransportText.Text = DnsGuardian.Core.Quad9Test.LookupTransportDescriber.DescribeOnTechnicalDetails(transport, hasTestLookupBeenMade: reportShown is not null);

        List<TextBlock> textBlocks = [];
        CollectTextBlocks(ConnectionCardsPanel, textBlocks);
        foreach (TextBlock text in textBlocks.Where(candidate => candidate.Tag is HomeEvidenceRow))
        {
            HomeEvidenceRow row = (HomeEvidenceRow)text.Tag;
            DnsGuardian.Core.Quad9Test.LookupTransport transportForCard = homeSummaryShown?.DescribeTransportFor(row, transport) ?? DnsGuardian.Core.Quad9Test.LookupTransport.NotReported;
            if (text.Text == row.ConnectionName)
            {
                // The card's title carries the whole card as one sentence for a screen reader.
                AutomationProperties.SetName(text, row.DescribeSpokenSentence(transportForCard));
                continue;
            }

            string? statement = row.DescribeFacts(transportForCard).FirstOrDefault(fact => fact.Label == DesignatedResolverDiscoveryDescriber.DetailsLabel)?.Value;
            if (statement is not null)
            {
                text.Text = statement;
            }
        }
    }

    /// <summary>
    /// The link "See Quad9's own check page", on Details. It
    /// hands the page's address to the Windows launcher, which opens it in the
    /// person's browser. The address is fixed; DNS Guardian makes no request to the
    /// page itself, and nothing in Windows is changed.
    /// </summary>
    private async void OnQuad9CheckPageLinkClicked(Microsoft.UI.Xaml.Documents.Hyperlink sender, Microsoft.UI.Xaml.Documents.HyperlinkClickEventArgs eventArguments)
    {
        // Not while the app is closing: a click queued behind the exit opens nothing.
        if (isExiting)
        {
            return;
        }

        await global::Windows.System.Launcher.LaunchUriAsync(DnsGuardian.Core.Quad9Test.Quad9CheckPage.Address);
    }

    /// <summary>
    /// The link "Try another browser" on Details: the same fixed address, handed to
    /// the Windows launcher with the request to show Windows' own Open with chooser,
    /// so that browsers set up differently can each be tried. The app lists no
    /// browsers and starts none by the path of its program: Windows shows the
    /// chooser and starts what the person picks.
    /// </summary>
    private async void OnTryAnotherBrowserLinkClicked(Microsoft.UI.Xaml.Documents.Hyperlink sender, Microsoft.UI.Xaml.Documents.HyperlinkClickEventArgs eventArguments)
    {
        global::Windows.System.LauncherOptions options = new() { DisplayApplicationPicker = true };

        // The chooser is a window of Windows' own and needs to know which window it
        // belongs to; without this a desktop app's request for it fails.
        WinRT.Interop.InitializeWithWindow.Initialize(options, WinRT.Interop.WindowNative.GetWindowHandle(this));
        await global::Windows.System.Launcher.LaunchUriAsync(DnsGuardian.Core.Quad9Test.Quad9CheckPage.Address, options);
    }

    /// <summary>
    /// The link "Set it in Windows Settings" on the DNS options page. It opens Windows
    /// Settings at Network &amp; internet and changes nothing.
    /// </summary>
    private async void OnSetItInWindowsSettingsLinkClicked(Microsoft.UI.Xaml.Documents.Hyperlink sender, Microsoft.UI.Xaml.Documents.HyperlinkClickEventArgs eventArguments)
    {
        // Not while the app is closing: a click queued behind the exit opens nothing.
        if (isExiting)
        {
            return;
        }

        await global::Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:network"));
    }

    /// <summary>
    /// On the DNS options page, puts a check mark and "In use" in the place of the
    /// button of a choice that is already what Windows holds, gives that card the
    /// accent border, and shows Your previous settings only when there may be
    /// something to restore. Choosing such a button would raise the Windows prompt
    /// and then change nothing. With Quad9 in use, with or without malware blocking,
    /// its card has a second row that says which and offers the other. When what is
    /// in use is none of the choices, a last row says what it is. Home's card DNS
    /// setting says the same in a few words.
    /// </summary>
    /// <remarks>
    /// This decides what is offered and shown, and nothing else. The helper still
    /// reads the settings itself and decides for itself whether anything is to be
    /// changed.
    /// </remarks>
    private void ShowWhichChangesAreOffered()
    {
        if (lastObservationShown is null)
        {
            return;
        }

        DnsSettingInUse settingInUse = DnsSettingDescriber.Describe(lastObservationShown, DnsProvider.BuiltIn);

        ShowQuad9Card(Quad9CardDescriber.Describe(settingInUse.Kind, DnsChangeOffers.FindWifiSettingScope(lastObservationShown)));
        ShowButtonOrInUse(UseAutomaticDnsRow, UseAutomaticDnsButton, UseAutomaticDnsInUseMark, settingInUse.Kind == DnsSettingKind.Automatic);

        bool isSomethingElseInUse = settingInUse.Kind is DnsSettingKind.ProviderSetInWindows
            or DnsSettingKind.ServersSetInWindows
            or DnsSettingKind.DifferentOnDifferentConnections;
        OtherSettingInUseRow.Header = isSomethingElseInUse ? settingInUse.NameAsTitle : string.Empty;

        // The part that says "In use" is a group for a screen reader, and the card names
        // it after its title once. When the setting changed while the app ran, the group
        // kept the earlier title: "Quad9, set in Windows" beside a row that read "Quad9
        // without malware blocking, set in Windows" (issue 35, build 0.1.1148.0). So the
        // name is set here, each time, to the title the row has now.
        AutomationProperties.SetName(OtherSettingInUseMark, isSomethingElseInUse ? settingInUse.NameAsTitle : string.Empty);
        OtherSettingInUseRow.Visibility = isSomethingElseInUse ? Visibility.Visible : Visibility.Collapsed;

        string? previousSettings = DnsSettingDescriber.DescribePreviousSettings(
            appPreferences.KeptChange,
            monitoringState.RecentChanges,
            DnsProvider.BuiltIn,
            DateTimeOffset.Now,
            CultureInfo.CurrentCulture);
        RestorePreviousSettingsRow.Visibility = DnsChangeOffers.ShouldOfferRestore(appPreferences.KeptChange)
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (previousSettings is not null)
        {
            RestorePreviousSettingsSentenceText.Text = previousSettings;
        }

#if DNSGUARDIAN_SCREENSHOT_STATES
        // A developer's local build only (ScreenshotStates.cs): the row as it reads
        // after a change that replaced Cloudflare, drawn without one having been made.
        if (ScreenshotStates.FindExtra(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path) == "PreviousSettings")
        {
            RestorePreviousSettingsRow.Visibility = Visibility.Visible;
            RestorePreviousSettingsSentenceText.Text = "Cloudflare, set in Windows. Saved yesterday at 7:18 PM";
        }
#endif
    }

    /// <summary>
    /// Shows the Quad9 card as one row that offers Use Quad9, or, while one of the two
    /// Quad9 choices is in use, as two rows under one accent outline: "In use" above,
    /// and Malware blocking with its value and the button for the other choice below.
    /// </summary>
    /// <remarks>
    /// The value shown is what the last reading of Windows found, and this is the only
    /// place it is set. Pressing Turn off or Turn on changes nothing here: a declined
    /// confirmation or Windows prompt leaves the value as it was, and an applied change
    /// shows only when Windows has been read again.
    /// </remarks>
    private void ShowQuad9Card(Quad9Card quad9Card)
    {
        bool isInUse = quad9Card.IsInUse;
        UseQuad9SentenceText.Text = quad9Card.Sentence;
        UseQuad9Button.Visibility = isInUse ? Visibility.Collapsed : Visibility.Visible;
        UseQuad9InUseMark.Visibility = isInUse ? Visibility.Visible : Visibility.Collapsed;
        MalwareBlockingRow.Visibility = isInUse ? Visibility.Visible : Visibility.Collapsed;
        Quad9CardInUseOutline.Visibility = isInUse ? Visibility.Visible : Visibility.Collapsed;

        // Styles, not values: a style's color and shape follow the theme (App.xaml).
        if (isInUse)
        {
            UseQuad9Row.Style = (Style)Application.Current.Resources["DnsGuardianCardFirstRowStyle"];
        }
        else
        {
            // Cleared, not set to nothing: the card then has its ordinary look again.
            UseQuad9Row.ClearValue(FrameworkElement.StyleProperty);
        }

        if (quad9Card.MalwareBlocking is not MalwareBlockingSetting malwareBlocking)
        {
            return;
        }

        MalwareBlockingValueText.Text = malwareBlocking.Value;
        MalwareBlockingOnCheckMark.Visibility = malwareBlocking.IsOn ? Visibility.Visible : Visibility.Collapsed;

        // A style, not a brush: a style's color follows the theme (App.xaml).
        MalwareBlockingValueText.Style = (Style)Application.Current.Resources[malwareBlocking.IsOn ? "DnsGuardianValueInUseTextBlockStyle" : "DnsGuardianValueNotInUseTextBlockStyle"];
        MalwareBlockingSentenceText.Text = malwareBlocking.Sentence;

        // Set each time, with the value of this reading: a screen reader reads the
        // group's name, and a name kept from an earlier reading would say the other
        // value (as issue 35 did with a row's title).
        AutomationProperties.SetName(MalwareBlockingValueAndButton, malwareBlocking.NameForScreenReader);
        TurnOffMalwareBlockingButton.Visibility = malwareBlocking.IsOn ? Visibility.Visible : Visibility.Collapsed;
        TurnOnMalwareBlockingButton.Visibility = malwareBlocking.IsOn ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void ShowButtonOrInUse(CommunityToolkit.WinUI.Controls.SettingsCard row, Button button, StackPanel inUseMark, bool isInUse)
    {
        button.Visibility = isInUse ? Visibility.Collapsed : Visibility.Visible;
        inUseMark.Visibility = isInUse ? Visibility.Visible : Visibility.Collapsed;

        // A style, not a brush: a style's color follows the theme (App.xaml).
        if (isInUse)
        {
            row.Style = (Style)Application.Current.Resources["DnsGuardianInUseCardStyle"];
        }
        else
        {
            // Cleared, not set to nothing: the card then has its ordinary look again.
            row.ClearValue(FrameworkElement.StyleProperty);
        }
    }

    /// <summary>The three kinds of DNS change the window can ask for.</summary>
    private enum DnsChangeKind
    {
        SetProvider,
        UseAutomaticDns,
        RestorePreviousSettings,
    }

    private void SetDnsChangeButtonsEnabled(bool isEnabled)
    {
        isDnsChangeRunning = !isEnabled;
        UseQuad9Button.IsEnabled = isEnabled;
        UseQuad9HomeButton.IsEnabled = isEnabled;
        UseAutomaticDnsHomeButton.IsEnabled = isEnabled;
        TurnOffMalwareBlockingButton.IsEnabled = isEnabled;
        TurnOnMalwareBlockingButton.IsEnabled = isEnabled;
        RestorePreviousSettingsButton.IsEnabled = isEnabled;
        RestoreFromResultButton.IsEnabled = isEnabled;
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

    /// <summary>
    /// Puts the text of the group "DNS servers and encryption settings" on the
    /// clipboard, as it stands on the page. It goes nowhere else.
    /// </summary>
    private void OnCopyDnsServersClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        global::Windows.ApplicationModel.DataTransfer.DataPackage copiedText = new();
        copiedText.SetText($"IPv4{Environment.NewLine}{Ipv4DnsText.Text}{Environment.NewLine}IPv6{Environment.NewLine}{Ipv6DnsText.Text}");
        global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(copiedText);
    }

    /// <summary>
    /// Fills "All network adapters": one row per adapter, with its name and each fact
    /// as a label and a value.
    /// </summary>
    /// <remarks>
    /// The rows are handed over as a new list on every reading, not added to the
    /// group's own Items. Items is a plain list that tells the group's inner list
    /// nothing when it changes, so rows refilled there kept the first reading drawn
    /// until the app restarted (seen on Windows 11 build 26300: after DNS was set by
    /// hand and Check again pressed, an adapter's row still showed its old server).
    /// Setting ItemsSource to a new list makes the group redraw its rows.
    /// </remarks>
    private void ShowAdapters(IReadOnlyList<AdapterFacts> adapters)
    {
        // Styles, not brushes: a style's color follows the theme (App.xaml).
        Style labelStyle = (Style)Application.Current.Resources["DnsGuardianSecondaryCaptionTextBlockStyle"];
        Style valueStyle = (Style)Application.Current.Resources["CaptionTextBlockStyle"];

        List<CommunityToolkit.WinUI.Controls.SettingsCard> adapterRows = [];
        foreach (AdapterFacts adapter in adapters)
        {
            Grid factsGrid = new() { ColumnSpacing = 12, RowSpacing = 2 };
            factsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            factsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int factIndex = 0; factIndex < adapter.Facts.Count; factIndex++)
            {
                factsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                TextBlock labelText = new() { Text = adapter.Facts[factIndex].Label, Style = labelStyle };
                Grid.SetRow(labelText, factIndex);
                factsGrid.Children.Add(labelText);

                TextBlock valueText = new() { Text = adapter.Facts[factIndex].Value, Style = valueStyle, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
                Grid.SetRow(valueText, factIndex);
                Grid.SetColumn(valueText, 1);
                factsGrid.Children.Add(valueText);
            }

            adapterRows.Add(new CommunityToolkit.WinUI.Controls.SettingsCard
            {
                Header = adapter.AdapterName,
                Description = factsGrid,
            });
        }

        AdaptersExpander.ItemsSource = adapterRows;
    }

    /// <summary>
    /// Gives the list inside "All network adapters" a layout that draws every row
    /// (<see cref="Controls.WholeListLayout"/>).
    /// </summary>
    /// <remarks>
    /// The list is a part of the group's own control and is made only when the group
    /// is first opened, after the event that says it was opened (seen on local build
    /// 0.1.731.0: the first opening still had the ordinary layout). So it is looked
    /// for whenever the group is laid out, until it is there, and then no more.
    /// </remarks>
    private void DrawAllAdapterRowsOnceTheListExists()
    {
        void OnAdaptersGroupLaidOut(object? sender, object eventArguments)
        {
            if (FindDescendant<ItemsRepeater>(AdaptersExpander) is ItemsRepeater adapterRows)
            {
                adapterRows.Layout = new Controls.WholeListLayout();
                AdaptersExpander.LayoutUpdated -= OnAdaptersGroupLaidOut;
            }
        }

        AdaptersExpander.LayoutUpdated += OnAdaptersGroupLaidOut;
    }

    private static TElement? FindDescendant<TElement>(DependencyObject parent)
        where TElement : DependencyObject
    {
        int childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int childIndex = 0; childIndex < childCount; childIndex++)
        {
            DependencyObject child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, childIndex);
            if (child is TElement found)
            {
                return found;
            }

            if (FindDescendant<TElement>(child) is TElement foundDeeper)
            {
                return foundDeeper;
            }
        }

        return null;
    }

    /// <summary>
    /// Puts the text of the group "All network adapters" on the clipboard. It goes
    /// nowhere else.
    /// </summary>
    private void OnCopyAdaptersClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        global::Windows.ApplicationModel.DataTransfer.DataPackage copiedText = new();
        copiedText.SetText(adaptersTextShown);
        global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(copiedText);
    }

    private async void OnWindowActivated(object sender, WindowActivatedEventArgs windowActivatedEventArguments)
    {
        // A window that closes while it is the active one is told once more that it was
        // activated, after it has closed. Setting its title then fails ("The WinUI Desktop
        // Window object has already been closed"), and from this handler that error ended
        // the app as a crash (seen on 2026-12-12, when Windows ended the app for an update).
        if (isExiting)
        {
            return;
        }

        if (windowActivatedEventArguments.WindowActivationState != WindowActivationState.Deactivated)
        {
            ApplyWindowTitle();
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
            // The switch itself says On or Off, and the line under it what that means.
            StartupTaskState.Enabled or StartupTaskState.Disabled => string.Empty,

            // Windows does not let an app undo a choice made in Task Manager or Windows
            // Settings, so the switch is disabled and the user is told where to go.
            StartupTaskState.DisabledByUser => "This was turned off in Task Manager or Windows Settings. Windows only lets it be turned back on there: open Task Manager > Startup apps, or Settings > Apps > Startup, and enable DNS Guardian.",
            StartupTaskState.DisabledByPolicy => "Your organization does not allow apps to start with Windows.",
            StartupTaskState.EnabledByPolicy => "Your organization requires this, so it cannot be turned off here.",
            _ => $"Windows reports: {startupTask.State}.",
        };

        // The card's description: what the switch does, or, when Windows or an
        // organization decides it, where to change it or why it cannot be changed.
        StartupTaskStateText.Text = stateDescription.Length > 0
            ? stateDescription
            : "Starts in the notification area when you sign in. It only observes.";

        // The card's description is a text of its own beside the switch. Given to the
        // switch as well, a screen reader has title, description and state in one place
        // (acceptance report on 0.1.1107.0, step y8).
        AutomationProperties.SetFullDescription(StartupTaskSwitch, StartupTaskStateText.Text);
        ToolTipService.SetToolTip(StartupTaskSwitchArea, stateDescription.Length > 0 ? stateDescription : null);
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
