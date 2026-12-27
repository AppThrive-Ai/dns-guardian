namespace DnsGuardian.Core.HostsFile;

/// <summary>
/// The names the Windows hosts file answers on this PC, read to draw one stop of the
/// lookup view. Held in memory for as long as that page is open: never written to a
/// file, a log, History or a notification (owner, 2026-12-27).
/// </summary>
/// <param name="Names">Every name of an active entry, lower case, once each.</param>
public sealed record HostsFileReading(IReadOnlyList<string> Names)
{
    /// <summary>How many names the file's active entries give.</summary>
    public int NameCount => Names.Count;

    /// <summary>True when an active entry gives this name. Windows compares names without regard to case.</summary>
    public bool Answers(string name)
    {
        return Names.Contains(name.Trim().TrimEnd('.').ToLowerInvariant(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Reads the file's text: a line of an address and one or more names, with # starting
    /// a comment. A line that is blank, a comment, or an address with no name is no entry.
    /// </summary>
    /// <param name="fileText">The whole file.</param>
    public static HostsFileReading Parse(string fileText)
    {
        ArgumentNullException.ThrowIfNull(fileText);

        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (string rawLine in fileText.Split('\n'))
        {
            string line = rawLine;
            int commentStart = line.IndexOf('#', StringComparison.Ordinal);
            if (commentStart >= 0)
            {
                line = line[..commentStart];
            }

            string[] parts = line.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !System.Net.IPAddress.TryParse(parts[0], out _))
            {
                continue;
            }

            foreach (string name in parts.Skip(1))
            {
                names.Add(name.TrimEnd('.').ToLowerInvariant());
            }
        }

        return new HostsFileReading([.. names]);
    }
}
