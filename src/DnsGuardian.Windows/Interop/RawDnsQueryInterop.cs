using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Windows' function <c>DnsQueryRaw</c> (windns.h, dnsapi.dll): sends a DNS question in
/// wire format through the Windows DNS client and hands back the answer in wire format.
/// Read-only for the system; needs no elevation.
/// </summary>
/// <remarks>
/// <para>
/// Declared by hand, where the rest of the project lets the build generate its
/// declarations from Microsoft's metadata: the generator offers these structures for one
/// processor architecture at a time, and this project is built for any. The layout below
/// is the same on x64 and ARM64, the two this product is built for. Field for field it
/// follows the header of Windows SDK 10.0.26100.
/// </para>
/// <para>
/// Why this function: it is the only documented way to get the whole answer, with the
/// OPT record that carries an Extended DNS Error, while the question still travels as
/// Windows is set to send lookups (encrypted, when DNS over HTTPS is required). Seen on
/// 2026-12-11 on Windows 11 build 26320: the answer came back over DNS over HTTPS with
/// the OPT record in it, from an unelevated process inside the installed package.
/// </para>
/// </remarks>
internal static unsafe partial class RawDnsQueryInterop
{
    /// <summary>DNS_QUERY_RAW_REQUEST_VERSION1 and DNS_QUERY_RAW_RESULTS_VERSION1.</summary>
    internal const uint Version1 = 1;

    /// <summary>DNS_PROTOCOL_UDP: the question is given without the two length bytes that TCP puts in front.</summary>
    internal const uint ProtocolUdp = 1;

    /// <summary>DNS_REQUEST_PENDING: the question was sent and the answer will come to the callback.</summary>
    internal const int RequestPending = 9506;

    /// <summary>DNS_QUERY_BYPASS_CACHE: ask the resolver; Windows' own cache holds no OPT record.</summary>
    internal const ulong QueryBypassCache = 0x00000008;

    /// <summary>DNS_QUERY_NO_MULTICAST: never ask the local network by multicast.</summary>
    internal const ulong QueryNoMulticast = 0x00000800;

    /// <summary>DNS_QUERY_RAW_REQUEST.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Request
    {
        internal uint Version;
        internal uint ResultsVersion;
        internal uint QuerySizeInBytes;
        internal byte* Query;
        internal char* QueryName;
        internal ushort QueryType;
        internal ulong QueryOptions;
        internal uint InterfaceIndex;
        internal delegate* unmanaged[Stdcall]<void*, Result*, void> CompletionCallback;

        /// <summary>Handed back to the callback. Windows rejects a request whose context is null (seen 2026-12-11: error 87).</summary>
        internal void* Context;
        internal ulong RawOptions;
        internal uint CustomServerCount;
        internal void* CustomServers;
        internal uint Protocol;
        internal fixed byte SourceAddress[32];
    }

    /// <summary>DNS_QUERY_RAW_RESULT. Freed with <see cref="DnsQueryRawResultFree"/>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Result
    {
        internal uint Version;
        internal int QueryStatus;
        internal ulong QueryOptions;
        internal ulong RawOptions;
        internal ulong ResponseFlags;
        internal uint ResponseSizeInBytes;
        internal byte* Response;
        internal void* ParsedRecords;

        /// <summary>How the question travelled: 1 UDP, 2 TCP, 3 DNS over HTTPS, 4 DNS over TLS, 5 not sent.</summary>
        internal uint Protocol;
        internal fixed byte SourceAddress[32];
    }

    /// <summary>DNS_QUERY_RAW_CANCEL: 32 bytes Windows uses to find a pending question again.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 32)]
    internal struct CancelHandle
    {
        internal fixed byte Reserved[32];
    }

    // Loaded from the Windows system folder only, never from beside the program.
    [LibraryImport("dnsapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int DnsQueryRaw(Request* request, CancelHandle* cancelHandle);

    [LibraryImport("dnsapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int DnsCancelQueryRaw(CancelHandle* cancelHandle);

    [LibraryImport("dnsapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial void DnsQueryRawResultFree(Result* result);
}
