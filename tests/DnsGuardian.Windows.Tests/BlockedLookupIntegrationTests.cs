using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using DnsGuardian.Core.BlockedLookups;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Windows.BlockedLookups;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The listener and the follow-up question against the real Windows. Each test skips
/// itself where its conditions are not met, and none changes a setting: a tracing
/// session is started and stopped again, and names are looked up.
/// </summary>
/// <remarks>
/// Whether a process may listen depends on the account: administrators (elevated),
/// services and members of Performance Log Users may by default; anyone else only with
/// the permission DNS Guardian's helper gives. So the first test runs only for an
/// ordinary account, and the others only where listening is possible.
/// </remarks>
public sealed class BlockedLookupIntegrationTests
{
    // A session of the tests' own, so that running them never stops the session of a
    // DNS Guardian that is installed and listening on the same PC.
    private static readonly Guid TestSessionIdentifier = new("0c6f3c1e-5a0b-4a6e-9a52-6d1c0b7e4f21");
    private const string TestSessionName = "AppThrive DNS Guardian blocked-lookup notifications (automated test)";

    private static CancellationToken TestCancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public void ReadsOnlyAFailedLookup_FromTheEventsData_AndChecksEveryLength()
    {
        byte[] noSuchName = BuildQueryCompletedData("typo.example", queryType: 28, queryStatus: 9003);
        FailedLookup failedLookup = QueryCompletedEvent.TryReadFailedLookup(noSuchName, processId: 321, DateTimeOffset.UnixEpoch)!;

        Assert.Equal(new FailedLookup(DateTimeOffset.UnixEpoch, "typo.example", 28, 321), failedLookup);

        // Success (0), "no data" (9501), a server failure (9002), a timeout (1460): not "no such name".
        foreach (uint otherStatus in (uint[])[0, 9501, 9002, 1460])
        {
            Assert.Null(QueryCompletedEvent.TryReadFailedLookup(BuildQueryCompletedData("www.example.com", 1, otherStatus), 321, DateTimeOffset.UnixEpoch));
        }

        // Cut anywhere, with no end of the name, with an empty or an overlong name: nothing, and no exception.
        for (int length = 0; length < noSuchName.Length - 2; length++)
        {
            Assert.Null(QueryCompletedEvent.TryReadFailedLookup(noSuchName.AsSpan(0, length), 321, DateTimeOffset.UnixEpoch));
        }

        Assert.Null(QueryCompletedEvent.TryReadFailedLookup(BuildQueryCompletedData(string.Empty, 1, 9003), 321, DateTimeOffset.UnixEpoch));
        Assert.Null(QueryCompletedEvent.TryReadFailedLookup(BuildQueryCompletedData(new string('a', 300), 1, 9003), 321, DateTimeOffset.UnixEpoch));
        Assert.Null(QueryCompletedEvent.TryReadFailedLookup(System.Text.Encoding.Unicode.GetBytes("never ends"), 321, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void WithoutThePermission_ListeningIsRefused()
    {
        if (CanListenByDefault())
        {
            Assert.Skip("This account may read tracing events by default (an administrator, or a member of Performance Log Users).");
        }

        using DnsLookupEventListener? listener = DnsLookupEventListener.TryStart(_ => { }, TestSessionIdentifier, TestSessionName, out LookupEventListening result);
        if (result == LookupEventListening.Listening)
        {
            Assert.Skip("DNS Guardian's permission is in place for this account.");
        }

        Assert.Null(listener);
        Assert.Equal(LookupEventListening.RefusedByWindows, result);
    }

    [Fact]
    public async Task ALookupThatEndsInNoSuchName_IsSeen_AndIsNotTakenForABlock()
    {
        ConcurrentQueue<FailedLookup> seen = new();
        using DnsLookupEventListener? listener = DnsLookupEventListener.TryStart(seen.Enqueue, TestSessionIdentifier, TestSessionName, out LookupEventListening result);
        if (listener is null)
        {
            Assert.Skip($"Listening is not possible here ({result}).");
        }

        // ".invalid" is reserved for names that never exist (RFC 2606). Windows is asked
        // directly: .NET itself answers "not found" for such a name without a lookup
        // (seen with .NET 11 on 2026-12-11), and then there is no event to see.
        FailedLookup? failedLookup = await LookUpUntilSeenAsync(
            seen,
            () => $"dnsguardian-test-{Guid.NewGuid():N}.invalid",
            name => Assert.Equal(NameDoesNotExist, DnsQuery_W(name, queryType: 1, options: 0, IntPtr.Zero, out _, IntPtr.Zero)));

        Assert.NotNull(failedLookup);
        Assert.Equal((uint)Environment.ProcessId, failedLookup.ProcessId);
        Assert.NotNull(listener.ReadLostEventCount());
        Assert.True(listener.IsRunning);

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100) || !WindowsBlockFollowUpQuery.IsSupported)
        {
            return;
        }

        // The lookup was this test's own, so no process is named as DNS Guardian's.
        BlockedLookupWatcher watcher = new(new WindowsBlockFollowUpQuery(), WindowsDnsSearchSuffixes.Read, new HashSet<uint>(), BlockedLookupWatcherLimits.Default);
        Assert.Null(await watcher.HandleAsync(failedLookup, DateTimeOffset.UtcNow, TestCancellationToken));
        Assert.Equal(1, watcher.FollowUpQuestionsSent);
    }

    [Fact]
    public async Task OnQuad9WithMalwareBlocking_ItsTestName_IsSeenAndConfirmedAsBlocked()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
        {
            Assert.Skip("This Windows has no DnsQueryRaw.");
            return;
        }

        if (!WindowsBlockFollowUpQuery.IsSupported)
        {
            Assert.Skip("This Windows has no DnsQueryRaw.");
        }

        if (!IsEveryDnsServerQuad9WithBlocking())
        {
            Assert.Skip("This PC does not send its lookups to Quad9 with malware blocking.");
        }

        ConcurrentQueue<FailedLookup> seen = new();
        using DnsLookupEventListener? listener = DnsLookupEventListener.TryStart(seen.Enqueue, TestSessionIdentifier, TestSessionName, out LookupEventListening result);
        if (listener is null)
        {
            Assert.Skip($"Listening is not possible here ({result}).");
        }

        // Quad9's own test name: blocked by its blocking service, harmless. Windows'
        // cache is passed by (option 8), so that every try is a lookup of its own.
        const string TestName = "isitblocked.org";
        FailedLookup? failedLookup = await LookUpUntilSeenAsync(
            seen,
            () => TestName,
            name =>
            {
                if (DnsQuery_W(name, queryType: 1, options: BypassCache, IntPtr.Zero, out _, IntPtr.Zero) == 0)
                {
                    Assert.Skip("The test name resolved: lookups do not reach Quad9's blocking service from here.");
                }
            });
        Assert.NotNull(failedLookup);

        WindowsBlockFollowUpQuery followUpQuery = new();
        BlockedLookupWatcher watcher = new(followUpQuery, WindowsDnsSearchSuffixes.Read, new HashSet<uint>(), BlockedLookupWatcherLimits.Default);
        ConfirmedBlock? block = await watcher.HandleAsync(failedLookup, DateTimeOffset.UtcNow, TestCancellationToken);

        Assert.NotNull(block);
        Assert.Equal(TestName, block.Name);
        Assert.Equal(BlockAnnouncement.ShowNew, block.Decision.Announcement);
        Assert.NotNull(followUpQuery.LastProtocol);
    }

    /// <summary>DNS_ERROR_RCODE_NAME_ERROR: the name does not exist.</summary>
    private const int NameDoesNotExist = 9003;

    /// <summary>Windows' ordinary lookup function, as programs call it. No records are returned for a name that does not exist.</summary>
    [System.Runtime.InteropServices.DllImport("dnsapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern int DnsQuery_W(string name, ushort queryType, uint options, IntPtr extra, out IntPtr results, IntPtr reserved);

    /// <summary>DNS_QUERY_BYPASS_CACHE.</summary>
    private const uint BypassCache = 8;

    /// <summary>
    /// Looks a name up and waits for its event, several times if need be. Switching a
    /// provider on reaches the programs that write its events a moment after the call
    /// returns, so the very first lookup after a start can go unseen. That moment does
    /// not matter to the app; it would make a test fail now and then.
    /// </summary>
    private static async Task<FailedLookup?> LookUpUntilSeenAsync(ConcurrentQueue<FailedLookup> seen, Func<string> chooseName, Action<string> lookUp)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            string name = chooseName();
            lookUp(name);
            FailedLookup? found = await WaitForAsync(seen, name);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static async Task<FailedLookup?> WaitForAsync(ConcurrentQueue<FailedLookup> seen, string name)
    {
        // The session hands events over when a buffer fills or once a second.
        for (int attempt = 0; attempt < 25; attempt++)
        {
            FailedLookup? found = seen.FirstOrDefault(lookup => lookup.QueryName.TrimEnd('.').Equals(name, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                return found;
            }

            await Task.Delay(100, TestCancellationToken);
        }

        return null;
    }

    private static bool CanListenByDefault()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        WindowsPrincipal principal = new(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator)
            || principal.IsInRole(new SecurityIdentifier(WellKnownSidType.BuiltinPerformanceLoggingUsersSid, null));
    }

    private static bool IsEveryDnsServerQuad9WithBlocking()
    {
        List<IPAddress> servers = NetworkInterface.GetAllNetworkInterfaces()
            .Where(networkInterface => networkInterface.OperationalStatus == OperationalStatus.Up
                && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback
                && networkInterface.GetIPProperties().GatewayAddresses.Count > 0)
            .SelectMany(networkInterface => networkInterface.GetIPProperties().DnsAddresses)
            .Where(address => !address.IsIPv6SiteLocal) // Windows' placeholders where no IPv6 DNS server is set
            .ToList();
        return servers.Count > 0 && servers.All(server => DnsProfile.Quad9Secure.AllResolvers.Contains(server));
    }

    /// <summary>The data of event 3008 as Windows lays it out: name, type, options, status, results.</summary>
    private static byte[] BuildQueryCompletedData(string queryName, uint queryType, uint queryStatus)
    {
        using MemoryStream data = new();
        using BinaryWriter writer = new(data, System.Text.Encoding.Unicode);
        writer.Write(System.Text.Encoding.Unicode.GetBytes(queryName + '\0'));
        writer.Write(queryType);
        writer.Write(0x0000000040026000UL);
        writer.Write(queryStatus);
        writer.Write(System.Text.Encoding.Unicode.GetBytes("\0"));
        writer.Flush();
        return data.ToArray();
    }
}
