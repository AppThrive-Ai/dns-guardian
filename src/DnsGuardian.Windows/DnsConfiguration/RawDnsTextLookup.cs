using System.Runtime.InteropServices;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// Makes the test lookup with <c>DnsQueryRaw</c>, the Windows function that, besides the
/// reply as it travelled, reports whether the lookup left this PC unencrypted, over DNS
/// over HTTPS or over DNS over TLS. The lookup is the same one <c>DnsQuery</c> makes:
/// the same name and record type, the same options, sent by Windows' own resolver to the
/// DNS service already in use. No retry.
/// </summary>
/// <remarks>
/// The function exists from Windows 11 version 22H2 build 22621.2361. On a Windows without
/// it nothing here is called and the caller makes the lookup with <c>DnsQuery</c>, with no
/// report of how it left (docs/windows-dns.md).
/// </remarks>
internal static unsafe partial class RawDnsTextLookup
{
    // DNS_QUERY_BYPASS_CACHE | DNS_QUERY_WIRE_ONLY | DNS_QUERY_NO_MULTICAST: the options of today's lookup.
    private const ulong QueryOptions = 0x8 | 0x100 | 0x800;

    // DNS_REQUEST_PENDING: the function started the lookup and will call back.
    private const int RequestPending = 9506;

    private const ushort DnsTypeText = 16;
    private const int MaximumReplyLength = 4096;

    // The size of DNS_QUERY_RAW_CANCEL is 32 bytes; a larger zeroed block is harmless.
    private const int CancelHandleLength = 64;

    // DNS_PROTOCOL_UDP, _TCP, _DOH, _DOT as the result of DnsQueryRaw reports them.
    private const uint ProtocolUdp = 1;
    private const uint ProtocolTcp = 2;
    private const uint ProtocolDnsOverHttps = 3;
    private const uint ProtocolDnsOverTls = 4;

    private static readonly Lazy<bool> IsAvailable = new(() =>
        NativeLibrary.TryLoad("dnsapi.dll", typeof(RawDnsTextLookup).Assembly, DllImportSearchPath.System32, out nint library)
        && NativeLibrary.TryGetExport(library, "DnsQueryRaw", out _)
        && NativeLibrary.TryGetExport(library, "DnsQueryRawResultFree", out _));

    /// <summary>
    /// Starts the lookup of a name's text records. Returns null, with nothing sent, when this
    /// Windows lacks the function or refuses the request; the caller then makes today's lookup.
    /// </summary>
    internal static Task<DnsTestLookupResult>? TryStart(string name)
    {
        if (!IsAvailable.Value)
        {
            return null;
        }

        State state = new();
        GCHandle handle = GCHandle.Alloc(state);
        state.Handle = handle;

        fixed (char* namePointer = name)
        {
            RawRequest request = default;
            request.Version = 1;
            request.ResultsVersion = 1;
            request.DnsQueryName = namePointer;
            request.DnsQueryType = DnsTypeText;
            request.QueryOptions = QueryOptions;
            request.QueryCompletionCallback = &OnCompleted;

            // The documentation calls the context required; it is the state handed back to the callback.
            request.QueryContext = (void*)GCHandle.ToIntPtr(handle);
            request.Protocol = ProtocolUdp;

            int started = DnsQueryRaw(&request, (byte*)state.CancelHandle);
            if (started != RequestPending)
            {
                state.Release();
                return null;
            }
        }

        return state.Completion.Task;
    }

    /// <summary>Maps the protocol Windows reports to the words the app uses; anything else is "not reported".</summary>
    internal static LookupTransport ReadTransport(uint protocol) => protocol switch
    {
        ProtocolUdp => LookupTransport.PlainUdp,
        ProtocolTcp => LookupTransport.PlainTcp,
        ProtocolDnsOverHttps => LookupTransport.DnsOverHttps,
        ProtocolDnsOverTls => LookupTransport.DnsOverTls,
        _ => LookupTransport.NotReported,
    };

    [UnmanagedCallersOnly]
    private static void OnCompleted(void* context, RawResult* results)
    {
        State state = (State)GCHandle.FromIntPtr((nint)context).Target!;
        try
        {
            if (results is null)
            {
                state.Completion.TrySetResult(DnsTestLookupResult.NoReply);
                return;
            }

            DnsTestLookupResult reply = DnsTestLookupResult.NoReply;
            if (results->ResponseLength is > 0 and <= MaximumReplyLength && results->Response is not null)
            {
                reply = DnsWireMessageReader.ReadTextReply(new ReadOnlySpan<byte>(results->Response, (int)results->ResponseLength));
            }

            // A lookup with no reply, an answer made inside Windows (no wire) and an
            // unknown protocol all say nothing about how the lookup left.
            LookupTransport transport = reply.Outcome == DnsTestLookupOutcome.NoReply ? LookupTransport.NotReported : ReadTransport(results->Protocol);
            DnsQueryRawResultFree(results);
            state.Completion.TrySetResult(new DnsTestLookupResult(reply.Outcome, reply.Records) { Transport = transport });
        }
        finally
        {
            state.Release();
        }
    }

    private sealed class State
    {
        internal State()
        {
            CancelHandle = (nint)NativeMemory.AllocZeroed(CancelHandleLength);
        }

        internal nint CancelHandle { get; private set; }

        internal GCHandle Handle { get; set; }

        internal TaskCompletionSource<DnsTestLookupResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal void Release()
        {
            if (CancelHandle != 0)
            {
                NativeMemory.Free((void*)CancelHandle);
                CancelHandle = 0;
            }

            if (Handle.IsAllocated)
            {
                Handle.Free();
            }
        }
    }

    // DNS_QUERY_RAW_REQUEST, version 1. Sequential layout gives the same offsets as the C header.
    [StructLayout(LayoutKind.Sequential)]
    private struct RawRequest
    {
        public uint Version;
        public uint ResultsVersion;
        public uint DnsQueryRawSize;
        public byte* DnsQueryRaw;
        public char* DnsQueryName;
        public ushort DnsQueryType;
        public ulong QueryOptions;
        public uint InterfaceIndex;
        public delegate* unmanaged<void*, RawResult*, void> QueryCompletionCallback;
        public void* QueryContext;
        public ulong QueryRawOptions;
        public uint CustomServersSize;
        public void* CustomServers;
        public uint Protocol;
        public fixed byte MaximumSocketAddress[32];
    }

    // The part of DNS_QUERY_RAW_RESULT, version 1, that is read.
    [StructLayout(LayoutKind.Sequential)]
    private struct RawResult
    {
        public uint Version;
        public int QueryStatus;
        public ulong QueryOptions;
        public ulong QueryRawOptions;
        public ulong ResponseFlags;
        public uint ResponseLength;
        public byte* Response;
        public void* QueryRecords;
        public uint Protocol;
    }

    [LibraryImport("dnsapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int DnsQueryRaw(RawRequest* request, byte* cancelHandle);

    [LibraryImport("dnsapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial void DnsQueryRawResultFree(RawResult* results);
}
