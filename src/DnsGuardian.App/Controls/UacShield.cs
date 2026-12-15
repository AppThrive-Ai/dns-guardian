using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DnsGuardian.App.Controls;

/// <summary>
/// The shield Windows draws on a button that leads to its prompt for approval, read from
/// Windows at run time and shown 16 by 16 device-independent pixels.
/// </summary>
/// <remarks>
/// <para>
/// The picture is the stock icon <c>SIID_SHIELD</c>, so it follows whatever Windows draws
/// for it and no copy of it ships with the app. It is read at 16 times the display scale
/// of the window the control is in, rounded, and read again when that scale changes, so
/// it is sharp on every monitor. It is a colored picture on purpose: Windows keeps it
/// colored in a contrast theme too. When Windows returns no icon, the control shows the
/// outline shield of the Segoe icon font (glyph EA18) instead.
/// </para>
/// <para>
/// A screen reader does not see the control. Each button carries its own accessible name.
/// </para>
/// </remarks>
public sealed partial class UacShield : UserControl
{
    private const double SizeInDeviceIndependentPixels = 16;

    private readonly Image shieldImage = new()
    {
        Width = SizeInDeviceIndependentPixels,
        Height = SizeInDeviceIndependentPixels,
        Stretch = Stretch.Uniform,
    };

    private readonly FontIcon fallbackGlyph = new()
    {
        Glyph = "",
        FontSize = 14,
    };

    private XamlRoot? observedRoot;
    private int shownSizeInPixels;

    /// <summary>Creates the control. The icon is read when the control is loaded.</summary>
    public UacShield()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        AutomationProperties.SetAccessibilityView(shieldImage, AccessibilityView.Raw);
        AutomationProperties.SetAccessibilityView(fallbackGlyph, AccessibilityView.Raw);
        IsTabStop = false;
        Content = fallbackGlyph;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs routedEventArguments)
    {
        if (XamlRoot is null)
        {
            return;
        }

        observedRoot = XamlRoot;
        observedRoot.Changed += OnXamlRootChanged;
        ShowShieldForCurrentScale();
    }

    private void OnUnloaded(object sender, RoutedEventArgs routedEventArguments)
    {
        if (observedRoot is not null)
        {
            observedRoot.Changed -= OnXamlRootChanged;
            observedRoot = null;
        }
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs eventArguments)
    {
        ShowShieldForCurrentScale();
    }

    private void ShowShieldForCurrentScale()
    {
        if (observedRoot is null)
        {
            return;
        }

        int sizeInPixels = (int)Math.Round(SizeInDeviceIndependentPixels * observedRoot.RasterizationScale);
        if (sizeInPixels == shownSizeInPixels)
        {
            return;
        }

        WriteableBitmap? shieldBitmap = TryReadShieldBitmap(sizeInPixels);
        if (shieldBitmap is null)
        {
            shownSizeInPixels = 0;
            Content = fallbackGlyph;
            return;
        }

        shieldImage.Source = shieldBitmap;
        shownSizeInPixels = sizeInPixels;
        Content = shieldImage;
    }

    /// <summary>
    /// Reads the stock shield at the given size and returns it as a premultiplied BGRA
    /// bitmap, or null when Windows gives no icon. Every handle taken is released here.
    /// </summary>
    private static unsafe WriteableBitmap? TryReadShieldBitmap(int sizeInPixels)
    {
        if (sizeInPixels < 1)
        {
            return null;
        }

        SHSTOCKICONINFO stockIconInformation = new() { cbSize = (uint)sizeof(SHSTOCKICONINFO) };
        if (PInvoke.SHGetStockIconInfo(SHSTOCKICONID.SIID_SHIELD, SHGSI_FLAGS.SHGSI_ICONLOCATION, ref stockIconInformation).Failed)
        {
            return null;
        }

        HICON iconHandle = default;
        HICON unusedSmallIconHandle = default;
        try
        {
            // The low word of the last argument is the size of the large icon, the high
            // word that of the small one. Both are asked for the same size.
            uint sizes = (uint)sizeInPixels | ((uint)sizeInPixels << 16);
            fixed (char* iconFilePath = stockIconInformation.szPath.AsSpan())
            {
                if (PInvoke.SHDefExtractIcon(iconFilePath, stockIconInformation.iIcon, 0, &iconHandle, &unusedSmallIconHandle, sizes).Failed
                    || iconHandle.IsNull)
                {
                    return null;
                }
            }

            return ConvertIconToBitmap(iconHandle);
        }
        finally
        {
            if (!iconHandle.IsNull)
            {
                _ = PInvoke.DestroyIcon(iconHandle);
            }

            if (!unusedSmallIconHandle.IsNull)
            {
                _ = PInvoke.DestroyIcon(unusedSmallIconHandle);
            }
        }
    }

    private static unsafe WriteableBitmap? ConvertIconToBitmap(HICON iconHandle)
    {
        if (!PInvoke.GetIconInfo(new DestroyIconSafeHandle(iconHandle, ownsHandle: false), out ICONINFO iconInformation))
        {
            return null;
        }

        HDC deviceContext = default;
        try
        {
            if (iconInformation.hbmColor.IsNull)
            {
                return null;
            }

            BITMAP colorBitmap = default;
            if (PInvoke.GetObject(iconInformation.hbmColor, sizeof(BITMAP), &colorBitmap) == 0
                || colorBitmap.bmWidth < 1
                || colorBitmap.bmHeight < 1)
            {
                return null;
            }

            int width = colorBitmap.bmWidth;
            int height = colorBitmap.bmHeight;
            deviceContext = PInvoke.GetDC(HWND.Null);
            if (deviceContext.IsNull)
            {
                return null;
            }

            byte[] pixels = ReadBitmapAsTopDownBgra(deviceContext, iconInformation.hbmColor, width, height);
            if (pixels.Length == 0)
            {
                return null;
            }

            // An icon without an alpha channel carries its shape in the mask instead
            // (a set mask bit is transparent). A modern shield has alpha and needs none.
            if (!HasAnyAlpha(pixels))
            {
                byte[] maskPixels = iconInformation.hbmMask.IsNull
                    ? []
                    : ReadBitmapAsTopDownBgra(deviceContext, iconInformation.hbmMask, width, height);
                for (int offset = 0; offset < pixels.Length; offset += 4)
                {
                    bool isTransparent = maskPixels.Length != 0 && maskPixels[offset] != 0;
                    pixels[offset + 3] = isTransparent ? (byte)0 : (byte)255;
                }
            }

            // WriteableBitmap holds premultiplied BGRA; an icon's alpha is straight.
            for (int offset = 0; offset < pixels.Length; offset += 4)
            {
                int alpha = pixels[offset + 3];
                pixels[offset] = (byte)((pixels[offset] * alpha + 127) / 255);
                pixels[offset + 1] = (byte)((pixels[offset + 1] * alpha + 127) / 255);
                pixels[offset + 2] = (byte)((pixels[offset + 2] * alpha + 127) / 255);
            }

            WriteableBitmap bitmap = new(width, height);
            pixels.CopyTo(0, bitmap.PixelBuffer, 0, pixels.Length);
            bitmap.Invalidate();
            return bitmap;
        }
        finally
        {
            if (!deviceContext.IsNull)
            {
                _ = PInvoke.ReleaseDC(HWND.Null, deviceContext);
            }

            if (!iconInformation.hbmColor.IsNull)
            {
                _ = PInvoke.DeleteObject(iconInformation.hbmColor);
            }

            if (!iconInformation.hbmMask.IsNull)
            {
                _ = PInvoke.DeleteObject(iconInformation.hbmMask);
            }
        }
    }

    private static unsafe byte[] ReadBitmapAsTopDownBgra(HDC deviceContext, HBITMAP bitmapHandle, int width, int height)
    {
        BITMAPINFO bitmapInformation = default;
        bitmapInformation.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        bitmapInformation.bmiHeader.biWidth = width;
        bitmapInformation.bmiHeader.biHeight = -height; // negative: rows from the top
        bitmapInformation.bmiHeader.biPlanes = 1;
        bitmapInformation.bmiHeader.biBitCount = 32;

        byte[] pixels = new byte[width * height * 4];
        fixed (byte* pixelBuffer = pixels)
        {
            int rowsRead = PInvoke.GetDIBits(deviceContext, bitmapHandle, 0, (uint)height, pixelBuffer, &bitmapInformation, DIB_USAGE.DIB_RGB_COLORS);
            return rowsRead == height ? pixels : [];
        }
    }

    private static bool HasAnyAlpha(byte[] bgraPixels)
    {
        for (int offset = 3; offset < bgraPixels.Length; offset += 4)
        {
            if (bgraPixels[offset] != 0)
            {
                return true;
            }
        }

        return false;
    }
}
