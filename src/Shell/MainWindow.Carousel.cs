using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private readonly DispatcherTimer _carousel = new() { Interval = TimeSpan.FromSeconds(5) };
    private string[] _landscapes = [];
    private int _slide = -1;
    private int _generation;

    private void SetupCarousel()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Backgrounds");
        string[] names =
        [
            "01-k7xr11.jpg", "02-6od72q.jpg", "03-qz2qgd.jpg", "04-pk95j9.jpg",
            "05-9mde8k.jpg", "06-8o5pko.jpg", "07-x86w7l.jpg", "08-o35wl9.jpg",
            "09-q2z53r.jpg", "10-j57qzm.jpg", "11-ox8jvp.jpg", "12-9md8mk.jpg",
            "13-dgym1m.jpg", "14-p8zgp3.jpg", "15-lm1282.jpg", "16-zm6v1v.jpg",
            "17-xlg3qz.jpg", "18-zm63wo.jpg", "19-83mpxj.jpg", "20-kw6x3m.png"
        ];
        _landscapes = names.Select(name => Path.Combine(folder, name)).Where(File.Exists).ToArray();
        if (_landscapes.Length == 0) return;

        _carousel.Tick += AdvanceBackground;
        Overview.IsVisibleChanged += (_, _) => UpdateCarousel();
        StateChanged += (_, _) => UpdateCarousel();
        UpdateCarousel();
    }

    private void StopRotation()
    {
        _carousel.Stop();
        _generation++;
        Incoming.BeginAnimation(OpacityProperty, null);
        Incoming.Fill = null;
    }

    private void UpdateCarousel()
    {
        StopRotation();
        if (_landscapes.Length == 0 || WindowState == WindowState.Minimized || !Pages.IsVisible) return;

        if (_slide < 0) AdvanceBackground(this, EventArgs.Empty);
        if (Overview.IsVisible && _landscapes.Length > 1)
            _carousel.Start();
    }

    private async void AdvanceBackground(object? sender, EventArgs e)
    {
        int generation = ++_generation;
        int start = _slide + 1;
        var dpi = VisualTreeHelper.GetDpi(Landscape);
        var width = (int)Math.Clamp(Math.Ceiling(Math.Max(Landscape.ActualWidth,
            Landscape.ActualHeight * 16 / 9) * dpi.DpiScaleX), 960, 2048);
        for (int offset = 0; offset < _landscapes.Length; offset++)
        {
            int next = (start + offset) % _landscapes.Length;
            if (next == _slide) return;
            var brush = await Task.Run(() => TryLoadLandscape(_landscapes[next], width));
            if (generation != _generation || !IsLoaded) return;
            if (brush == null) continue;
            if (_slide < 0 || !AnimationsEnabled || !Overview.IsVisible)
            {
                _slide = next;
                Landscape.Background = brush;
                return;
            }

            Incoming.Fill = brush;
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(2))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };
            Timeline.SetDesiredFrameRate(fade, 30);
            fade.Completed += (_, _) =>
            {
                if (generation != _generation) return;
                _slide = next;
                Landscape.Background = brush;
                Incoming.BeginAnimation(OpacityProperty, null);
                Incoming.Fill = null;
            };
            Incoming.BeginAnimation(OpacityProperty, fade);
            return;
        }
    }

    private static ImageBrush? TryLoadLandscape(string path, int width)
    {
        try { return LoadLandscape(path, width); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static ImageBrush LoadLandscape(string path, int width)
    {
        using var file = File.OpenRead(path);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = width;
        bitmap.StreamSource = file;
        bitmap.EndInit();
        bitmap.Freeze();
        var brush = new ImageBrush(bitmap)
        {
            Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right, AlignmentY = AlignmentY.Top
        };
        brush.Freeze();
        return brush;
    }
}
