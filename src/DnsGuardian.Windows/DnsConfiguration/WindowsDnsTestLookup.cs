using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// The real <see cref="IDnsTestLookup"/>: each lookup is made by the Windows DNS client
/// (<c>DnsQuery</c>), through whatever name-resolution rules, DNS servers and encryption
/// Windows is set to use.
/// </summary>
/// <remarks>
/// <para>
/// DNS Guardian does not talk to a DNS server itself and opens no connection of its own.
/// Windows makes the lookup exactly as it would for any program, so it goes wherever any
/// other lookup would go. Windows' cache and the hosts file are bypassed: each test is a
/// fresh lookup. Needs no administrator rights. No retry.
/// </para>
/// <para>
/// The only names ever looked up are the two fixed ones of
/// <see cref="Quad9ProtocolTest"/> and the reverse name of one address, built here from
/// the address alone. For Akamai's name only the record labelled <c>ns</c> is copied out
/// of Windows' reply; the records about the person's own network are never read.
/// </para>
/// </remarks>
public sealed partial class WindowsDnsTestLookup : IDnsTestLookup
{
    private const uint ErrorSuccess = 0;

    // A DNS server said "this name does not exist", or "it exists but has no such record".
    private const uint DnsErrorNameDoesNotExist = 9003;
    private const uint DnsInfoNoRecords = 9501;

    private const ushort DnsTypePointer = 12;
    private const ushort DnsTypeText = 16;

    // More than any honest reply holds. A bound on what is copied out of a reply.
    private const int MaximumRecordCount = 16;
    private const int MaximumStringCountPerRecord = 8;
    private const int MaximumStringLength = 255;

    /// <inheritdoc />
    public async Task<DnsTestLookupResult> LookUpTextAsync(FixedTestLookupName name, TimeSpan timeLimit)
    {
        string nameToLookUp = Quad9ProtocolTest.GetName(name);

        // Of Akamai's reply only the DNS service's address is read.
        string? onlyRecordsLabelled = name == FixedTestLookupName.AkamaiWhoAsked ? Quad9ProtocolTest.AkamaiLabelOfTheDnsServiceAddress : null;

        if (timeLimit <= TimeSpan.Zero)
        {
            return DnsTestLookupResult.NoReply;
        }

        // DnsQuery blocks until Windows gives up, which can take longer than the time
        // limit when no server answers. The lookup is then left to finish unobserved.
        try
        {
            return await Task.Run(() => QueryText(nameToLookUp, onlyRecordsLabelled)).WaitAsync(timeLimit).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return DnsTestLookupResult.NoReply;
        }
    }

    /// <inheritdoc />
    public async Task<string?> LookUpReverseNameAsync(IPAddress address, TimeSpan timeLimit)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (timeLimit <= TimeSpan.Zero)
        {
            return null;
        }

        string reverseLookupName = ComposeReverseLookupName(address);
        try
        {
            return await Task.Run(() => QueryPointer(reverseLookupName)).WaitAsync(timeLimit).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    /// <summary>
    /// The name a reverse lookup asks for: the address's parts in reverse order under
    /// <c>in-addr.arpa</c> (IPv4) or its hexadecimal digits in reverse order under
    /// <c>ip6.arpa</c> (IPv6). Built from the address alone.
    /// </summary>
    internal static string ComposeReverseLookupName(IPAddress address)
    {
        byte[] addressBytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return $"{addressBytes[3]}.{addressBytes[2]}.{addressBytes[1]}.{addressBytes[0]}.in-addr.arpa.";
        }

        IEnumerable<string> hexadecimalDigitsLastFirst = addressBytes
            .Reverse()
            .SelectMany(addressByte => new[] { (addressByte & 0xF).ToString("x", System.Globalization.CultureInfo.InvariantCulture), (addressByte >> 4).ToString("x", System.Globalization.CultureInfo.InvariantCulture) });
        return $"{string.Join('.', hexadecimalDigitsLastFirst)}.ip6.arpa.";
    }

    /// <summary>
    /// Keeps a text record only when it is wanted: every record when no label is given,
    /// otherwise only those whose first string is that label. A record that is not kept
    /// is never copied out of Windows' reply.
    /// </summary>
    internal static bool IsRecordWanted(string? firstString, string? onlyRecordsLabelled)
    {
        return onlyRecordsLabelled is null || string.Equals(firstString, onlyRecordsLabelled, StringComparison.Ordinal);
    }

    private static DnsTestLookupResult QueryText(string name, string? onlyRecordsLabelled)
    {
        nint records = 0;
        try
        {
            uint result = DnsQuery(name, DnsTypeText, DnsQueryBypassCache | DnsQueryWireOnly | DnsQueryNoMulticast, 0, ref records, 0);
            if (result is DnsErrorNameDoesNotExist or DnsInfoNoRecords)
            {
                return new DnsTestLookupResult(DnsTestLookupOutcome.NameDoesNotExist, []);
            }

            if (result != ErrorSuccess)
            {
                return DnsTestLookupResult.NoReply;
            }

            List<IReadOnlyList<string>> textRecords = [];
            for (nint record = records; record != 0 && textRecords.Count < MaximumRecordCount; record = Marshal.ReadIntPtr(record))
            {
                if (ReadRecordType(record) != DnsTypeText)
                {
                    continue;
                }

                // The data of a text record: a count, then that many pointers to strings.
                nint data = record + RecordDataOffset;
                int stringCount = Math.Min(Marshal.ReadInt32(data), MaximumStringCountPerRecord);
                nint stringPointers = data + nint.Size;
                if (stringCount <= 0 || !IsRecordWanted(ReadString(Marshal.ReadIntPtr(stringPointers)), onlyRecordsLabelled))
                {
                    continue;
                }

                List<string> strings = [];
                for (int stringIndex = 0; stringIndex < stringCount; stringIndex++)
                {
                    strings.Add(ReadString(Marshal.ReadIntPtr(stringPointers + (stringIndex * nint.Size))));
                }

                textRecords.Add(strings);
            }

            // A reply without any text record says the name exists but holds no text.
            return textRecords.Count > 0 || onlyRecordsLabelled is not null
                ? new DnsTestLookupResult(DnsTestLookupOutcome.Answered, textRecords)
                : new DnsTestLookupResult(DnsTestLookupOutcome.NameDoesNotExist, []);
        }
        finally
        {
            if (records != 0)
            {
                DnsFree(records, DnsFreeRecordList);
            }
        }
    }

    private static string? QueryPointer(string reverseLookupName)
    {
        nint records = 0;
        try
        {
            if (DnsQuery(reverseLookupName, DnsTypePointer, DnsQueryBypassCache | DnsQueryWireOnly | DnsQueryNoMulticast, 0, ref records, 0) != ErrorSuccess)
            {
                return null;
            }

            for (nint record = records; record != 0; record = Marshal.ReadIntPtr(record))
            {
                if (ReadRecordType(record) == DnsTypePointer)
                {
                    // The data of a pointer record: one pointer to the name.
                    string name = ReadString(Marshal.ReadIntPtr(record + RecordDataOffset));
                    return name.Length > 0 ? name : null;
                }
            }

            return null;
        }
        finally
        {
            if (records != 0)
            {
                DnsFree(records, DnsFreeRecordList);
            }
        }
    }

    // The layout of a DNS_RECORDW, the same on 32-bit and 64-bit Windows apart from the
    // size of a pointer: the next record, the name, the type (2 bytes), the data length
    // (2), flags (4), time to live (4), reserved (4), then the data.
    private static int RecordTypeOffset => 2 * nint.Size;

    private static int RecordDataOffset => (2 * nint.Size) + 16;

    private static ushort ReadRecordType(nint record)
    {
        return (ushort)Marshal.ReadInt16(record + RecordTypeOffset);
    }

    private static string ReadString(nint text)
    {
        string value = text == 0 ? string.Empty : Marshal.PtrToStringUni(text) ?? string.Empty;
        return value.Length <= MaximumStringLength ? value : value[..MaximumStringLength];
    }

    // Declared here rather than generated: the generator offers DnsQuery only for one
    // processor architecture at a time, because of the record structure.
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
