using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace DnsGuardian.App;

/// <summary>
/// Asks Windows for the name of the app that opens web addresses, to say where the
/// link to Quad9's check page opens (request 17, part H).
/// </summary>
/// <remarks>
/// One documented lookup of Windows' default-app association for "https"
/// (AssocQueryString, friendly app name). Nothing else is learned of the browser: no
/// file of a browser's profile or installation is read, no setting or policy of one,
/// no list of installed browsers is made, and no browser is started by the path of
/// its program. The name is shown and never kept.
/// </remarks>
internal static class DefaultBrowserName
{
    /// <summary>The longest name read. A longer one is not shown.</summary>
    private const int LongestName = 128;

    /// <summary>
    /// The name Windows gives, such as "Microsoft Edge", or null when Windows gives
    /// none. Reads only; changes nothing.
    /// </summary>
    internal static string? Read()
    {
        Span<char> name = stackalloc char[LongestName];
        uint length = (uint)name.Length;
        global::Windows.Win32.Foundation.HRESULT result = PInvoke.AssocQueryString(
            ASSOCF.ASSOCF_NONE,
            ASSOCSTR.ASSOCSTR_FRIENDLYAPPNAME,
            "https",
            "open",
            name,
            ref length);
        if (result.Failed || length <= 1)
        {
            return null;
        }

        // The length Windows reports counts the terminating null character.
        string text = new string(name[..(int)Math.Min(length, (uint)name.Length)]).TrimEnd((char)0).Trim();
        return text.Length == 0 ? null : text;
    }
}
