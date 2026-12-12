using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DnsGuardian.Core.BlockedLookups;
using DnsGuardian.Windows.Interop;

namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>
/// Asks the follow-up question through the Windows DNS client, with
/// <c>DnsQueryRaw</c>. The question goes where Windows sends every lookup, in the way
/// Windows is set to send it, so nothing is asked of anyone who was not asked already.
/// Needs no elevation.
/// </summary>
/// <remarks>
/// The function exists from Windows 11 version 24H2 (build 26100) on. On an older build
/// <see cref="IsSupported"/> is false and the app uses
/// <see cref="DnsOverHttpsBlockFollowUpQuery"/> instead.
/// </remarks>
[SupportedOSPlatform("windows10.0.26100")]
public sealed class WindowsBlockFollowUpQuery : IBlockFollowUpQuery
{
    /// <summary>An answer larger than this is not one to a single question and is not kept.</summary>
    private const int MaximumAnswerSizeInBytes = 4096;

    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(5);

    /// <summary>After a cancellation Windows still calls back; this is how long that is waited for.</summary>
    private static readonly TimeSpan CallbackAfterCancelTimeout = TimeSpan.FromSeconds(5);

    /// <summary>True when this Windows has the function.</summary>
    public static bool IsSupported
    {
        get
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
            {
                return false;
            }

            // The build number says so already; the export is looked for as well, because
            // a call to a function that is not there cannot be caught.
            return NativeLibrary.TryLoad("dnsapi.dll", typeof(WindowsBlockFollowUpQuery).Assembly, DllImportSearchPath.System32, out nint library)
                && NativeLibrary.TryGetExport(library, "DnsQueryRaw", out _);
        }
    }

    /// <summary>How the last answered question travelled: 3 is DNS over HTTPS. Null before the first answer. For diagnostics.</summary>
    public uint? LastProtocol { get; private set; }

    /// <inheritdoc />
    public Task<byte[]?> AskAsync(byte[] query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        PendingQuestion? question = TrySend(query);
        return question is null ? Task.FromResult<byte[]?>(null) : WaitForAnswerAsync(question, cancellationToken);
    }

    /// <summary>Hands the question to Windows. Returns null when Windows did not take it.</summary>
    private static unsafe PendingQuestion? TrySend(byte[] query)
    {
        // One block of native memory: Windows' cancel handle, then the question's bytes.
        // It is freed only after Windows has called back, because until then Windows may
        // still read both.
        byte* nativeBlock = (byte*)NativeMemory.AllocZeroed((nuint)(sizeof(RawDnsQueryInterop.CancelHandle) + query.Length));
        byte* nativeQuery = nativeBlock + sizeof(RawDnsQueryInterop.CancelHandle);
        query.CopyTo(new Span<byte>(nativeQuery, query.Length));
        PendingQuestion question = new((nint)nativeBlock);

        RawDnsQueryInterop.Request request = new()
        {
            Version = RawDnsQueryInterop.Version1,
            ResultsVersion = RawDnsQueryInterop.Version1,
            QuerySizeInBytes = (uint)query.Length,
            Query = nativeQuery,
            QueryOptions = RawDnsQueryInterop.QueryBypassCache | RawDnsQueryInterop.QueryNoMulticast,
            CompletionCallback = &OnAnswerFromWindows,
            Context = (void*)question.HandleForWindows,
            Protocol = RawDnsQueryInterop.ProtocolUdp,
        };

        if (RawDnsQueryInterop.DnsQueryRaw(&request, (RawDnsQueryInterop.CancelHandle*)nativeBlock) == RawDnsQueryInterop.RequestPending)
        {
            return question;
        }

        question.Release();
        return null;
    }

    private async Task<byte[]?> WaitForAnswerAsync(PendingQuestion question, CancellationToken cancellationToken)
    {
        try
        {
            byte[]? answer = await question.Answer.Task.WaitAsync(AnswerTimeout, cancellationToken).ConfigureAwait(false);
            LastProtocol = question.Protocol;
            question.Release();
            return answer;
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
            // Windows answers a cancellation by calling back once more. Only then may the
            // memory go.
            question.Cancel();
            try
            {
                await question.Answer.Task.WaitAsync(CallbackAfterCancelTimeout, CancellationToken.None).ConfigureAwait(false);
                question.Release();
            }
            catch (TimeoutException)
            {
                // Windows did not call back. The few bytes are left allocated, which is
                // safe; freeing them while Windows may still use them is not.
            }

            return null;
        }
    }

    /// <summary>Called by Windows, on one of its threads, when the answer is there or the question was cancelled.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe void OnAnswerFromWindows(void* context, RawDnsQueryInterop.Result* result)
    {
        // An exception must never travel back into Windows' code.
#pragma warning disable CA1031
        try
        {
            byte[]? answer = null;
            uint? protocol = null;
            if (result is not null)
            {
                // The status may say "no such name" and the answer still be there: that
                // is exactly the case of interest. Only the bytes decide.
                if (result->Response is not null && result->ResponseSizeInBytes is > 0 and <= MaximumAnswerSizeInBytes)
                {
                    answer = new ReadOnlySpan<byte>(result->Response, (int)result->ResponseSizeInBytes).ToArray();
                    protocol = result->Protocol;
                }

                RawDnsQueryInterop.DnsQueryRawResultFree(result);
            }

            if (context is not null && GCHandle.FromIntPtr((nint)context).Target is PendingQuestion question)
            {
                question.Protocol = protocol;
                question.Answer.TrySetResult(answer);
            }
        }
        catch (Exception)
        {
            // The question then ends by its timeout, as "no answer".
        }
#pragma warning restore CA1031
    }

    /// <summary>One question Windows has taken: what the callback needs to find its way back, and the native memory to free afterwards.</summary>
    private sealed class PendingQuestion
    {
        private readonly nint nativeBlock;
        private GCHandle handleToThis;

        internal PendingQuestion(nint nativeBlock)
        {
            this.nativeBlock = nativeBlock;
            handleToThis = GCHandle.Alloc(this);
        }

        internal TaskCompletionSource<byte[]?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal uint? Protocol { get; set; }

        /// <summary>The value Windows hands back to the callback.</summary>
        internal nint HandleForWindows => GCHandle.ToIntPtr(handleToThis);

        /// <summary>Asks Windows to give the question up. Windows then calls back once more.</summary>
        internal unsafe void Cancel()
        {
            // The result says only whether there was still something to cancel; either
            // way the callback is what is waited for.
            _ = RawDnsQueryInterop.DnsCancelQueryRaw((RawDnsQueryInterop.CancelHandle*)nativeBlock);
        }

        /// <summary>Frees the native memory. Only once Windows will not touch it again.</summary>
        internal unsafe void Release()
        {
            NativeMemory.Free((void*)nativeBlock);
            if (handleToThis.IsAllocated)
            {
                handleToThis.Free();
            }
        }
    }
}
