using System.Security.Principal;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.ElevatedHelper;
using DnsGuardian.Windows.BlockedLookups;
using DnsGuardian.Windows.Security;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The permission to read DNS lookup events, as the elevated helper gives and takes it.
/// Windows is replaced by a stand-in, so that no test needs administrator rights or
/// changes this PC. The rules these tests protect: the permission is for the person
/// Windows names and for no one the caller names; exactly two entries with fixed rights;
/// taking it away leaves nothing; another person's permission on the same PC survives;
/// permissions somebody else set are never touched; and every failure says what state
/// things are in.
/// </summary>
public sealed class DnsLookupEventAccessTests
{
    private static readonly SecurityIdentifier Alex = new("S-1-5-21-1111111111-2222222222-3333333333-1001");
    private static readonly SecurityIdentifier Sam = new("S-1-5-21-1111111111-2222222222-3333333333-1002");
    private static readonly HelperSafetyFacts SafeElevatedHelper = new(IsProcessElevated: true, IsCompiledAheadOfTime: true, IsRunningFromProtectedFolder: true);

    private readonly FakeEventTracingPermissions windows = new();
    private List<SecurityIdentifier>? accountsNoted = [];
    private bool canSaveNote = true;
    private SecurityIdentifier? signedInUser = Alex;

    private DnsLookupEventAccess CreateAccess()
    {
        return new DnsLookupEventAccess(
            windows,
            () => signedInUser,
            () => accountsNoted,
            accounts =>
            {
                if (canSaveNote)
                {
                    accountsNoted = [.. accounts];
                }

                return canSaveNote;
            });
    }

    [Fact]
    public void Allowing_AddsOneEntryOnTheSessionAndOneOnTheProvider_ForThePersonSignedIn()
    {
        DnsLookupEventAccessResult result = CreateAccess().Allow();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Equal(
            [
                $"{DnsLookupEventTracing.SessionIdentifier}: {Alex} 0x4A1",
                $"{DnsLookupEventTracing.DnsClientProviderIdentifier}: {Alex} 0x80",
            ],
            windows.DescribeEntries());
        Assert.Equal([Alex], accountsNoted);
        Assert.DoesNotContain(Alex.Value, result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRights_AreTheFourOnTheSessionAndTheOneOnTheProvider_FoundByTrial()
    {
        // Query (0x1), start for live reading (0x20), switch providers on (0x80), read live (0x400).
        Assert.Equal(0x4A1u, DnsLookupEventAccess.RightsOnTheSession);
        Assert.Equal(0x80u, DnsLookupEventAccess.RightsOnTheProvider);
    }

    [Fact]
    public void AllowingTwice_ChangesNothingTheSecondTime()
    {
        CreateAccess().Allow();
        int writesAfterTheFirst = windows.WriteCount;

        DnsLookupEventAccessResult second = CreateAccess().Allow();

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, second.Outcome);
        Assert.Equal(writesAfterTheFirst, windows.WriteCount);
        Assert.Equal(2, windows.DescribeEntries().Count);
    }

    [Fact]
    public void StopAllowing_RemovesBothEntries_TheNote_AndStopsTheSession()
    {
        CreateAccess().Allow();

        DnsLookupEventAccessResult result = CreateAccess().StopAllowing();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Equal("The permission was taken away and nothing of it is left in Windows. No DNS setting was changed.", result.Detail);
        Assert.Empty(windows.DescribeEntries());
        Assert.Empty(accountsNoted!);
        Assert.Equal(1, windows.SessionStopCount);
    }

    [Fact]
    public void StopAllowing_WhenNothingIsInPlace_ChangesNothing()
    {
        DnsLookupEventAccessResult result = CreateAccess().StopAllowing();

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, result.Outcome);
        Assert.Equal(0, windows.WriteCount);
    }

    [Fact]
    public void ASecondPersonOfTheSamePc_GetsTheirOwnEntries_AndKeepsThemWhenTheFirstSwitchesOff()
    {
        CreateAccess().Allow();
        signedInUser = Sam;
        CreateAccess().Allow();

        Assert.Equal(4, windows.DescribeEntries().Count);
        Assert.Equal([Alex, Sam], accountsNoted);

        signedInUser = Alex;
        DnsLookupEventAccessResult result = CreateAccess().StopAllowing();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Equal(
            [
                $"{DnsLookupEventTracing.SessionIdentifier}: {Sam} 0x4A1",
                $"{DnsLookupEventTracing.DnsClientProviderIdentifier}: {Sam} 0x80",
            ],
            windows.DescribeEntries());
        Assert.Equal([Sam], accountsNoted);

        // Sam's session may be running: it is not stopped for Alex's sake.
        Assert.Equal(0, windows.SessionStopCount);
    }

    [Fact]
    public void WhenWindowsNamesNoOne_NothingIsChanged()
    {
        signedInUser = null;

        Assert.Equal(ElevatedHelperOutcome.Failed, CreateAccess().Allow().Outcome);
        Assert.Equal(ElevatedHelperOutcome.Failed, CreateAccess().StopAllowing().Outcome);
        Assert.Equal(0, windows.WriteCount);
    }

    [Fact]
    public void WhenTheNoteCannotBeTrusted_NothingIsChanged()
    {
        accountsNoted = null;

        Assert.Equal(ElevatedHelperOutcome.Failed, CreateAccess().Allow().Outcome);
        Assert.Equal(ElevatedHelperOutcome.Failed, CreateAccess().StopAllowing().Outcome);
        Assert.Equal(0, windows.WriteCount);
    }

    [Fact]
    public void WhenTheNoteCannotBeWritten_NothingIsGiven()
    {
        canSaveNote = false;

        DnsLookupEventAccessResult result = CreateAccess().Allow();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Empty(windows.DescribeEntries());
    }

    [Fact]
    public void PermissionsSomethingElseSetOnWindowsDnsEvents_AreLeftAlone()
    {
        windows.AddForeignEntry(DnsLookupEventTracing.DnsClientProviderIdentifier);

        DnsLookupEventAccessResult result = CreateAccess().Allow();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.StartsWith("Windows already holds permissions for its DNS events that something other than DNS Guardian set.", result.Detail, StringComparison.Ordinal);
        Assert.Equal(0, windows.WriteCount);
        Assert.Equal([$"{DnsLookupEventTracing.DnsClientProviderIdentifier}: somebody else's"], windows.DescribeEntries());
    }

    [Fact]
    public void WhenWindowsRefusesTheSecondEntry_TheFirstIsTakenBack()
    {
        windows.RefuseEntriesOn = DnsLookupEventTracing.DnsClientProviderIdentifier;

        DnsLookupEventAccessResult result = CreateAccess().Allow();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Equal("Windows refused to record the permission (error 5). Nothing of it was left in place.", result.Detail);
        Assert.Empty(windows.DescribeEntries());
        Assert.Empty(accountsNoted!);
    }

    [Fact]
    public void EntriesLeftWithoutANote_AreReplaced_AndCanBeTakenAway()
    {
        // The app was uninstalled with the feature on and the note was lost: both entries are there.
        CreateAccess().Allow();
        accountsNoted = [];

        Assert.Equal(ElevatedHelperOutcome.Succeeded, CreateAccess().Allow().Outcome);
        Assert.Equal(2, windows.DescribeEntries().Count);

        accountsNoted = [];
        Assert.Equal(ElevatedHelperOutcome.Succeeded, CreateAccess().StopAllowing().Outcome);
        Assert.Empty(windows.DescribeEntries());
    }

    [Fact]
    public void WhenAnEntryCannotBeRemoved_SwitchingOffSaysSo()
    {
        CreateAccess().Allow();
        windows.RefuseRemoval = true;

        DnsLookupEventAccessResult result = CreateAccess().StopAllowing();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.StartsWith("Windows did not remove the permission completely", result.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("S-1-5-21-1111111111-2222222222-3333333333-1001", true)]  // an account of this PC or a domain
    [InlineData("S-1-12-1-1111111111-2222222222-3333333333-4444444444", true)] // an account of Microsoft Entra ID
    [InlineData("S-1-1-0", false)]        // Everyone
    [InlineData("S-1-5-32-545", false)]   // Users
    [InlineData("S-1-5-11", false)]       // Authenticated Users
    [InlineData("S-1-5-18", false)]       // Local System
    [InlineData("S-1-5-32-544", false)]   // Administrators
    public void OnlyAPersonsAccount_CanBeGivenThePermission(string identifier, bool isAPersonsAccount)
    {
        Assert.Equal(isAPersonsAccount, SignedInUserOfThisSession.IsAPersonsAccount(new SecurityIdentifier(identifier)));
    }

    [Fact]
    public void TheSignedInUser_IsFoundFromWindows_AndIsTheAccountTheseTestsRunAs()
    {
        // Run by a person or by the build's account in its own session: Windows names
        // that account. In a session without a signed-in person there is nothing to compare.
        SecurityIdentifier? found = SignedInUserOfThisSession.TryFind();
        if (found is null)
        {
            Assert.Skip("This session has no signed-in person.");
        }

        using WindowsIdentity thisProcess = WindowsIdentity.GetCurrent();
        Assert.Equal(thisProcess.User, found);
    }

    [Theory]
    [InlineData(ElevatedHelperOperation.AllowReadingDnsLookupEvents, 2)]
    [InlineData(ElevatedHelperOperation.StopAllowingReadingDnsLookupEvents, 0)]
    public void TheHelper_PerformsTheTwoOperations_WithNothingFromTheRequest(ElevatedHelperOperation operation, int expectedEntryCount)
    {
        if (operation == ElevatedHelperOperation.StopAllowingReadingDnsLookupEvents)
        {
            CreateAccess().Allow();
        }

        ElevatedHelperRequest request = new(ElevatedHelperProtocolConstants.CurrentProtocolVersion, Guid.NewGuid(), operation);
        PrivilegedDnsChangeResult result = ElevatedHelperSession.HandleFirstRequest(request, SafeElevatedHelper, new PrivilegedDnsChanger(new FakePrivilegedDnsEnvironment()), CreateAccess());

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Equal(expectedEntryCount, windows.DescribeEntries().Count);
    }

    [Fact]
    public void TheHelper_RefusesTheTwoOperations_WhenNotElevated_OrNotTheProtectedCopy_OrGivenAProfile()
    {
        PrivilegedDnsChanger dnsChanger = new(new FakePrivilegedDnsEnvironment());
        foreach (ElevatedHelperOperation operation in (ElevatedHelperOperation[])[ElevatedHelperOperation.AllowReadingDnsLookupEvents, ElevatedHelperOperation.StopAllowingReadingDnsLookupEvents])
        {
            ElevatedHelperRequest request = new(ElevatedHelperProtocolConstants.CurrentProtocolVersion, Guid.NewGuid(), operation);

            Assert.Equal(ElevatedHelperOutcome.RejectedNotElevated, ElevatedHelperSession.HandleFirstRequest(request, SafeElevatedHelper with { IsProcessElevated = false }, dnsChanger, CreateAccess()).Outcome);
            Assert.Equal(ElevatedHelperOutcome.RejectedUnsafeHelper, ElevatedHelperSession.HandleFirstRequest(request, SafeElevatedHelper with { IsCompiledAheadOfTime = false }, dnsChanger, CreateAccess()).Outcome);
            Assert.Equal(ElevatedHelperOutcome.RejectedUnsafeHelper, ElevatedHelperSession.HandleFirstRequest(request, SafeElevatedHelper with { IsRunningFromProtectedFolder = false }, dnsChanger, CreateAccess()).Outcome);
            Assert.Equal(ElevatedHelperOutcome.RejectedInvalidRequest, ElevatedHelperSession.HandleFirstRequest(request with { ProfileId = "quad9-secure" }, SafeElevatedHelper, dnsChanger, CreateAccess()).Outcome);
        }

        Assert.Equal(0, windows.WriteCount);
    }

    /// <summary>
    /// For tests of the helper that are not about DNS lookup events: an access that
    /// names no one and so changes nothing, built on a stand-in for Windows that fails
    /// the test when it is reached. No test ever holds the real one.
    /// </summary>
    internal static DnsLookupEventAccess CreateAccessThatMustNotBeUsed()
    {
        return new DnsLookupEventAccess(new UnreachableEventTracingPermissions(), () => null, () => null, _ => false);
    }

    private sealed class UnreachableEventTracingPermissions : IEventTracingPermissions
    {
        public bool HasExplicitEntry(Guid identifier) => throw new InvalidOperationException("A test reached Windows' tracing permissions.");

        public uint Allow(Guid identifier, SecurityIdentifier account, uint rights) => throw new InvalidOperationException("A test reached Windows' tracing permissions.");

        public uint RemoveEntry(Guid identifier) => throw new InvalidOperationException("A test reached Windows' tracing permissions.");

        public void StopTracingSession() => throw new InvalidOperationException("A test reached Windows' tracing permissions.");
    }

    /// <summary>Windows' permissions of tracing identifiers, in memory.</summary>
    private sealed class FakeEventTracingPermissions : IEventTracingPermissions
    {
        private readonly Dictionary<Guid, List<string>> entries = [];

        public int WriteCount { get; private set; }

        public int SessionStopCount { get; private set; }

        public Guid? RefuseEntriesOn { get; set; }

        public bool RefuseRemoval { get; set; }

        public void AddForeignEntry(Guid identifier) => entries[identifier] = ["somebody else's"];

        public List<string> DescribeEntries() => entries.SelectMany(entry => entry.Value.Select(line => $"{entry.Key}: {line}")).ToList();

        public bool HasExplicitEntry(Guid identifier) => entries.ContainsKey(identifier);

        public uint Allow(Guid identifier, SecurityIdentifier account, uint rights)
        {
            WriteCount++;
            if (RefuseEntriesOn == identifier)
            {
                return 5;
            }

            if (!entries.TryGetValue(identifier, out List<string>? lines))
            {
                entries[identifier] = lines = [];
            }

            lines.Add($"{account} 0x{rights:X}");
            return 0;
        }

        public uint RemoveEntry(Guid identifier)
        {
            WriteCount++;
            if (RefuseRemoval)
            {
                return 5;
            }

            entries.Remove(identifier);
            return 0;
        }

        public void StopTracingSession() => SessionStopCount++;
    }
}
