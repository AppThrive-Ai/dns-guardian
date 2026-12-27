using System.Text;
using DnsGuardian.Core.HostsFile;
using Microsoft.Win32;

namespace DnsGuardian.Windows.HostsFile;

/// <summary>
/// Reads the hosts file so that the lookup view can draw the stop where Windows answers
/// a name from it. Needs no administrator rights: the file is readable by any user.
/// Writes nothing, keeps nothing, and is called only when that page is opened.
/// </summary>
public static class WindowsHostsFileReader
{
    /// <summary>
    /// Windows' own place for the file is a registry value, which a PC may change from
    /// its default; reading it avoids guessing the folder. A file larger than this is
    /// not read: such a file is a blocklist, not a person's few names, and the view
    /// says it left it out.
    /// </summary>
    private const long LargestFileReadInBytes = 8 * 1024 * 1024;

    /// <summary>Reads the file, or returns null when it cannot be read or is too large.</summary>
    public static HostsFileReading? Read()
    {
        try
        {
            string folder = ReadFolder();
            string path = Path.Combine(Environment.ExpandEnvironmentVariables(folder), "hosts");
            FileInfo file = new(path);
            if (!file.Exists)
            {
                return new HostsFileReading([]);
            }

            if (file.Length > LargestFileReadInBytes)
            {
                return null;
            }

            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return HostsFileReading.Parse(reader.ReadToEnd());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static string ReadFolder()
    {
        using RegistryKey? parameters = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters");
        return parameters?.GetValue("DataBasePath") as string
            ?? Path.Combine(Environment.SystemDirectory, "drivers", "etc");
    }
}
