using System.Globalization;
using System.Text;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Windows.Connectivity;
using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.ElevatedHelper;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel;

namespace DnsGuardian.App;

/// <summary>
/// Milestone 0 diagnostics window. Shows what the platform spikes observe on this machine.
/// Closing the window hides it; the app keeps running in the notification area.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The monitors live as long as the window and are disposed in CloseForExit. A XAML Window is closed, not disposed.")]
public sealed partial class MainWindow : Window
{
    private const string StartupTaskIdentifier = "DnsGuardianStartup";

    private readonly WindowsConnectivityMonitor windowsConnectivityMonitor = new();
    private readonly WindowsDnsConfigurationChangeNotifier dnsConfigurationChangeNotifier = new();
    private readonly ElevatedHelperLauncher elevatedHelperLauncher = new();

    private int windowsNetworkStatusChangeCount;
    private int dnsConfigurationChangeSignalCount;
    private bool isExiting;

    /// <summary>Creates the window and starts observing. Nothing is changed on the system.</summary>
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.Closing += OnWindowClosing;

        // Both notifications arrive on background threads; the UI is updated on its own thread.
        // Each notification only triggers a fresh read. Nothing is ever changed in response.
        windowsConnectivityMonitor.WindowsNetworkStatusChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            windowsNetworkStatusChangeCount++;
            RefreshObservedState();
        });
        dnsConfigurationChangeNotifier.DnsConfigurationMayHaveChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            dnsConfigurationChangeSignalCount++;
            RefreshObservedState();
        });

        BuildInformationText.Text = DescribeBuild();
        RefreshObservedState();
        _ = RefreshStartupTaskStateAsync();
    }

    /// <summary>Shows the window (it may be hidden in the tray) and brings it to the front.</summary>
    public void ShowAndBringToFront()
    {
        AppWindow.Show();
        Activate();
    }

    /// <summary>Really closes the window. Used only when the user chooses Exit.</summary>
    public void CloseForExit()
    {
        isExiting = true;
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

    private void OnReadAgainClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        RefreshObservedState();
    }

    private void RefreshObservedState()
    {
        WindowsConnectivityState connectivityState = windowsConnectivityMonitor.ReadCurrentConnectivityState();
        WindowsConnectivityText.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"{connectivityState.ConnectivityLevel} (normal Internet access: {(connectivityState.HasNormalInternetAccess ? "yes" : "no")}), read at {connectivityState.ObservedAtUtc.ToLocalTime():T}");

        ChangeNotificationText.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"Windows network status changes: {windowsNetworkStatusChangeCount}. DNS configuration change signals: {dnsConfigurationChangeSignalCount} (watching {dnsConfigurationChangeNotifier.WatchedKeyCount} registry keys{(dnsConfigurationChangeNotifier.HasLostNotifications ? "; WARNING: some change notifications were lost" : string.Empty)}).");

        AdapterConfigurationText.Text = DescribeAdapters(NetworkAdapterDnsReader.ReadAllAdapters());
    }

    private static string DescribeAdapters(IReadOnlyList<NetworkAdapterDnsConfiguration> adapters)
    {
        StringBuilder description = new();

        // Adapters that are up come first; they are the ones a reader cares about.
        foreach (NetworkAdapterDnsConfiguration adapter in adapters.OrderByDescending(adapter => adapter.IsOperational))
        {
            description.AppendLine(CultureInfo.CurrentCulture, $"{adapter.AdapterDisplayName}  [{adapter.AdapterTypeName}, {(adapter.IsOperational ? "up" : "down")}]");
            description.AppendLine(CultureInfo.CurrentCulture, $"  {adapter.AdapterDescription}");
            description.AppendLine(CultureInfo.CurrentCulture, $"  Adapter ID: {adapter.AdapterId}");
            description.AppendLine(CultureInfo.CurrentCulture, $"  IPv4 DNS ({adapter.Ipv4DnsServerSource}): {JoinOrNone(adapter.EffectiveIpv4DnsServers)}");
            description.AppendLine(CultureInfo.CurrentCulture, $"  IPv6 DNS ({adapter.Ipv6DnsServerSource}): {JoinOrNone(adapter.EffectiveIpv6DnsServers)}");

            foreach (DnsOverHttpsServerSetting dnsOverHttpsSetting in adapter.DnsOverHttpsServerSettings)
            {
                string templateDescription = dnsOverHttpsSetting.UsesWindowsKnownServerTemplate
                    ? "template from the Windows known-server list"
                    : dnsOverHttpsSetting.DnsOverHttpsTemplate ?? "no template";
                string fallbackDescription = dnsOverHttpsSetting.AllowsFallbackToPlaintext
                    ? "unencrypted fallback allowed"
                    : "unencrypted fallback not allowed";
                description.AppendLine(CultureInfo.CurrentCulture, $"  DNS over HTTPS configured for {dnsOverHttpsSetting.ServerAddress}: {templateDescription}; {fallbackDescription}");
            }

            description.AppendLine();
        }

        return description.ToString();
    }

    private static string JoinOrNone<TItem>(IReadOnlyList<TItem> items)
    {
        return items.Count == 0 ? "none" : string.Join(", ", items);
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

            ElevatedHelperLaunchResult launchResult = await elevatedHelperLauncher.RunSingleRequestAsync(request, CancellationToken.None);

            ElevatedHelperResultText.Text = launchResult.Response is null
                ? $"{launchResult.Status}: {launchResult.Detail}"
                : $"{launchResult.Status}: outcome {launchResult.Response.Outcome}, helper elevated: {(launchResult.Response.IsHelperProcessElevated ? "yes" : "no")}. {launchResult.Response.Detail}";
        }
        catch (Exception unexpectedException) when (unexpectedException is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // An event handler must not let an exception escape: it would end the app.
            ElevatedHelperResultText.Text = $"The check could not be completed: {unexpectedException.GetType().Name}.";
        }
        finally
        {
            CheckElevatedHelperButton.IsEnabled = true;
        }
    }

    private async void OnEnableStartupTaskClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        StartupTask? startupTask = await TryGetStartupTaskAsync();
        if (startupTask is not null)
        {
            await startupTask.RequestEnableAsync();
        }

        await RefreshStartupTaskStateAsync();
    }

    private async void OnDisableStartupTaskClicked(object sender, RoutedEventArgs routedEventArguments)
    {
        StartupTask? startupTask = await TryGetStartupTaskAsync();
        startupTask?.Disable();
        await RefreshStartupTaskStateAsync();
    }

    private async Task RefreshStartupTaskStateAsync()
    {
        StartupTask? startupTask = await TryGetStartupTaskAsync();

        EnableStartupTaskButton.IsEnabled = startupTask is not null;
        DisableStartupTaskButton.IsEnabled = startupTask is not null;
        StartupTaskStateText.Text = startupTask is null
            ? "Unavailable: start with Windows needs an installed package."
            : $"Windows reports: {startupTask.State}";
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
