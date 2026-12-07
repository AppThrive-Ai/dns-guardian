using System.Globalization;
using System.Net.Sockets;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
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
    private bool isForgettingConfirmedProviders;

    // Read only, to know whether removing a provider also has a confirmation to remove.
    // The app cannot change this file: only the elevated helper can.
    private readonly DnsGuardian.Windows.Security.AdministratorOnlyApprovedProviderFile confirmedProviderFile = new();

    private readonly DnsObservationMonitor observationMonitor;
    private readonly DnsChangeCoordinator dnsChangeCoordinator;

    // The providers the user added. Kept in the app's own data folder. Nothing privileged
    // reads that file, and every entry is checked again each time it is loaded.
    private readonly UserDnsProfileStore userDnsProfileStore = new(
        Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "user-dns-providers.json"));
    private List<DnsProfile> userDnsProfiles = [];

    // Preferences only decide what the app offers; they never change DNS by themselves.
    private readonly AppPreferencesStore appPreferencesStore = new(
        Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "preferences.json"));
    private AppPreferences appPreferences = AppPreferences.Default;
    private bool isShowingPreferences;
    private bool isDnsChangeRunning;
    private bool wasReapplyOfferDismissed;
    private DnsProfile? profileOfferedAfterStart;
    private IReadOnlyList<DnsProvider> recognizedProviders = DnsProvider.BuiltIn;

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
    private readonly Dictionary<TextBox, string> textLastLookedAtByAddressBox = [];
    private bool isShowingStartupTaskState;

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

        // The monitor only ever reads. A change signal from Windows leads to a fresh
        // observation after the signals settle, and to nothing else.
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

        dnsChangeCoordinator = new DnsChangeCoordinator(elevatedHelperLauncher, windowsConnectivityMonitor, waitAsync: null, new WindowsDnsAnswerCheck());

        appPreferences = appPreferencesStore.Load();
        isShowingPreferences = true;
        KeepDnsSettingsCheckBox.IsChecked = appPreferences.KeepDnsSettingsBetweenRuns;
        ShowNotificationsCheckBox.IsChecked = appPreferences.ShowNotifications;
        isShowingPreferences = false;

        monitoringState = monitoringStateStore.Load();
        ShowRecentChanges();

        // Settings may have changed while the PC slept, and the network usually reconnects
        // on waking. Waking leads to a fresh read once things settle, and to nothing else.
        PowerManager.SystemSuspendStatusChanged += OnSystemSuspendStatusChanged;

        LoadUserDnsProfiles();

        // Smaller than this and the page cannot be read even with the text at its smallest.
        if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
        {
            overlappedPresenter.PreferredMinimumWidth = 420;
            overlappedPresenter.PreferredMinimumHeight = 400;
        }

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

        AppWindow.Show();
        Activate();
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

    private void OnVerifyNowClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        // "Verify now" re-reads Windows immediately. It changes nothing.
        observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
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

    /// <summary>Shows a message under the "Add a provider" form and has a screen reader say it.</summary>
    private void ShowAddProviderMessage(string message)
    {
        NewProviderProblemsText.Text = message;
        AnnounceToScreenReader(NewProviderProblemsText, message, "DnsGuardianAddProvider");
    }

    /// <summary>Shows where a DNS change stands and has a screen reader say it.</summary>
    private void ShowDnsChangeProgress(string message, string detail)
    {
        DnsChangeResultText.Text = message;
        DnsChangeDetailText.Text = detail;
        AnnounceToScreenReader(DnsChangeResultText, message, "DnsGuardianDnsChange");
    }

    private void ShowObservation(DnsObservation observation)
    {
        // An observation made just before exiting is queued for this thread and arrives
        // after the window has been closed. Setting the title of a closed window throws,
        // which ended every exit with an "Application Error" record in Windows' log.
        if (isExiting)
        {
            return;
        }

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, recognizedProviders);

        StateInfoBar.Title = DnsProtectionDescriber.DescribeState(evaluation.State);
        // A provider the status names but the user cannot choose here gets a sentence saying
        // so: otherwise "DNS Secured, provided by X" reads as if DNS Guardian looked after X.
        string providersNotInTheList = DnsProtectionDescriber.DescribeProvidersNotInTheList(
            evaluation,
            DnsProfile.BuiltIn.Concat(userDnsProfiles).Select(profile => profile.DisplayName));
        // When DNS is not secured, the status also says who answers, as far as the settings
        // show it. That is usually the router, behind which the provider cannot be seen.
        string whoAnswersWhenNotSecured = evaluation.State == DnsProtectionState.DnsNotSecured
            ? DnsExplainer.ExplainWhoAnswers(observation, evaluation)
            : string.Empty;
        StateInfoBar.Message = string.Join(
            " ",
            new[] { DnsProtectionDescriber.DescribeSummary(evaluation), providersNotInTheList, whoAnswersWhenNotSecured }.Where(part => part.Length > 0));
        StateInfoBar.Severity = evaluation.State switch
        {
            DnsProtectionState.DnsSecured => InfoBarSeverity.Success,
            DnsProtectionState.DnsPartlySecured => InfoBarSeverity.Warning,
            DnsProtectionState.DnsNotSecured => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational,
        };

        // The state is in the window title too, so the taskbar and Alt+Tab carry it, and a
        // screen reader hears it when the window opens.
        // Set in all three places that hold a title. Setting only the window's title did
        // not last: in build 0.1.1033.0 it showed for a tenth of a second and then went
        // back to the text of the title bar the app draws.
        string windowTitle = $"DNS Guardian - {StateInfoBar.Title}";
        AppTitleBar.Title = windowTitle;
        Title = windowTitle;
        AppWindow.Title = windowTitle;

        // The bar is always open, so nothing tells a screen reader when its text changes.
        // Said once per change, never on a repeat of the same state.
        string stateAnnouncement = $"{StateInfoBar.Title}. {StateInfoBar.Message}";
        if (stateAnnouncement != lastAnnouncedState)
        {
            lastAnnouncedState = stateAnnouncement;
            AnnounceToScreenReader(StateInfoBar, stateAnnouncement, "DnsGuardianProtectionState");
        }

        FindingsText.Text = DnsProtectionDescriber.DescribeFindings(evaluation);
        FindingsPanel.Visibility = evaluation.Findings.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        ShowExplanation(DnsExplainer.Explain(observation, evaluation));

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
        LastCheckedText.Text = string.Create(CultureInfo.CurrentCulture, $"Last checked: {observation.ObservedAtUtc.ToLocalTime():T}");

        AdapterDiagnosticsText.Text = DnsObservationDescriber.DescribeAllAdapters(observation);
        ChangeNotificationText.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"Windows network status changes: {observationMonitor.WindowsNetworkStatusChangeCount}. DNS configuration change signals: {observationMonitor.DnsConfigurationChangeSignalCount} (watching {dnsConfigurationChangeNotifier.WatchedKeyCount} places where Windows keeps DNS settings{(dnsConfigurationChangeNotifier.HasLostNotifications ? "; WARNING: some change notifications were lost" : string.Empty)}). Last check: {DnsObservationDescriber.DescribeTrigger(observation.Trigger)}.");

        ShowReapplyOffer(observation);

        EvaluationShown?.Invoke(this, evaluation);

        WatchForChanges(observation, evaluation);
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
            NotificationRequested?.Invoke(this, new UserNotification(monitoringStep.Notification.Title, monitoringStep.Notification.Message, isWarning));
        }
    }

    private void ShowRecentChanges()
    {
        List<string> changeDescriptions = monitoringState.RecentChanges
            .Reverse()
            .Take(MaximumChangesShown)
            .Select(change => string.Create(CultureInfo.CurrentCulture, $"{change.ObservedAtUtc.ToLocalTime():g}: {DnsConfigurationChangeDescriber.DescribeChange(change)}"))
            .ToList();

        RecentChangesText.Text = changeDescriptions.Count == 0
            ? "No changes of DNS settings have been seen yet."
            : string.Join(Environment.NewLine + Environment.NewLine, changeDescriptions);
        ClearChangeHistoryButton.IsEnabled = changeDescriptions.Count > 0;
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
            IsWarning: false));
    }

    /// <summary>
    /// Shows or hides the offer to set the last provider again. The offer is a button: DNS
    /// is never changed because the app started (PRD section 26).
    /// </summary>
    private void ShowReapplyOffer(DnsObservation observation)
    {
        profileOfferedAfterStart = wasReapplyOfferDismissed || isDnsChangeRunning
            ? null
            : BetweenRunsDnsOffer.FindProfileToOfferAfterStart(appPreferences, DnsProfile.BuiltIn.Concat(userDnsProfiles), observation);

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
            DnsChangeDetailText.Text = "Your choice could not be saved, so it lasts only until DNS Guardian is closed.";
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
            AnnounceToScreenReader(DnsChangeResultText, "A DNS change is still running. Exit when it has finished.", "DnsGuardianDnsChange");
            return false;
        }

        DnsObservation observation = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        IEnumerable<DnsProfile> availableProfiles = DnsProfile.BuiltIn.Concat(userDnsProfiles);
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
        DnsChangeResult? changeResult = await RunDnsChangeAsync(dnsChangeCoordinator.UseAutomaticDnsAsync);
        return changeResult?.Outcome is DnsChangeOutcome.Completed or DnsChangeOutcome.NoChangeNeeded;
    }

    private void LoadUserDnsProfiles()
    {
        UserDnsProfileLoadResult loadResult = userDnsProfileStore.Load();
        userDnsProfiles = [.. loadResult.Profiles];
        recognizedProviders = DnsProfile.GetRecognizedProviders(userDnsProfiles);

        ProvidersProblemText.Text = loadResult.Problem ?? string.Empty;
        ProvidersProblemText.Visibility = loadResult.Problem is null ? Visibility.Collapsed : Visibility.Visible;
        ShowProviders();
    }

    /// <summary>Lists Quad9 and the providers the user added, each of the latter with a Remove button.</summary>
    private void ShowProviders()
    {
        ProvidersPanel.Children.Clear();

        foreach (DnsProfile profile in DnsProfile.BuiltIn.Concat(userDnsProfiles))
        {
            StackPanel profilePanel = new() { Spacing = 2 };
            TextBlock profileNameText = new()
            {
                Text = profile.IsBuiltIn ? $"{profile.DisplayName} (offered by DNS Guardian)" : $"{profile.DisplayName} (added by you)",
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

            if (!profile.IsBuiltIn)
            {
                Button removeButton = new() { Content = $"Remove {profile.DisplayName}", Tag = profile.ProfileId };
                removeButton.Click += OnRemoveProviderClicked;
                profilePanel.Children.Add(removeButton);
            }

            ProvidersPanel.Children.Add(profilePanel);
        }

        UserProviderButtonsPanel.Children.Clear();
        foreach (DnsProfile userProfile in userDnsProfiles)
        {
            Button useProviderButton = new() { Content = $"Use {userProfile.DisplayName}", Tag = userProfile.ProfileId, IsEnabled = !isDnsChangeRunning };
            useProviderButton.Click += OnUseUserProviderClicked;

            StackPanel useProviderPanel = new() { Spacing = 4 };
            useProviderPanel.Children.Add(useProviderButton);
            useProviderPanel.Children.Add(new TextBlock
            {
                Text = $"Sets {userProfile.DisplayName}, a provider you added, with encryption required. The first time, a second window shows its servers and asks you to confirm them.",
                TextWrapping = TextWrapping.Wrap,
            });
            UserProviderButtonsPanel.Children.Add(useProviderPanel);
        }
    }

    private async void OnUseUserProviderClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        string profileId = (string)((Button)sender).Tag;
        DnsProfile? chosenProfile = userDnsProfiles.FirstOrDefault(profile => profile.ProfileId == profileId);
        if (chosenProfile is not null)
        {
            await ApplyProfileChosenByUserAsync(chosenProfile);
        }
    }

    private void OnAddProviderClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        if (userDnsProfiles.Count >= UserDnsProfileStore.MaximumProfileCount)
        {
            ShowAddProviderMessage("You have added the most providers DNS Guardian keeps. Remove one first.");
            return;
        }

        DnsProfileValidationResult validationResult = DnsProfileValidator.Validate(
            DnsProfile.UserProfileIdPrefix + Guid.NewGuid().ToString("N"),
            NewProviderNameBox.Text,
            new string[] { NewProviderIpv4PreferredBox.Text, NewProviderIpv4AlternateBox.Text },
            new string[] { NewProviderIpv6PreferredBox.Text, NewProviderIpv6AlternateBox.Text },
            NewProviderTemplateBox.Text,
            DnsProfile.BuiltIn.Concat(userDnsProfiles).ToList());

        if (validationResult.Profile is null)
        {
            ShowAddProviderMessage(string.Join(Environment.NewLine, validationResult.Problems));
            return;
        }

        if (!TrySaveUserDnsProfiles([.. userDnsProfiles, validationResult.Profile]))
        {
            return;
        }

        NewProviderNameBox.Text = string.Empty;
        NewProviderIpv4PreferredBox.Text = string.Empty;
        NewProviderIpv4AlternateBox.Text = string.Empty;
        NewProviderIpv6PreferredBox.Text = string.Empty;
        NewProviderIpv6AlternateBox.Text = string.Empty;
        NewProviderTemplateBox.Text = string.Empty;
        ShowAddProviderMessage($"{validationResult.Profile.DisplayName} was added. Nothing was changed in Windows.");
    }

    /// <summary>
    /// When the DNS server address just entered belongs to a well-known provider, fills in
    /// the empty fields of the form with that provider's details.
    /// </summary>
    private void OnNewProviderAddressLostFocus(object sender, RoutedEventArgs routedEventArguments)
    {
        string enteredText = ((TextBox)sender).Text.Trim();
        if (!IsNewSinceLastLookedAt((TextBox)sender, enteredText))
        {
            return;
        }

        if (DnsProvider.BuiltIn.Where(DnsProfileValidator.IsOfferedByDnsGuardian)
            .Any(provider => provider.ServerAddresses.Any(serverAddress => serverAddress.ToString() == enteredText)))
        {
            ShowAddProviderMessage("That is a Quad9 server. Quad9 is already offered, with and without malware blocking: see Change DNS.");
            return;
        }

        FillInWellKnownProvider(DnsProfileValidator.FindWellKnownProviderForAddress(enteredText), "server");
    }

    /// <summary>The same, when the DNS over HTTPS address entered belongs to a well-known provider.</summary>
    private void OnNewProviderDnsOverHttpsAddressLostFocus(object sender, RoutedEventArgs routedEventArguments)
    {
        string enteredText = ((TextBox)sender).Text.Trim();
        if (!IsNewSinceLastLookedAt((TextBox)sender, enteredText))
        {
            return;
        }

        if (DnsProvider.BuiltIn.Where(DnsProfileValidator.IsOfferedByDnsGuardian)
            .Any(provider => string.Equals(enteredText, provider.DnsOverHttpsTemplate, StringComparison.OrdinalIgnoreCase)))
        {
            ShowAddProviderMessage("That is a Quad9 address. Quad9 is already offered, with and without malware blocking: see Change DNS.");
            return;
        }

        FillInWellKnownProvider(DnsProfileValidator.FindWellKnownProviderForDnsOverHttpsAddress(enteredText), "DNS over HTTPS address");
    }

    /// <summary>
    /// True when the field holds something other than the last time it lost the focus.
    /// </summary>
    /// <remarks>
    /// A field is looked at once per entry. Clicking Add provider also takes the focus from
    /// the field; looking again then put the earlier note back over the reason Add provider
    /// had just given for refusing (acceptance pre-check, Milestone 8 step b).
    /// </remarks>
    private bool IsNewSinceLastLookedAt(TextBox addressBox, string enteredText)
    {
        if (textLastLookedAtByAddressBox.TryGetValue(addressBox, out string? textLastLookedAt) && textLastLookedAt == enteredText)
        {
            return false;
        }

        textLastLookedAtByAddressBox[addressBox] = enteredText;
        return true;
    }

    /// <summary>
    /// Fills the empty fields of the form with a well-known provider's details. Nothing is
    /// added or changed until the user presses Add provider, and nothing the user typed is
    /// overwritten. No other provider is named in the form before the user has typed one
    /// of its details (owner decision).
    /// </summary>
    private void FillInWellKnownProvider(DnsProvider? wellKnownProvider, string whatWasEntered)
    {
        if (wellKnownProvider is null)
        {
            return;
        }

        List<string> ipv4Addresses = wellKnownProvider.ServerAddresses
            .Where(serverAddress => serverAddress.AddressFamily == AddressFamily.InterNetwork)
            .Select(serverAddress => serverAddress.ToString())
            .ToList();
        List<string> ipv6Addresses = wellKnownProvider.ServerAddresses
            .Where(serverAddress => serverAddress.AddressFamily == AddressFamily.InterNetworkV6)
            .Select(serverAddress => serverAddress.ToString())
            .ToList();

        FillAddressBoxes(NewProviderIpv4PreferredBox, NewProviderIpv4AlternateBox, ipv4Addresses);
        FillAddressBoxes(NewProviderIpv6PreferredBox, NewProviderIpv6AlternateBox, ipv6Addresses);
        FillWhenEmpty(NewProviderNameBox, wellKnownProvider.ProviderName);
        FillWhenEmpty(NewProviderTemplateBox, wellKnownProvider.DnsOverHttpsTemplate);

        ShowAddProviderMessage($"That {whatWasEntered} belongs to {wellKnownProvider.ProviderName}. The rest was filled in with the details {(wellKnownProvider.IsInWindowsKnownServerList ? $"Windows carries for {wellKnownProvider.ProviderName}" : $"{wellKnownProvider.ProviderName} publishes")}. Check them, then choose Add provider. DNS Guardian offers Quad9 and does not recommend other providers; see each provider's own privacy policy.");
    }

    /// <summary>Puts the provider's addresses the user has not entered into the boxes that are still empty.</summary>
    private static void FillAddressBoxes(TextBox preferredBox, TextBox alternateBox, List<string> providerAddresses)
    {
        List<string> addressesNotEntered = providerAddresses
            .Where(address => preferredBox.Text.Trim() != address && alternateBox.Text.Trim() != address)
            .ToList();

        foreach (TextBox addressBox in new[] { preferredBox, alternateBox })
        {
            if (string.IsNullOrWhiteSpace(addressBox.Text) && addressesNotEntered.Count > 0)
            {
                addressBox.Text = addressesNotEntered[0];
                addressesNotEntered.RemoveAt(0);
            }
        }
    }

    private static void FillWhenEmpty(TextBox textBox, string text)
    {
        if (string.IsNullOrWhiteSpace(textBox.Text))
        {
            textBox.Text = text;
        }
    }

    /// <summary>
    /// Removes a provider the user added: from the app's list, and from the elevated
    /// helper's list of confirmed providers when it is there. Never changes DNS settings.
    /// </summary>
    private async void OnRemoveProviderClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        string profileId = (string)((Button)sender).Tag;
        DnsProfile? removedProfile = userDnsProfiles.FirstOrDefault(profile => profile.ProfileId == profileId);
        if (removedProfile is null || isDnsChangeRunning || isForgettingConfirmedProviders)
        {
            return;
        }

        if (!await SwitchToQuad9IfInUseAsync(
            new List<DnsProfile> { removedProfile },
            $"Removing {removedProfile.DisplayName} would leave Windows set to a provider that is no longer in your list.",
            "Switch and remove"))
        {
            ShowAddProviderMessage($"{removedProfile.DisplayName} was not removed, because Windows is still set to use it.");
            return;
        }

        if (!TrySaveUserDnsProfiles(userDnsProfiles.Where(profile => profile.ProfileId != profileId).ToList()))
        {
            return;
        }

        AddProviderButton.Focus(FocusState.Programmatic);
        string removedMessage = $"{removedProfile.DisplayName} was removed from this list. No DNS setting was changed.";

        // A confirmed provider's servers can be set again with the Windows prompt alone, so
        // removing the provider must remove the confirmation too. Only the elevated helper
        // can do that. When the list cannot be read, the helper is asked to make sure.
        IReadOnlyList<DnsProfile>? confirmedProfiles = confirmedProviderFile.TryLoad();
        if (confirmedProfiles is not null && !confirmedProfiles.Any(confirmedProfile => confirmedProfile.HasSameServersAs(removedProfile)))
        {
            ShowAddProviderMessage(removedMessage);
            return;
        }

        isForgettingConfirmedProviders = true;
        ShowAddProviderMessage($"{removedMessage} Its servers were confirmed on this PC earlier. Approve the Windows prompt to remove that confirmation too.");

        try
        {
            ElevatedHelperRequest request = new(
                ElevatedHelperProtocolConstants.CurrentProtocolVersion,
                Guid.NewGuid(),
                ElevatedHelperOperation.ForgetConfirmedDnsProvider,
                ProfileId: removedProfile.ProfileId,
                UserProfile: ElevatedHelperUserProfile.FromProfile(removedProfile));

            // A provider saved by an older build can have a name today's rules refuse. The
            // helper would refuse it as well, so no prompt is shown for it.
            bool wasForgotten = false;
            if (ElevatedHelperRequestValidator.TryReadUserProfile(request) is not null)
            {
                ElevatedHelperLaunchResult launchResult = await elevatedHelperLauncher.RunAsync(request, decideWhetherToKeepAsync: null);
                wasForgotten = launchResult.Response?.Outcome == ElevatedHelperOutcome.Succeeded;
            }

            ShowAddProviderMessage(wasForgotten
                ? $"{removedMessage} Its confirmation was removed too: DNS Guardian will ask again if these servers are ever added and used."
                : $"{removedMessage} Its confirmation was not removed, so these servers could be set again without the confirmation window. To remove it, choose Forget confirmed providers.");
        }
        catch (Exception unexpectedException) when (unexpectedException is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // An event handler must not let an exception escape: it would end the app.
            ShowAddProviderMessage($"{removedMessage} Its confirmation was not removed. To remove it, choose Forget confirmed providers.");
        }
        finally
        {
            isForgettingConfirmedProviders = false;
        }
    }

    /// <summary>
    /// Saves the list, shows it, and checks DNS again so that the state names the right
    /// provider. Adding or removing a provider never changes DNS settings.
    /// </summary>
    private bool TrySaveUserDnsProfiles(List<DnsProfile> newUserDnsProfiles)
    {
        try
        {
            userDnsProfileStore.Save(newUserDnsProfiles);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowAddProviderMessage("The list of providers could not be saved, so nothing was changed.");
            return false;
        }

        userDnsProfiles = newUserDnsProfiles;
        recognizedProviders = DnsProfile.GetRecognizedProviders(userDnsProfiles);
        ShowProviders();
        observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        return true;
    }

    private void ShowExplanation(DnsExplanation explanation)
    {
        ExplanationMeaningText.Text = explanation.WhatThisMeans;
        ExplanationProviderText.Text = explanation.WhoAnswersYourLookups;
        ExplanationReasonsText.Text = string.Join(Environment.NewLine, explanation.Reasons);
        ExplanationReasonsPanel.Visibility = explanation.Reasons.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ExplanationSuggestionsText.Text = string.Join(Environment.NewLine + Environment.NewLine, explanation.WhatYouCanDo);
        ExplanationTechnicalDetailsText.Text = string.Join(Environment.NewLine, explanation.TechnicalDetails);
    }

    private void OnExplainMyDnsClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        ExplanationPanel.Visibility = ExplainMyDnsButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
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
                Text = "Your lookups are encrypted and go to Quad9. What you lose compared with Use Quad9 (recommended): websites known to spread malware or steal passwords are no longer blocked. Choose this only when Quad9's blocking stops a website you are sure is safe. Use Quad9 (recommended) turns the blocking back on.",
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
        if (!await ConfirmChangeDespiteOrganizationOrVpnAsync(profile))
        {
            DnsChangeResultText.Text = "Nothing was changed.";
            DnsChangeDetailText.Text = string.Empty;
            return false;
        }

        DnsChangeResult? changeResult = await RunDnsChangeAsync(() => dnsChangeCoordinator.ApplyProfileAsync(profile));
        if (changeResult?.Outcome is not (DnsChangeOutcome.Completed or DnsChangeOutcome.NoChangeNeeded))
        {
            return false;
        }

        SavePreferences(appPreferences with { LastAppliedProfileId = profile.ProfileId });

        // Configured is not the same as verified (PRD section 21): Windows is read again and
        // the result is only reported as it stands there.
        DnsObservation observationAfterChange = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        string? verificationProblem = DnsChangeCoordinator.FindProfileVerificationProblem(observationAfterChange, profile);
        if (verificationProblem is not null)
        {
            DnsChangeResultText.Text = verificationProblem;
        }

        return true;
    }

    /// <summary>
    /// When Windows is set to one of the given providers the user added, asks whether to
    /// switch to Quad9 first, and does so through the normal change path when the user
    /// agrees. Returns true when the caller may go on: none of them is in use, or the
    /// switch to Quad9 succeeded.
    /// </summary>
    /// <remarks>
    /// Owner decision 74: a provider that is removed, or whose confirmation is forgotten,
    /// must not stay set in Windows without the user being told. The switch is the user's
    /// explicit choice in this dialog, and it is an ordinary change: Windows prompt, saved
    /// previous settings, rollback. Nothing is removed or forgotten when it does not succeed.
    /// </remarks>
    private async Task<bool> SwitchToQuad9IfInUseAsync(IReadOnlyList<DnsProfile> profilesBeingTakenAway, string whatIsBeingDone, string confirmButtonText)
    {
        DnsObservation currentObservation = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        DnsProfile? profileInUse = profilesBeingTakenAway.FirstOrDefault(profile => DnsChangeCoordinator.IsAnyConnectionSetToProfile(currentObservation, profile));
        if (profileInUse is null)
        {
            return true;
        }

        ContentDialog switchDialog = new()
        {
            XamlRoot = Content.XamlRoot,
            Title = $"Windows is using {profileInUse.DisplayName} now",
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                Text = $"{whatIsBeingDone} DNS Guardian first switches your DNS to Quad9 (recommended), so that your lookups stay encrypted with a provider DNS Guardian offers. Windows will ask for your approval, possibly more than once. If the switch to Quad9 does not succeed, nothing else is changed.",
            },
            PrimaryButtonText = confirmButtonText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };

        try
        {
            if (await switchDialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return false;
            }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another dialog is already open in this window. Nothing is changed.
            return false;
        }

        return await ApplyProfileChosenByUserAsync(DnsProfile.Quad9Secure);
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
        DnsChangeResult? changeResult = await RunDnsChangeAsync(dnsChangeCoordinator.RestorePreviousSettingsAsync);
        if (changeResult?.Outcome != DnsChangeOutcome.Completed)
        {
            return;
        }

        // Restoring can put a provider back as well as take one away. The provider now in
        // effect, if it is one from the list, is the one "last set through DNS Guardian":
        // otherwise exiting with "keep my DNS settings" unticked asked nothing after a
        // restore that brought Quad9 back (acceptance pre-check, Milestone 9 step f).
        DnsObservation observationAfterRestore = observationMonitor.ObserveNow(ObservationTrigger.UserRequested);
        DnsProfile? profileNowInEffect = DnsProfile.BuiltIn.Concat(userDnsProfiles)
            .FirstOrDefault(profile => DnsChangeCoordinator.FindProfileVerificationProblem(observationAfterRestore, profile) is null);
        if (appPreferences.LastAppliedProfileId != profileNowInEffect?.ProfileId)
        {
            SavePreferences(appPreferences with { LastAppliedProfileId = profileNowInEffect?.ProfileId });
        }
    }

    /// <summary>
    /// After the user deliberately went back to other settings, the provider they had set
    /// is no longer offered again at the next start.
    /// </summary>
    private void ForgetLastAppliedProfileAfter(DnsChangeResult? changeResult)
    {
        if (changeResult?.Outcome == DnsChangeOutcome.Completed && appPreferences.LastAppliedProfileId is not null)
        {
            SavePreferences(appPreferences with { LastAppliedProfileId = null });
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

        DnsChangeResult? changeResult = await RunDnsChangeAsync(dnsChangeCoordinator.UseAutomaticDnsAsync);
        ForgetLastAppliedProfileAfter(changeResult);
    }

    /// <summary>
    /// Runs one DNS change the user chose, shows its result, and reads Windows again so the
    /// status on the page is what Windows reports afterwards, whatever the helper said.
    /// </summary>
    /// <returns>The result, or null when the change could not be run at all.</returns>
    private async Task<DnsChangeResult?> RunDnsChangeAsync(Func<Task<DnsChangeResult>> runChangeAsync)
    {
        DnsChangeResult? changeResult = null;

        // The buttons are disabled while the change runs, which would throw the keyboard
        // focus onto whatever comes next on the page. It is put back afterwards.
        Control? controlWithFocus = FocusManager.GetFocusedElement(Content.XamlRoot) as Control;

        // The progress and the result are shown in this section. A change can start while
        // it is closed (from the offer bar or on exit), and would then report nowhere.
        ChangeDnsExpander.IsExpanded = true;

        SetDnsChangeButtonsEnabled(false);
        ReapplyOfferInfoBar.IsOpen = false;
        ShowDnsChangeProgress(
            "Waiting for your approval in the Windows prompt. For a provider you added, a second window may ask you to confirm its servers. After a change, DNS Guardian watches your connection for up to half a minute before it reports the result.",
            string.Empty);

        try
        {
            changeResult = await runChangeAsync();

            ShowDnsChangeProgress(
                changeResult.Message + (changeResult.Outcome == DnsChangeOutcome.Failed ? DescribeDataFolderProblem() : string.Empty),
                changeResult.TechnicalDetail is null ? string.Empty : "Technical detail: " + changeResult.TechnicalDetail);
            return changeResult;
        }
        catch (Exception unexpectedException) when (unexpectedException is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // An event handler must not let an exception escape: it would end the app.
            ShowDnsChangeProgress(
                "DNS Guardian could not confirm what happened. The status shown is what Windows reports now. If the Internet stops working, choose Restore previous settings or Use automatic DNS.",
                "Technical detail: " + unexpectedException.GetType().Name);
            return null;
        }
        finally
        {
            // The next observation shows where the change ended. What it differs in from
            // before the change is DNS Guardian's own doing only when the helper reported
            // that it changed the settings and left them changed.
            ownChangeFinishedAtUtc = TimeProvider.System.GetUtcNow();
            isNextObservationAfterOwnChange = changeResult?.Outcome is DnsChangeOutcome.Completed or DnsChangeOutcome.RollbackFailed;
            isAwaitingStateAfterOwnChange = isNextObservationAfterOwnChange;

            SetDnsChangeButtonsEnabled(true);

            // Back to the button the user pressed; if it is gone (the offer bar closes),
            // to the first button of this section.
            Control controlToFocus = controlWithFocus is { IsLoaded: true, IsEnabled: true, Visibility: Visibility.Visible }
                ? controlWithFocus
                : UseQuad9Button;
            controlToFocus.Focus(FocusState.Programmatic);

            // Shown and recorded at once rather than when the UI thread gets to it: after
            // "Use automatic DNS and exit" the app ends before it would, and the change
            // would then be found at the next start and reported as someone else's.
            ShowObservation(observationMonitor.ObserveNow(ObservationTrigger.UserRequested));
        }
    }

    private void SetDnsChangeButtonsEnabled(bool isEnabled)
    {
        isDnsChangeRunning = !isEnabled;
        foreach (Button useProviderButton in UserProviderButtonsPanel.Children.OfType<StackPanel>().SelectMany(panel => panel.Children.OfType<Button>()))
        {
            useProviderButton.IsEnabled = isEnabled;
        }

        UseQuad9Button.IsEnabled = isEnabled;
        UseQuad9WithoutMalwareBlockingButton.IsEnabled = isEnabled;
        RestorePreviousSettingsButton.IsEnabled = isEnabled;
        UseAutomaticDnsButton.IsEnabled = isEnabled;
    }

    /// <summary>
    /// Asks the elevated helper to empty its list of confirmed providers. Changes no DNS
    /// setting; afterwards each provider the user added is confirmed again before use.
    /// </summary>
    private async void OnForgetConfirmedProvidersClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        if (isDnsChangeRunning || isForgettingConfirmedProviders)
        {
            return;
        }

        if (!await SwitchToQuad9IfInUseAsync(
            userDnsProfiles,
            "Forgetting confirmed providers would leave Windows set to a provider that is no longer confirmed.",
            "Switch and forget"))
        {
            ShowForgetConfirmedProvidersResult("Confirmed providers were not forgotten, because Windows is still set to use one of them.");
            return;
        }

        isForgettingConfirmedProviders = true;
        ShowForgetConfirmedProvidersResult("Waiting for your approval in the Windows prompt.");

        try
        {
            ElevatedHelperRequest request = new(
                ElevatedHelperProtocolConstants.CurrentProtocolVersion,
                Guid.NewGuid(),
                ElevatedHelperOperation.ForgetConfirmedDnsProviders);

            ElevatedHelperLaunchResult launchResult = await elevatedHelperLauncher.RunAsync(request, decideWhetherToKeepAsync: null);

            ShowForgetConfirmedProvidersResult(launchResult.Response?.Outcome == ElevatedHelperOutcome.Succeeded
                ? "Confirmed providers were forgotten. DNS Guardian will ask you to confirm a provider you added the next time you use it. No DNS setting was changed."
                : $"Confirmed providers were not forgotten. Nothing was changed.{DescribeDataFolderProblem()} Technical detail: {launchResult.Status}; {launchResult.Response?.Detail ?? launchResult.Detail}");
        }
        catch (Exception unexpectedException) when (unexpectedException is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // An event handler must not let an exception escape: it would end the app.
            ShowForgetConfirmedProvidersResult($"Confirmed providers were not forgotten. Nothing was changed. Technical detail: {unexpectedException.GetType().Name}.");
        }
        finally
        {
            isForgettingConfirmedProviders = false;
        }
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

    private void ShowForgetConfirmedProvidersResult(string message)
    {
        ForgetConfirmedProvidersResultText.Text = message;
        AnnounceToScreenReader(ForgetConfirmedProvidersResultText, message, "DnsGuardianForgetConfirmedProviders");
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
            StartupTaskState.Enabled => "On. DNS Guardian will start in the notification area when you sign in.",
            StartupTaskState.Disabled => "Off. DNS Guardian starts only when you open it.",

            // Windows does not let an app undo a choice made in Task Manager or Windows
            // Settings, so the switch is disabled and the user is told where to go.
            StartupTaskState.DisabledByUser => "Off. This was turned off in Task Manager or Windows Settings. Windows only lets it be turned back on there: open Task Manager > Startup apps, or Settings > Apps > Startup, and enable DNS Guardian.",
            StartupTaskState.DisabledByPolicy => "Off. Your organization does not allow apps to start with Windows.",
            StartupTaskState.EnabledByPolicy => "On. Your organization requires this, so it cannot be turned off here.",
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
public sealed record UserNotification(string Title, string Message, bool IsWarning);
