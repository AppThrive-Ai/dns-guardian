using System.Buffers.Binary;
using System.Runtime.InteropServices;
using DnsGuardian.Core.BlockedLookups;

namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>
/// Reads the data of the DNS client's event "DNS query is completed" and keeps only a
/// lookup that ended in "no such name". Pure: bytes in, a small record or nothing out.
/// </summary>
/// <remarks>
/// <para>
/// The event's data, as the provider's manifest describes it (read with
/// <c>wevtutil gp Microsoft-Windows-DNS-Client /ge /gm</c> on 2026-12-11): QueryName as
/// text in UTF-16 with a zero at its end, QueryType in 32 bits, QueryOptions in 64 bits,
/// QueryStatus in 32 bits, then QueryResults as text. The fields follow each other
/// without padding.
/// </para>
/// <para>
/// PRIVACY and speed: this runs for every lookup of every program on the PC. The status
/// is looked at first, and for every lookup that did not end in "no such name" the
/// method returns without having made a string of the name: the name is never copied
/// out of Windows' buffer. SECURITY: the data comes from other programs; every length is
/// checked against the buffer before anything is read.
/// </para>
/// </remarks>
internal static class QueryCompletedEvent
{
    /// <summary>A name longer than a DNS name can be is not worth keeping.</summary>
    private const int MaximumNameLengthInCharacters = 255;

    /// <summary>QueryType (4 bytes), QueryOptions (8) and QueryStatus (4) follow the name.</summary>
    private const int FixedFieldsLength = 16;

    private const int QueryStatusOffsetAfterName = 12;

    /// <summary>
    /// Returns the failed lookup, or null when the event is about anything else or its
    /// data is not as expected.
    /// </summary>
    /// <param name="eventData">The event's data, as Windows handed it over.</param>
    /// <param name="processId">The process the event came from: the one that made the lookup.</param>
    /// <param name="observedAtUtc">The time to note.</param>
    internal static FailedLookup? TryReadFailedLookup(ReadOnlySpan<byte> eventData, uint processId, DateTimeOffset observedAtUtc)
    {
        ReadOnlySpan<char> text = MemoryMarshal.Cast<byte, char>(eventData);
        int nameLength = text.IndexOf('\0');
        if (nameLength is <= 0 or > MaximumNameLengthInCharacters)
        {
            return null;
        }

        int fixedFieldsOffset = (nameLength + 1) * sizeof(char);
        if (eventData.Length < fixedFieldsOffset + FixedFieldsLength)
        {
            return null;
        }

        // The status first. Everything that is not "no such name" ends here.
        uint queryStatus = BinaryPrimitives.ReadUInt32LittleEndian(eventData[(fixedFieldsOffset + QueryStatusOffsetAfterName)..]);
        if (queryStatus != DnsLookupEventTracing.NameDoesNotExistStatus)
        {
            return null;
        }

        uint queryType = BinaryPrimitives.ReadUInt32LittleEndian(eventData[fixedFieldsOffset..]);
        return new FailedLookup(observedAtUtc, new string(text[..nameLength]), queryType, processId);
    }
}
