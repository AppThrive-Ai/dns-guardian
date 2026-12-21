using System.Runtime.InteropServices;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// The real <see cref="IDnsTestLookup"/>: each lookup is made by the Windows DNS client
/// (<c>DnsQuery</c>, or <c>DnsQueryRaw</c> for the test name where Windows has it), through whatever name-resolution rules, DNS servers and encryption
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
/// The only names ever looked up are the two fixed ones of <see cref="Quad9ProtocolTest"/>.
/// </para>
/// <para>
/// The question that makes a DNS service name itself asks for record type 64 (SVCB).
/// Windows' resolver sends it like any other lookup; validated on Windows 11 build
/// 26320 on 2026-12-10, where <c>DnsQuery</c> hands back each answer's data as it came
/// from the DNS service. That data is read here, strictly: two bytes of priority, then
/// the target name as length-prefixed labels. An answer in any other form is ignored,
/// never guessed at.
/// </para>
/// </remarks>
public sealed partial class WindowsDnsTestLookup : IDnsTestLookup
{
    private const uint ErrorSuccess = 0;

    // A DNS server said "this name does not exist", or "it exists but has no such record".
    private const uint DnsErrorNameDoesNotExist = 9003;
    private const uint DnsInfoNoRecords = 9501;

    private const ushort DnsTypeText = 16;
    private const ushort DnsTypeServiceBinding = 64;

    // More than any honest reply holds. A bound on what is copied out of a reply.
    private const int MaximumRecordCount = 16;
    private const int MaximumStringCountPerRecord = 8;
    private const int MaximumStringLength = 255;
    private const int MaximumServiceBindingDataLength = 2048;

    /// <inheritdoc />
    public async Task<DnsTestLookupResult> LookUpQuad9TestTextAsync(TimeSpan timeLimit)
    {
        if (timeLimit <= TimeSpan.Zero)
        {
            return DnsTestLookupResult.NoReply;
        }

        // DnsQuery blocks until Windows gives up, which can take longer than the time
        // limit when no server answers. The lookup is then left to finish unobserved.
        try
        {
            // DnsQueryRaw where Windows has it: the same lookup, and Windows also reports how it
            // left this PC. Elsewhere, or when Windows refuses the request before sending
            // anything, today's lookup is made and nothing is said about how it left.
            Task<DnsTestLookupResult> lookup = RawDnsTextLookup.TryStart(Quad9ProtocolTest.Quad9TestName)
                ?? Task.Run(() => QueryText(Quad9ProtocolTest.Quad9TestName));
            return await lookup.WaitAsync(timeLimit).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return DnsTestLookupResult.NoReply;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> LookUpNamesTheDnsServiceGivesItselfAsync(TimeSpan timeLimit)
    {
        if (timeLimit <= TimeSpan.Zero)
        {
            return [];
        }

        try
        {
            return await Task.Run(() => QueryServiceBindingTargets(Quad9ProtocolTest.DnsServiceNamesItselfName)).WaitAsync(timeLimit).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return [];
        }
    }

    /// <summary>
    /// Reads the target name from the data of one SVCB answer as the DNS service sent
    /// it: two bytes of priority, then the name as labels, each a length byte and that
    /// many characters, ended by a zero byte. Returns null for anything else: a label
    /// longer than 63, a compression pointer, a character a host name cannot hold, data
    /// that ends early, or the root name ".", which names nothing.
    /// </summary>
    internal static string? ReadServiceBindingTargetName(ReadOnlySpan<byte> answerData)
    {
        const int PriorityLength = 2;
        if (answerData.Length <= PriorityLength)
        {
            return null;
        }

        System.Text.StringBuilder name = new();
        int position = PriorityLength;
        while (true)
        {
            if (position >= answerData.Length)
            {
                return null;
            }

            int labelLength = answerData[position++];
            if (labelLength == 0)
            {
                break;
            }

            if (labelLength > 63 || position + labelLength > answerData.Length || name.Length + labelLength + 1 > 253)
            {
                return null;
            }

            if (name.Length > 0)
            {
                name.Append('.');
            }

            foreach (byte character in answerData.Slice(position, labelLength))
            {
                bool isHostNameCharacter = character is (>= (byte)'a' and <= (byte)'z') or (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'0' and <= (byte)'9') or (byte)'-';
                if (!isHostNameCharacter)
                {
                    return null;
                }

                name.Append((char)character);
            }

            position += labelLength;
        }

        return name.Length > 0 ? name.ToString() : null;
    }

    private static List<string> QueryServiceBindingTargets(string name)
    {
        nint records = 0;
        try
        {
            if (DnsQuery(name, DnsTypeServiceBinding, DnsQueryBypassCache | DnsQueryWireOnly | DnsQueryNoMulticast, 0, ref records, 0) != ErrorSuccess)
            {
                return [];
            }

            List<string> targetNames = [];
            for (nint record = records; record != 0 && targetNames.Count < MaximumRecordCount; record = Marshal.ReadIntPtr(record))
            {
                int dataLength = (ushort)Marshal.ReadInt16(record + RecordDataLengthOffset);
                if (ReadRecordType(record) != DnsTypeServiceBinding || dataLength <= 0 || dataLength > MaximumServiceBindingDataLength)
                {
                    continue;
                }

                byte[] answerData = new byte[dataLength];
                Marshal.Copy(record + RecordDataOffset, answerData, 0, dataLength);
                if (ReadServiceBindingTargetName(answerData) is string targetName)
                {
                    targetNames.Add(targetName);
                }
            }

            return targetNames;
        }
        finally
        {
            if (records != 0)
            {
                DnsFree(records, DnsFreeRecordList);
            }
        }
    }

    private static DnsTestLookupResult QueryText(string name)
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
                if (stringCount <= 0)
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
            return textRecords.Count > 0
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

    // The layout of a DNS_RECORDW, the same on 32-bit and 64-bit Windows apart from the
    // size of a pointer: the next record, the name, the type (2 bytes), the data length
    // (2), flags (4), time to live (4), reserved (4), then the data.
    private static int RecordTypeOffset => 2 * nint.Size;

    private static int RecordDataLengthOffset => (2 * nint.Size) + 2;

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
