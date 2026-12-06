using System.Diagnostics;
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

        try
        {
            using Process process = Process.GetProcessById(processId);
            string? actualExecutablePath = process.MainModule?.FileName;

            return actualExecutablePath is not null
                && string.Equals(
                    Path.GetFullPath(actualExecutablePath),
                    Path.GetFullPath(expectedExecutablePath),
                    StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
