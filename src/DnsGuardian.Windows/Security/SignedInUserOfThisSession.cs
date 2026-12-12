using System.Diagnostics;
using System.Security.Principal;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.RemoteDesktop;

namespace DnsGuardian.Windows.Security;

/// <summary>
/// Finds the person who is signed in to the Windows session this process runs in, by
/// asking Windows. Read-only.
/// </summary>
/// <remarks>
/// <para>
/// SECURITY BOUNDARY. The elevated helper uses this to decide whom a permission is for.
/// It must not take that from the program that started it, and it cannot take it from
/// its own identity either: when a standard user asks and an administrator types their
/// credentials at the Windows prompt, the helper runs as that administrator; with
/// Administrator Protection on, it runs as an account Windows manages. In each case the
/// helper still runs in the session of the person at the keyboard, because Windows
/// starts an elevated program in the session that asked.
/// </para>
/// <para>
/// So the two facts used are ones the caller cannot choose: the session this process is
/// in (read from this process, set by Windows when it started it), and the account that
/// signed in to that session (read from the session, with
/// <c>WTSQuerySessionInformation</c>). A program can start the helper only in its own
/// session, so the answer is always the person in whose session the Windows prompt was
/// shown and approved.
/// </para>
/// <para>
/// NOT SEEN: on 2026-12-11 this returned the right account on a PC where the same
/// account approved the prompt. The two cases above rest on how Windows is documented to
/// work and are steps of the acceptance checklist. When Windows names no account, or
/// names something that is not a person's account, the answer is null and the caller
/// changes nothing.
/// </para>
/// </remarks>
public static class SignedInUserOfThisSession
{
    /// <summary>
    /// The security identifier of the account signed in to this process's session, or
    /// null when Windows does not name one.
    /// </summary>
    public static SecurityIdentifier? TryFind()
    {
        uint sessionId;
        using (Process thisProcess = Process.GetCurrentProcess())
        {
            sessionId = (uint)thisProcess.SessionId;
        }

        string? userName = TryReadSessionText(sessionId, WTS_INFO_CLASS.WTSUserName);
        string? domainName = TryReadSessionText(sessionId, WTS_INFO_CLASS.WTSDomainName);
        if (string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(domainName))
        {
            // Session 0, where services run, has no signed-in person.
            return null;
        }

        try
        {
            SecurityIdentifier account = (SecurityIdentifier)new NTAccount(domainName, userName).Translate(typeof(SecurityIdentifier));
            return IsAPersonsAccount(account) ? account : null;
        }
        catch (Exception exception) when (exception is IdentityNotMappedException or SystemException)
        {
            return null;
        }
    }

    /// <summary>
    /// True for the identifier of an account of this PC or of a domain (S-1-5-21-…) or of
    /// Microsoft Entra ID (S-1-12-1-…). Never a group that Windows defines, such as
    /// Everyone or Users: a permission for one of those would reach far more than one person.
    /// </summary>
    internal static bool IsAPersonsAccount(SecurityIdentifier account)
    {
        return account.AccountDomainSid is not null
            || account.Value.StartsWith("S-1-12-1-", StringComparison.Ordinal);
    }

    private static unsafe string? TryReadSessionText(uint sessionId, WTS_INFO_CLASS informationClass)
    {
        if (!PInvoke.WTSQuerySessionInformation(HANDLE.Null, sessionId, informationClass, out PWSTR text, out _))
        {
            return null;
        }

        try
        {
            return text.ToString();
        }
        finally
        {
            PInvoke.WTSFreeMemory(text.Value);
        }
    }
}
