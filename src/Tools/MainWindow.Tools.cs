using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private void ToggleTools(object sender, RoutedEventArgs e)
    {
        bool open = !Tools.IsVisible;
        SetLives(false);
        if (!open) return;
        Tools.Open(Multiview);
    }

    // The native WebView2 window sits above WPF. Clip its visible region only,
    // keeping the game's viewport and zoom unchanged behind the opaque drawer.
    [DllImport("gdi32.dll")]
    private static extern nint CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(nint window, nint region, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);

    private nint _clippedGame;

    private void UpdateDrawerClip()
    {
        double width = Tools.IsVisible ? Tools.Width : Lives.IsVisible ? Lives.Width : 0;
        ClipBrowser(_browser, width, ref _clippedGame);
    }

    private void ClipBrowser(Microsoft.Web.WebView2.Wpf.WebView2? view, double drawer, ref nint clipped)
    {
        if (view is not { Handle: var window } || window == 0) return;
        double overlap = HeaderOverContent && view.IsVisible && view.IsDescendantOf(Frame)
            ? Math.Max(0, HeaderStack.ActualHeight - view.TranslatePoint(new Point(), Frame).Y) : 0;
        if (drawer == 0 && overlap == 0)
        {
            if (clipped == window && SetWindowRgn(window, 0, true) != 0) clipped = 0;
            return;
        }
        var dpi = VisualTreeHelper.GetDpi(view);
        int top = (int)Math.Ceiling(overlap * dpi.DpiScaleY);
        int right = (int)Math.Round(Math.Max(0, view.ActualWidth - drawer) * dpi.DpiScaleX);
        int bottom = (int)Math.Ceiling(view.ActualHeight * dpi.DpiScaleY);
        var region = CreateRectRgn(0, top, right, Math.Max(top, bottom));
        if (region == 0) return;
        // Windows takes ownership only when SetWindowRgn succeeds.
        if (SetWindowRgn(window, region, true) == 0) DeleteObject(region);
        else clipped = window;
    }
}
