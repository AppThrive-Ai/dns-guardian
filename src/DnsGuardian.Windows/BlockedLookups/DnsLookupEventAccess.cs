using System.Runtime.InteropServices;
using System.Security.Principal;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Windows.Security;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Diagnostics.Etw;

namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>How giving or taking away the permission ended.</summary>
/// <param name="Outcome">Succeeded, NoChangeNeeded or Failed.</param>
/// <param name="Detail">One plain sentence the app can show. Never holds a name of a person or of a lookup.</param>
public sealed record DnsLookupEventAccessResult(ElevatedHelperOutcome Outcome, string Detail);

/// <summary>What the permission code asks of Windows. A seam, so that its decisions can be tested without administrator rights.</summary>
internal interface IEventTracingPermissions
{
    /// <summary>True when Windows holds permissions of its own for this identifier, in place of the defaults.</summary>
    bool HasExplicitEntry(Guid identifier);

    /// <summary>Adds "allow these rights to this account" to the identifier's permissions. Returns the Windows error code, 0 for success.</summary>
    uint Allow(Guid identifier, SecurityIdentifier account, uint rights);

    /// <summary>Removes the identifier's own permissions, so that the defaults apply again. Returns the Windows error code.</summary>
    uint RemoveEntry(Guid identifier);

    /// <summary>Stops DNS Guardian's tracing session if it runs.</summary>
    void StopTracingSession();
}

/// <summary>
/// Gives the person signed in to this session the permission to read the DNS client's
/// lookup events through DNS Guardian's one tracing session, and takes it away again.
/// PRIVILEGE: needs administrator rights; called only by the elevated helper.
/// </summary>
/// <remarks>
/// <para>
/// WHAT THE PERMISSION IS. Windows keeps, for every tracing identifier, who may do what
/// with it. Ordinary programs may not start a session or switch on a system provider;
/// administrators, services and the group Performance Log Users may. This adds two
/// entries for one account, and nothing else:
/// </para>
/// <list type="bullet">
/// <item>on <see cref="DnsLookupEventTracing.SessionIdentifier"/>: query the session,
/// start it for reading as events arrive, switch providers on in it, and read from it
/// (<see cref="RightsOnTheSession"/>). Found by trial on 2026-12-11: with fewer rights
/// Windows refuses to start the session, or lets it start and refuses the reading.</item>
/// <item>on <see cref="DnsLookupEventTracing.DnsClientProviderIdentifier"/>: switch
/// this provider on (<see cref="RightsOnTheProvider"/>). Without it the session starts
/// and Windows refuses to connect the provider to it.</item>
/// </list>
/// <para>
/// With both, another session identifier and another provider stay refused (tried the
/// same day). The account is not put into any group. Windows keeps the entries in the
/// registry under <c>HKLM\SYSTEM\CurrentControlSet\Control\WMI\Security</c>, which only
/// administrators can change.
/// </para>
/// <para>
/// WHAT IT EXPOSES. The entries are for an account, not for a program: while they exist,
/// every program running as that person can start a session under this identifier and
/// read the names every program and every person on this PC looks up, with the process
/// that asked. DNS Guardian cannot narrow that further with documented means. It is why
/// the feature is off until the person switches it on and approves it.
/// </para>
/// <para>
/// WHAT A PROGRAM GAINS THAT STARTS THE HELPER ITSELF. The helper cannot tell who started
/// it; the Windows prompt is the boundary. A program that asks for "allow" and gets the
/// prompt approved obtains exactly what the person would have switched on: the entries
/// for the person signed in, never for an account the program names, because the request
/// carries none. No data comes back from the helper. A program that asks for "stop
/// allowing" can end the feature; DNS Guardian then shows the switch as off. Neither
/// operation changes a DNS setting or weakens anything else.
/// </para>
/// <para>
/// WHAT IS LEFT. Taking the permission away removes both entries and the helper's note;
/// Windows then holds nothing of the feature. Uninstalling the app while the feature is
/// on runs no code of ours, so the entries stay until the app is installed again and the
/// feature switched off, or an administrator removes them (docs/store/permissions.md).
/// </para>
/// </remarks>
public sealed class DnsLookupEventAccess
{
    // The rights, by the names of the Windows headers (wmistr.h, evntrace.h).
    private const uint QueryTheSession = 0x0001;         // WMIGUID_QUERY
    private const uint StartForReadingLive = 0x0020;     // TRACELOG_CREATE_REALTIME
    private const uint SwitchProvidersOn = 0x0080;       // TRACELOG_GUID_ENABLE
    private const uint ReadLive = 0x0400;                // TRACELOG_ACCESS_REALTIME

    /// <summary>The rights given on the session identifier.</summary>
    internal const uint RightsOnTheSession = QueryTheSession | StartForReadingLive | SwitchProvidersOn | ReadLive;

    /// <summary>The right given on the DNS client provider's identifier.</summary>
    internal const uint RightsOnTheProvider = SwitchProvidersOn;

    private readonly IEventTracingPermissions windows;
    private readonly Func<SecurityIdentifier?> findSignedInUser;
    private readonly Func<IReadOnlyList<SecurityIdentifier>?> loadAccountsNoted;
    private readonly Func<IReadOnlyCollection<SecurityIdentifier>, bool> saveAccountsNoted;

    /// <summary>The permission as Windows holds it, for the person signed in to this process's session.</summary>
    public DnsLookupEventAccess()
        : this(new WindowsEventTracingPermissions(), SignedInUserOfThisSession.TryFind, new DnsLookupEventPermissionRecord())
    {
    }

    private DnsLookupEventAccess(IEventTracingPermissions windows, Func<SecurityIdentifier?> findSignedInUser, DnsLookupEventPermissionRecord record)
        : this(windows, findSignedInUser, record.TryLoad, record.TrySave)
    {
    }

    /// <summary>Test seam.</summary>
    internal DnsLookupEventAccess(
        IEventTracingPermissions windows,
        Func<SecurityIdentifier?> findSignedInUser,
        Func<IReadOnlyList<SecurityIdentifier>?> loadAccountsNoted,
        Func<IReadOnlyCollection<SecurityIdentifier>, bool> saveAccountsNoted)
    {
        this.windows = windows;
        this.findSignedInUser = findSignedInUser;
        this.loadAccountsNoted = loadAccountsNoted;
        this.saveAccountsNoted = saveAccountsNoted;
    }

    /// <summary>Gives the permission to the person signed in to this session.</summary>
    public DnsLookupEventAccessResult Allow()
    {
        if (findSignedInUser() is not SecurityIdentifier signedInUser)
        {
            return Failed("Windows did not say who is signed in to this session, so the permission was given to no one. Nothing was changed.");
        }

        if (loadAccountsNoted() is not IReadOnlyList<SecurityIdentifier> accountsNoted)
        {
            return Failed("The helper's own note of earlier permissions cannot be trusted or read. Nothing was changed.");
        }

        bool hasSessionEntry = windows.HasExplicitEntry(DnsLookupEventTracing.SessionIdentifier);
        bool hasProviderEntry = windows.HasExplicitEntry(DnsLookupEventTracing.DnsClientProviderIdentifier);

        // The provider's identifier belongs to Windows. If something else has already set
        // permissions on it, removing ours later would remove theirs too, so nothing is
        // added to them. An entry beside our own session entry is ours (the note was lost).
        if (accountsNoted.Count == 0 && hasProviderEntry && !hasSessionEntry)
        {
            return Failed("Windows already holds permissions for its DNS events that something other than DNS Guardian set. DNS Guardian does not change them. Nothing was changed.");
        }

        if (accountsNoted.Contains(signedInUser) && hasSessionEntry && hasProviderEntry)
        {
            return new DnsLookupEventAccessResult(ElevatedHelperOutcome.NoChangeNeeded, "The permission was already in place. Nothing was changed.");
        }

        List<SecurityIdentifier> accountsAllowed = [.. accountsNoted.Where(account => account != signedInUser), signedInUser];

        // The note is written first: should the helper be stopped between the two steps,
        // a note without entries is harmless, entries without a note could not be taken
        // away for one person alone.
        if (!saveAccountsNoted(accountsAllowed))
        {
            return Failed("The helper could not write its note of the permission. Nothing was changed.");
        }

        if (WriteEntriesFor(accountsAllowed) is uint windowsError)
        {
            RemoveBothEntries();
            saveAccountsNoted([]);
            return Failed($"Windows refused to record the permission (error {windowsError}). Nothing of it was left in place.");
        }

        return new DnsLookupEventAccessResult(
            ElevatedHelperOutcome.Succeeded,
            "The person signed in to this PC may now see which names it looks up, through DNS Guardian's own tracing session. No DNS setting was changed.");
    }

    /// <summary>Takes the permission away from the person signed in to this session.</summary>
    public DnsLookupEventAccessResult StopAllowing()
    {
        if (findSignedInUser() is not SecurityIdentifier signedInUser)
        {
            return Failed("Windows did not say who is signed in to this session. Nothing was changed.");
        }

        if (loadAccountsNoted() is not IReadOnlyList<SecurityIdentifier> accountsNoted)
        {
            return Failed("The helper's own note of earlier permissions cannot be trusted or read. Nothing was changed.");
        }

        List<SecurityIdentifier> accountsStillAllowed = accountsNoted.Where(account => account != signedInUser).ToList();
        bool hasSessionEntry = windows.HasExplicitEntry(DnsLookupEventTracing.SessionIdentifier);
        if (accountsNoted.Count == 0 && !hasSessionEntry)
        {
            // Nothing of ours in Windows. A session cannot be running either, but a stop
            // costs nothing and keeps "off" meaning "no session".
            windows.StopTracingSession();
            return new DnsLookupEventAccessResult(ElevatedHelperOutcome.NoChangeNeeded, "The permission was not in place. Nothing was changed.");
        }

        if (accountsStillAllowed.Count == 0)
        {
            windows.StopTracingSession();
        }

        // Windows offers "add an entry" and "remove them all", so the entries of the
        // people who keep the permission are written again.
        uint? windowsError = WriteEntriesFor(accountsStillAllowed);
        bool isNoteSaved = saveAccountsNoted(accountsStillAllowed);
        bool isSomethingLeft = accountsStillAllowed.Count == 0
            && (windows.HasExplicitEntry(DnsLookupEventTracing.SessionIdentifier) || windows.HasExplicitEntry(DnsLookupEventTracing.DnsClientProviderIdentifier));
        if (windowsError is not null || isSomethingLeft)
        {
            return Failed($"Windows did not remove the permission completely{(windowsError is null ? string.Empty : $" (error {windowsError})")}. Try switching it off again.");
        }

        return new DnsLookupEventAccessResult(
            ElevatedHelperOutcome.Succeeded,
            accountsStillAllowed.Count == 0 && isNoteSaved
                ? "The permission was taken away and nothing of it is left in Windows. No DNS setting was changed."
                : "The permission was taken away for the person signed in here. No DNS setting was changed.");
    }

    /// <summary>
    /// Makes Windows hold exactly one entry per account on both identifiers, or none.
    /// Returns the first Windows error, or null.
    /// </summary>
    private uint? WriteEntriesFor(IReadOnlyCollection<SecurityIdentifier> accounts)
    {
        // Start from the defaults each time, so that giving the permission twice never
        // leaves two entries for one account.
        RemoveBothEntries();
        foreach (SecurityIdentifier account in accounts)
        {
            uint sessionError = windows.Allow(DnsLookupEventTracing.SessionIdentifier, account, RightsOnTheSession);
            if (sessionError != 0)
            {
                return sessionError;
            }

            uint providerError = windows.Allow(DnsLookupEventTracing.DnsClientProviderIdentifier, account, RightsOnTheProvider);
            if (providerError != 0)
            {
                return providerError;
            }
        }

        return null;
    }

    private void RemoveBothEntries()
    {
        foreach (Guid identifier in (Guid[])[DnsLookupEventTracing.SessionIdentifier, DnsLookupEventTracing.DnsClientProviderIdentifier])
        {
            if (windows.HasExplicitEntry(identifier))
            {
                windows.RemoveEntry(identifier);
            }
        }
    }

    private static DnsLookupEventAccessResult Failed(string detail) => new(ElevatedHelperOutcome.Failed, detail);

    /// <summary>The real Windows: the documented event-tracing security functions and one read of the registry.</summary>
    private sealed class WindowsEventTracingPermissions : IEventTracingPermissions
    {
        /// <summary>Where Windows keeps the permissions of tracing identifiers, one value per identifier.</summary>
        private const string PermissionsKeyPath = @"SYSTEM\CurrentControlSet\Control\WMI\Security";

        public bool HasExplicitEntry(Guid identifier)
        {
            // Read only, to tell "Windows' defaults apply" from "an entry exists". The
            // entries themselves are written through Windows' own functions below.
            using RegistryKey? permissionsKey = Registry.LocalMachine.OpenSubKey(PermissionsKeyPath, writable: false);
            return permissionsKey?.GetValue(identifier.ToString("D")) is not null;
        }

        public unsafe uint Allow(Guid identifier, SecurityIdentifier account, uint rights)
        {
            byte[] accountBytes = new byte[account.BinaryLength];
            account.GetBinaryForm(accountBytes, 0);
            fixed (byte* accountPointer = accountBytes)
            {
                // "Add" keeps every entry Windows has by default (system, services,
                // administrators) and appends ours. "Set" would replace them all.
                return PInvoke.EventAccessControl(identifier, (uint)EVENTSECURITYOPERATION.EventSecurityAddDACL, new PSID(accountPointer), rights, AllowOrDeny: true);
            }
        }

        public uint RemoveEntry(Guid identifier) => PInvoke.EventAccessRemove(identifier);

        public unsafe void StopTracingSession()
        {
            // Windows fills in the properties of the session it stopped, so the buffer
            // has room for them and for the session's name behind them.
            int bufferSize = sizeof(EVENT_TRACE_PROPERTIES) + ((DnsLookupEventTracing.SessionName.Length + 1) * sizeof(char));
            EVENT_TRACE_PROPERTIES* properties = (EVENT_TRACE_PROPERTIES*)NativeMemory.AllocZeroed((nuint)bufferSize);
            try
            {
                properties->Wnode.BufferSize = (uint)bufferSize;
                properties->LoggerNameOffset = (uint)sizeof(EVENT_TRACE_PROPERTIES);
                fixed (char* sessionName = DnsLookupEventTracing.SessionName)
                {
                    // "Not found" is the ordinary answer: no session was running.
                    PInvoke.ControlTrace(0, new PCWSTR(sessionName), properties, EVENT_TRACE_CONTROL.EVENT_TRACE_CONTROL_STOP);
                }
            }
            finally
            {
                NativeMemory.Free(properties);
            }
        }
    }
}
