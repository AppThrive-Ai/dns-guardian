using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DnsGuardian.Core.BlockedLookups;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.Etw;

namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>
/// Listens, in the unelevated app, for lookups that ended in "no such name", through
/// one Event Tracing for Windows session that delivers events as they happen. Needs the
/// permission the helper gives (<see cref="DnsLookupEventAccess"/>); without it Windows
/// refuses, and <c>TryStart</c> says so.
/// </summary>
/// <remarks>
/// <para>
/// THE SESSION. A tracing session belongs to Windows, not to the program that started
/// it: it keeps running when the program ends without stopping it. So a session of our
/// name that is already there is stopped before a new one is started, and the session is
/// stopped when this object is disposed. There is one session, with a fixed name and
/// identifier; it writes no file; its buffers are small, because one kind of event
/// passes and is read at once.
/// </para>
/// <para>
/// WHAT PASSES. Only the provider Microsoft-Windows-DNS-Client is switched on, and the
/// session is told to let through its event 3008 only, so that Windows does not hand
/// over the provider's other events at all. Of those that pass, all but "no such name"
/// are dropped before the name is read (<see cref="QueryCompletedEvent"/>).
/// </para>
/// <para>
/// COST TO LOOKUPS. Event tracing never makes the program that writes an event wait for
/// a reader. If this reader falls behind, Windows drops events and counts them
/// (<see cref="ReadLostEventCount"/>); lookups are not slowed.
/// </para>
/// </remarks>
public sealed unsafe class DnsLookupEventListener : IDisposable
{
    // Small buffers: one kind of event, read as it arrives. Windows flushes a buffer that
    // is not yet full once a second, so an event reaches the reader within that time.
    private const uint BufferSizeInKilobytes = 64;
    private const uint MinimumBufferCount = 2;
    private const uint MaximumBufferCount = 4;
    private const uint FlushTimerInSeconds = 1;

    // Values of the Windows headers (evntrace.h, evntcons.h, evntprov.h, wmistr.h).
    private const uint WnodeFlagTracedGuid = 0x00020000;
    private const uint ClientContextQueryPerformanceCounter = 1;
    private const uint EventTraceRealTimeMode = 0x00000100;
    private const uint ProcessTraceModeRealTime = 0x00000100;
    private const uint ProcessTraceModeEventRecord = 0x10000000;
    private const uint EventControlCodeEnableProvider = 1;
    private const byte TraceLevelInformation = 4;
    private const uint EnableTraceParametersVersion2 = 2;
    private const uint EventFilterTypeEventId = 0x80000200;
    private const ulong InvalidProcessTraceHandle = ulong.MaxValue;

    private readonly Action<FailedLookup> reportFailedLookup;
    private readonly Guid sessionIdentifier;
    private readonly string sessionName;
    private readonly object stateLock = new();
    private GCHandle handleToThis;
    private ulong sessionHandle;
    private PROCESSTRACE_HANDLE readerHandle;
    private char* sessionNameForWindows;
    private Thread? readerThread;
    private bool isDisposed;

    private DnsLookupEventListener(Action<FailedLookup> reportFailedLookup, Guid sessionIdentifier, string sessionName)
    {
        this.reportFailedLookup = reportFailedLookup;
        this.sessionIdentifier = sessionIdentifier;
        this.sessionName = sessionName;
    }

    /// <summary>
    /// False once reading has ended: after <see cref="Dispose"/>, or because the session
    /// was stopped from outside (a second copy of the app cleaning up, an administrator's
    /// <c>logman stop</c>, the permission being taken away). The owner then disposes this
    /// listener and starts a new one.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            lock (stateLock)
            {
                return !isDisposed && readerThread is { IsAlive: true };
            }
        }
    }

    /// <summary>
    /// Starts listening.
    /// </summary>
    /// <param name="reportFailedLookup">
    /// Called for each lookup that ended in "no such name", on the thread that reads the
    /// session. It must return at once (hand the record on, do not work on it) and must
    /// not throw.
    /// </param>
    /// <param name="result">Listening, refused by Windows, or failed.</param>
    /// <returns>The listener, to be disposed when the feature is switched off or the app ends; null when listening did not start.</returns>
    public static DnsLookupEventListener? TryStart(Action<FailedLookup> reportFailedLookup, out LookupEventListening result)
    {
        return TryStart(reportFailedLookup, DnsLookupEventTracing.SessionIdentifier, DnsLookupEventTracing.SessionName, out result);
    }

    /// <summary>
    /// Test seam: the same under another session identifier and name, so that a test
    /// never stops the session of a DNS Guardian that runs on the same PC. The helper's
    /// permission is for the product's identifier only; a test's session starts only for
    /// an account that may read tracing events anyway.
    /// </summary>
    internal static DnsLookupEventListener? TryStart(Action<FailedLookup> reportFailedLookup, Guid sessionIdentifier, string sessionName, out LookupEventListening result)
    {
        ArgumentNullException.ThrowIfNull(reportFailedLookup);
        DnsLookupEventListener listener = new(reportFailedLookup, sessionIdentifier, sessionName);
        WIN32_ERROR error = listener.Start();
        if (error == WIN32_ERROR.NO_ERROR)
        {
            result = LookupEventListening.Listening;
            return listener;
        }

        listener.Dispose();
        result = error == WIN32_ERROR.ERROR_ACCESS_DENIED ? LookupEventListening.RefusedByWindows : LookupEventListening.Failed;
        return null;
    }

    /// <summary>
    /// How many events Windows dropped because this reader did not keep up, since the
    /// session started; null when the session could not be asked. For diagnostics.
    /// </summary>
    public uint? ReadLostEventCount()
    {
        lock (stateLock)
        {
            if (isDisposed || sessionHandle == 0)
            {
                return null;
            }

            EVENT_TRACE_PROPERTIES* properties = AllocateSessionProperties();
            try
            {
                return PInvoke.ControlTrace(sessionHandle, default(PCWSTR), properties, EVENT_TRACE_CONTROL.EVENT_TRACE_CONTROL_QUERY) == WIN32_ERROR.NO_ERROR
                    ? properties->EventsLost + properties->RealTimeBuffersLost
                    : null;
            }
            finally
            {
                NativeMemory.Free(properties);
            }
        }
    }

    /// <summary>Stops reading and stops the session. Safe to call more than once.</summary>
    public void Dispose()
    {
        Thread? threadToWaitFor;
        lock (stateLock)
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;

            // Closing the reader makes ProcessTrace return on the reading thread.
            if (readerHandle.Value is not 0 and not InvalidProcessTraceHandle)
            {
                PInvoke.CloseTrace(readerHandle);
            }

            StopSessionByName();
            sessionHandle = 0;
            threadToWaitFor = readerThread;
        }

        // Outside the lock: the reading thread may be in the callback.
        threadToWaitFor?.Join(TimeSpan.FromSeconds(3));
        if (handleToThis.IsAllocated)
        {
            handleToThis.Free();
        }

        if (sessionNameForWindows is not null)
        {
            NativeMemory.Free(sessionNameForWindows);
            sessionNameForWindows = null;
        }
    }

    private WIN32_ERROR Start()
    {
        WIN32_ERROR startError = StartSession();
        if (startError == WIN32_ERROR.ERROR_ALREADY_EXISTS)
        {
            // Left running by an earlier run of the app that was ended without a chance
            // to stop it. Microsoft's guidance: clean up the orphaned session, do not
            // start a second one under another name.
            StopSessionByName();
            startError = StartSession();
        }

        if (startError != WIN32_ERROR.NO_ERROR)
        {
            return startError;
        }

        WIN32_ERROR enableError = EnableDnsClientProviderForOneEvent();
        if (enableError != WIN32_ERROR.NO_ERROR)
        {
            return enableError;
        }

        return StartReading();
    }

    private WIN32_ERROR StartSession()
    {
        EVENT_TRACE_PROPERTIES* properties = AllocateSessionProperties();
        try
        {
            // Windows checks the right to start the session against the permissions of
            // this identifier. That is what ties the helper's grant to this one session.
            properties->Wnode.Guid = sessionIdentifier;
            properties->Wnode.ClientContext = ClientContextQueryPerformanceCounter;
            properties->BufferSize = BufferSizeInKilobytes;
            properties->MinimumBuffers = MinimumBufferCount;
            properties->MaximumBuffers = MaximumBufferCount;
            properties->FlushTimer = FlushTimerInSeconds;

            // Real time only: no log file name is given, so nothing is written to disk.
            properties->LogFileMode = EventTraceRealTimeMode;
            ulong startedSessionHandle = 0;
            fixed (char* sessionNamePointer = sessionName)
            {
                WIN32_ERROR error = PInvoke.StartTrace(&startedSessionHandle, new PCWSTR(sessionNamePointer), properties);
                if (error == WIN32_ERROR.NO_ERROR)
                {
                    sessionHandle = startedSessionHandle;
                }

                return error;
            }
        }
        finally
        {
            NativeMemory.Free(properties);
        }
    }

    private WIN32_ERROR EnableDnsClientProviderForOneEvent()
    {
        // The filter's data: "let these event identifiers in", a count of one, and 3008.
        // Windows copies it during the call.
        byte* eventIdFilter = stackalloc byte[6];
        eventIdFilter[0] = 1; // FilterIn: true
        eventIdFilter[1] = 0; // reserved
        *(ushort*)(eventIdFilter + 2) = 1;
        *(ushort*)(eventIdFilter + 4) = DnsLookupEventTracing.QueryCompletedEventId;
        EVENT_FILTER_DESCRIPTOR filterDescriptor = new() { Ptr = (ulong)eventIdFilter, Size = 6, Type = EventFilterTypeEventId };
        ENABLE_TRACE_PARAMETERS parameters = new()
        {
            Version = EnableTraceParametersVersion2,
            EnableFilterDesc = &filterDescriptor,
            FilterDescCount = 1,
        };

        // No keyword is asked for (0 means all): the event carries none that would
        // single it out, the identifier filter does that.
        Guid provider = DnsLookupEventTracing.DnsClientProviderIdentifier;
        return PInvoke.EnableTraceEx2(sessionHandle, &provider, EventControlCodeEnableProvider, TraceLevelInformation, 0, 0, 0, &parameters);
    }

    private WIN32_ERROR StartReading()
    {
        // Windows hands this back with every event, so that the static callback finds
        // this object. The handle keeps the object alive while Windows holds the value.
        handleToThis = GCHandle.Alloc(this);
        sessionNameForWindows = (char*)NativeMemory.Alloc((nuint)(sessionName.Length + 1), sizeof(char));
        sessionName.CopyTo(new Span<char>(sessionNameForWindows, sessionName.Length));
        sessionNameForWindows[sessionName.Length] = '\0';

        EVENT_TRACE_LOGFILEW reader = default;
        reader.LoggerName = new PWSTR(sessionNameForWindows);
        reader.Anonymous1.ProcessTraceMode = ProcessTraceModeRealTime | ProcessTraceModeEventRecord;
        reader.Anonymous2.EventRecordCallback = &OnEventFromWindows;
        reader.Context = (void*)GCHandle.ToIntPtr(handleToThis);
        readerHandle = PInvoke.OpenTrace(ref reader);
        if (readerHandle.Value == InvalidProcessTraceHandle)
        {
            WIN32_ERROR openError = (WIN32_ERROR)Marshal.GetLastPInvokeError();
            return openError == WIN32_ERROR.NO_ERROR ? WIN32_ERROR.ERROR_GEN_FAILURE : openError;
        }

        // ProcessTrace does not return until the reader is closed or the session ends,
        // so it has a thread of its own. A background thread: it never keeps the app alive.
        PROCESSTRACE_HANDLE handleForThread = readerHandle;
        readerThread = new Thread(() => PInvoke.ProcessTrace(new ReadOnlySpan<PROCESSTRACE_HANDLE>(in handleForThread), null, null))
        {
            IsBackground = true,
            Name = "DNS Guardian: reads lookups that ended in 'no such name'",
        };
        readerThread.Start();
        return WIN32_ERROR.NO_ERROR;
    }

    /// <summary>Called by Windows on the reading thread, once for each event that passed the session's filter.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEventFromWindows(EVENT_RECORD* eventRecord)
    {
        // An exception must never travel back into Windows' code: it would end the app.
#pragma warning disable CA1031
        try
        {
            if (eventRecord is null
                || eventRecord->EventHeader.EventDescriptor.Id != DnsLookupEventTracing.QueryCompletedEventId
                || eventRecord->UserContext is null
                || eventRecord->UserData is null
                || GCHandle.FromIntPtr((nint)eventRecord->UserContext).Target is not DnsLookupEventListener listener)
            {
                return;
            }

            FailedLookup? failedLookup = QueryCompletedEvent.TryReadFailedLookup(
                new ReadOnlySpan<byte>(eventRecord->UserData, eventRecord->UserDataLength),
                eventRecord->EventHeader.ProcessId,
                DateTimeOffset.UtcNow);
            if (failedLookup is not null)
            {
                listener.reportFailedLookup(failedLookup);
            }
        }
        catch (Exception)
        {
            // One event is lost. The next is handled as usual.
        }
#pragma warning restore CA1031
    }

    private void StopSessionByName()
    {
        EVENT_TRACE_PROPERTIES* properties = AllocateSessionProperties();
        try
        {
            fixed (char* sessionNamePointer = sessionName)
            {
                // "Not found" is fine: there was nothing to stop.
                PInvoke.ControlTrace(0, new PCWSTR(sessionNamePointer), properties, EVENT_TRACE_CONTROL.EVENT_TRACE_CONTROL_STOP);
            }
        }
        finally
        {
            NativeMemory.Free(properties);
        }
    }

    /// <summary>
    /// The structure Windows reads a session's settings from and writes its state to. The
    /// session's name is stored behind it, at the offset the structure names, so the
    /// block is larger than the structure.
    /// </summary>
    private EVENT_TRACE_PROPERTIES* AllocateSessionProperties()
    {
        int bufferSize = sizeof(EVENT_TRACE_PROPERTIES) + ((sessionName.Length + 1) * sizeof(char));
        EVENT_TRACE_PROPERTIES* properties = (EVENT_TRACE_PROPERTIES*)NativeMemory.AllocZeroed((nuint)bufferSize);
        properties->Wnode.BufferSize = (uint)bufferSize;
        properties->Wnode.Flags = WnodeFlagTracedGuid;
        properties->LoggerNameOffset = (uint)sizeof(EVENT_TRACE_PROPERTIES);
        return properties;
    }
}
