using System.Windows;
using System.Windows.Media.Imaging;
using Pokebar.DesktopPet.Interop;

namespace Pokebar.DesktopPet;

/// <summary>
/// Transparent overlay window that floats above the pet while it "carries" a desktop icon.
/// Displays the real icon image extracted from the file system via SHGetFileInfo,
/// with a coloured fallback box when extraction is not possible.
/// </summary>
public partial class IconOverlayWindow : Window
{
    public IconOverlayWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Transparent, click-through, hidden from Alt-Tab
        WindowHelper.MakeTransparentWindow(this);
        WindowHelper.SetClickThrough(this, true);
    }

    /// <summary>
    /// Show the overlay at the given screen position.
    /// Pass <paramref name="iconBitmap"/> to display the real icon image;
    /// pass <c>null</c> to show the fallback coloured box.
    /// </summary>
    public void ShowAt(int screenX, int screenY, BitmapSource? iconBitmap = null)
    {
        Left = screenX - 24;   // centre the 48-px window on the carry position
        Top  = screenY - 24;

        if (iconBitmap != null)
        {
            IconImage.Source     = iconBitmap;
            IconImage.Visibility = Visibility.Visible;
            FallbackVisual.Visibility = Visibility.Collapsed;
        }
        else
        {
            IconImage.Visibility      = Visibility.Collapsed;
            FallbackVisual.Visibility = Visibility.Visible;
        }

        Show();
    }

    /// <summary>Move the overlay to a new screen position.</summary>
    public void MoveTo(int screenX, int screenY)
    {
        Left = screenX - 24;
        Top  = screenY - 24;
    }

    /// <summary>Hide the overlay and release the icon image.</summary>
    public void HideOverlay()
    {
        Hide();
        IconImage.Source = null;   // release the bitmap reference
    }
}
