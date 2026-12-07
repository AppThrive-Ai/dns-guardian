using System.IO.Pipes;
using Windows.Win32;

namespace DnsGuardian.Windows.ElevatedHelper;

/// <summary>
/// Identifies the process at the other end of a named pipe.
/// </summary>
/// <remarks>
/// Defence in depth, not a security boundary. The process identifier comes from Windows, but
/// the executable path of another process is read from memory that process controls, and a
/// process running as the same user can also inject code into the genuine app. These checks
/// stop accidental and casual misuse only.
/// </remarks>
public static class NamedPipePeerIdentity
{
    /// <summary>Returns the process identifier of the client connected to a server pipe, or null if Windows cannot provide it.</summary>
    public static int? TryGetClientProcessId(NamedPipeServerStream serverPipe)
    {
        ArgumentNullException.ThrowIfNull(serverPipe);
        return PInvoke.GetNamedPipeClientProcessId(serverPipe.SafePipeHandle, out uint clientProcessId)
            ? (int)clientProcessId
            : null;
    }

    /// <summary>Returns the process identifier of the server a client pipe is connected to, or null if Windows cannot provide it.</summary>
    public static int? TryGetServerProcessId(NamedPipeClientStream clientPipe)
    {
        ArgumentNullException.ThrowIfNull(clientPipe);
        return PInvoke.GetNamedPipeServerProcessId(clientPipe.SafePipeHandle, out uint serverProcessId)
            ? (int)serverProcessId
            : null;
    }

    /// <summary>
    /// True when the given process was started from exactly the expected executable file.
    /// Any failure to determine the path counts as "not the expected executable".
    /// </summary>
    public static bool IsProcessRunningExecutable(int processId, string expectedExecutablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedExecutablePath);

        string? actualExecutablePath = TryGetProcessExecutablePath(processId);

        return actualExecutablePath is not null
            && string.Equals(
                Path.GetFullPath(actualExecutablePath),
                Path.GetFullPath(expectedExecutablePath),
                StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Asks Windows for the executable file of a process.
    /// </summary>
    /// <remarks>
    /// Uses <c>QueryFullProcessImageName</c> with the "limited information" right. Unlike
    /// reading the process's module list, this also works when the other process belongs to
    /// a different account, which is the case with Windows Administrator Protection and when
    /// a standard user elevates with another administrator's credentials.
    /// </remarks>
    private static string? TryGetProcessExecutablePath(int processId)
    {
        using Microsoft.Win32.SafeHandles.SafeFileHandle processHandle = PInvoke.OpenProcess_SafeHandle(
            global::Windows.Win32.System.Threading.PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION,
            bInheritHandle: false,
            (uint)processId);
        if (processHandle.IsInvalid)
        {
            return null;
        }

        const int MaximumPathLength = 32767;
        char[] pathBuffer = new char[MaximumPathLength];
        uint pathLength = (uint)pathBuffer.Length;
        bool succeeded = PInvoke.QueryFullProcessImageName(
            processHandle,
            global::Windows.Win32.System.Threading.PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32,
            pathBuffer,
            ref pathLength);

        return succeeded ? new string(pathBuffer, 0, (int)pathLength) : null;
    }
}
