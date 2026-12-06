using DnsGuardian.Core.Profiles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DnsGuardian.Windows.Security;

/// <summary>
/// The window in which the elevated helper asks an administrator to confirm the servers of
/// a provider the user added.
/// </summary>
/// <remarks>
/// SECURITY: this window is the approval that makes a user-added provider usable by
/// elevated code. It is shown by the elevated helper itself, so a program without
/// administrator rights can neither change what it says nor press its buttons (Windows
/// blocks input from lower-privileged programs to elevated windows). It shows the exact
/// addresses that will be written, and "No" is the default button.
/// </remarks>
public static class AdministratorConfirmationWindow
{
    /// <summary>
    /// Shows the provider's details and asks whether to use them. Blocks until answered.
    /// Returns true only for an explicit "Yes".
    /// </summary>
    public static bool AskToApprove(DnsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        MESSAGEBOX_RESULT answer = PInvoke.MessageBox(
            HWND.Null,
            ComposeQuestion(profile),
            "DNS Guardian: confirm DNS provider",
            MESSAGEBOX_STYLE.MB_YESNO
                | MESSAGEBOX_STYLE.MB_ICONWARNING
                | MESSAGEBOX_STYLE.MB_DEFBUTTON2
                | MESSAGEBOX_STYLE.MB_SETFOREGROUND
                | MESSAGEBOX_STYLE.MB_TOPMOST);

        return answer == MESSAGEBOX_RESULT.IDYES;
    }

    /// <summary>The text of the question. Separate so that tests can read it.</summary>
    internal static string ComposeQuestion(DnsProfile profile)
    {
        string blankLine = Environment.NewLine + Environment.NewLine;
        return "DNS Guardian was asked to send this PC's DNS lookups to a provider that was added by hand:"
            + blankLine
            + "Name: " + profile.DisplayName + Environment.NewLine
            + "DNS servers: " + string.Join(", ", profile.AllResolvers) + Environment.NewLine
            + "DNS over HTTPS address: " + profile.DnsOverHttpsTemplate
            + blankLine
            + "Whoever runs these servers can see which websites this PC looks up and can decide where they lead. DNS Guardian cannot vouch for them. Say Yes only if you added this provider yourself and the details match what the provider publishes."
            + blankLine
            + "Use these DNS servers? You are asked once for these servers; after that DNS Guardian can set them again without this question.";
    }
}
