using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.Interop;
using Microsoft.Win32;
using Xunit;

namespace DnsGuardian.Windows.Tests;

public sealed class DnsConfigurationChangeNotificationTests
{
    private static readonly TimeSpan NotificationTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void DnsConfigurationKeys_CanBeWatchedWithoutChangingThem()
    {
        using WindowsDnsConfigurationChangeNotifier notifier = new();

        // IPv4 configuration always exists, so at least that key must be watchable.
        Assert.InRange(notifier.WatchedKeyCount, 1, WindowsDnsConfigurationChangeNotifier.WatchedRegistryKeyPaths.Count);
    }

    [Fact]
    public void ChangeBeneathAWatchedKey_RaisesANotificationEveryTime()
    {
        // The watcher mechanism is exercised on a private per-user test key so that the test
        // never touches real network configuration.
        string testKeyPath = $@"Software\DnsGuardian.Tests\{Guid.NewGuid():N}";
        try
        {
            using RegistryKey writableTestKey = Registry.CurrentUser.CreateSubKey(testKeyPath);
            using SemaphoreSlim notificationReceived = new(0);
            using RegistryKeyChangeWatcher watcher = new(Registry.CurrentUser.OpenSubKey(testKeyPath, writable: false)!);
            watcher.Changed += (_, _) => notificationReceived.Release();

            writableTestKey.SetValue("NameServer", "first");
            Assert.True(notificationReceived.Wait(NotificationTimeout, TestContext.Current.CancellationToken), "The first change was not reported.");

            // A second change proves the notification is renewed after it fires.
            using RegistryKey nestedKey = writableTestKey.CreateSubKey("Nested");
            Assert.True(notificationReceived.Wait(NotificationTimeout, TestContext.Current.CancellationToken), "The second change was not reported.");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(testKeyPath, throwOnMissingSubKey: false);
        }
    }
}
