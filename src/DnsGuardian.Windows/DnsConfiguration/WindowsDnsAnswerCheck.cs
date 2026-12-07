using System.Runtime.InteropServices;
using DnsGuardian.Core.DnsChange;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// The real <see cref="IDnsAnswerCheck"/>: one lookup made by the Windows DNS client
/// (<c>DnsQuery</c>), through whatever DNS servers and encryption Windows is set to use.
/// </summary>
/// <remarks>
/// DNS Guardian does not talk to a DNS server itself and opens no connection of its own.
/// Windows makes the lookup, exactly as it would for any program. Windows' cache and the
/// hosts file are bypassed, because an answer from either says nothing about the servers.
/// Needs no administrator rights. Where another adapter (a VPN, for instance) has DNS
/// servers of its own, Windows may get its answer from those; the check cannot tell.
/// </remarks>
public sealed partial class WindowsDnsAnswerCheck : IDnsAnswerCheck
{
    private const uint ErrorSuccess = 0;

    // A DNS server said "this name does not exist", or "it exists but has no such record".
    // Both are answers: the question was whether a server answers at all.
    private const uint DnsErrorNameDoesNotExist = 9003;
    private const uint DnsInfoNoRecords = 9501;

    /// <inheritdoc />
    public async Task<bool> DoesALookupGetAnAnswerAsync(string hostName, TimeSpan timeLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostName);

        if (timeLimit <= TimeSpan.Zero)
        {
            return false;
        }

        // DnsQuery blocks until Windows gives up, which can take longer than the time
        // limit when no server answers. The lookup is then left to finish unobserved.
        try
        {
            return IsAnAnswer(await Task.Run(() => QueryAddressRecord(hostName)).WaitAsync(timeLimit).ConfigureAwait(false));
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>True for the results of <c>DnsQuery</c> that mean a DNS server answered.</summary>
    internal static bool IsAnAnswer(uint dnsQueryResult)
    {
        return dnsQueryResult is ErrorSuccess or DnsErrorNameDoesNotExist or DnsInfoNoRecords;
    }

    private static uint QueryAddressRecord(string hostName)
    {
        nint records = 0;
        try
        {
            return DnsQuery(hostName, DnsTypeAddressRecord, DnsQueryBypassCache | DnsQueryWireOnly | DnsQueryNoMulticast, 0, ref records, 0);
        }
        finally
        {
            if (records != 0)
            {
                DnsFree(records, DnsFreeRecordList);
            }
        }
    }

    // Declared here rather than generated: the generator offers DnsQuery only for one
    // processor architecture at a time, because of the record structure, and the records
    // are not read here. They are only handed back to Windows to free.
    private const ushort DnsTypeAddressRecord = 1;
    private const uint DnsQueryBypassCache = 0x8;
    private const uint DnsQueryWireOnly = 0x100;
    private const uint DnsQueryNoMulticast = 0x800;
    private const int DnsFreeRecordList = 1;

    [LibraryImport("dnsapi.dll", EntryPoint = "DnsQuery_W", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint DnsQuery(string name, ushort recordType, uint options, nint extra, ref nint results, nint reserved);

    [LibraryImport("dnsapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial void DnsFree(nint data, int freeType);
}
