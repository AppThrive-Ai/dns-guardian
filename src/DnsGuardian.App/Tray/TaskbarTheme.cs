using Microsoft.Win32;

namespace DnsGuardian.App.Tray;

/// <summary>
/// Whether the Windows taskbar is light or dark, so that the notification-area icon can
/// be drawn in colors that stand out on it.
/// </summary>
/// <remarks>
/// Windows has no documented function for this. The value read here is the one Windows
/// Settings writes for "Choose your default Windows mode"; it is separate from the app
/// mode, which decides the window's theme. Reading it needs no administrator rights and
/// changes nothing. When it cannot be read the taskbar is taken to be dark, the Windows 11
/// default.
/// </remarks>
internal static class TaskbarTheme
{
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string SystemUsesLightThemeValueName = "SystemUsesLightTheme";

    /// <summary>The ending of an icon or image file name that is drawn for a light taskbar.</summary>
    internal const string LightTaskbarFileNameSuffix = "OnLightTaskbar";

    /// <summary>True when the taskbar is light.</summary>
    internal static bool IsLight()
    {
        try
        {
            using RegistryKey? personalizeKey = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, writable: false);
            return personalizeKey?.GetValue(SystemUsesLightThemeValueName) is int systemUsesLightTheme && systemUsesLightTheme != 0;
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
