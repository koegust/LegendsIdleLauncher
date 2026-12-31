using System.Windows;
using Screen = System.Windows.Forms.Screen;
using System.Windows.Interop;
using Button = System.Windows.Controls.Button;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private string? _monitor;
    private volatile int _sampleMs = 1500;
    private bool AnimationsEnabled => SystemParameters.ClientAreaAnimation && Effects?.IsChecked != false;
    private static readonly int[] Rates = [1000, 1500, 3000, 5000];

    private static int Index(Button button) => button.Tag is int i ? i : 0;

    private static void Choice(Button button, int index, params string[] labels)
    {
        index = Math.Clamp(index, 0, labels.Length - 1);
        button.Tag = index;
        button.Content = labels[index] + "   ›";
    }

    private void SetChoices(Preferences p)
    {
        _monitor = p.Monitor;
        _sampleMs = Rates.Contains(p.Interval) ? p.Interval : 1500;
        ExitMode.Tag = p.CloseToTray ? 2 : p.ConfirmExit ? 1 : 0;
        DisplayMode.Tag = p.Mode ?? (p.AutoFull ? 2 : p.Remember && p.Maximized ? 1 : 0);
        Preset.Tag = p.Profile;
        RenderChoices();
    }

    private void RenderChoices()
    {
        Choice(ExitMode, Index(ExitMode), "Encerrar", "Perguntar", "Bandeja");
        Choice(DisplayMode, Index(DisplayMode), "Janela", "Maximizado", "Tela cheia");
        Choice(Preset, Index(Preset), "Equilibrado", "Econômico", "Personalizado");
        Choice(Rate, Array.IndexOf(Rates, _sampleMs), "1 s", "1,5 s", "3 s", "5 s");
        int screen = Array.FindIndex(Screen.AllScreens, s => s.DeviceName == _monitor);
        DisplayTarget.Content = screen < 0 ? "Automático   ›" : $"Monitor {screen + 1}   ›";
    }

    private void Customize(object sender, RoutedEventArgs e)
    {
        Preset.Tag = 2;
        RenderChoices();
    }

    private void NextChoice(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        if (button == DisplayTarget)
        {
            var screens = Screen.AllScreens;
            int next = Array.FindIndex(screens, s => s.DeviceName == _monitor) + 1;
            _monitor = screens.ElementAtOrDefault(next)?.DeviceName;
        }
        else if (button == Rate)
        {
            _sampleMs = Rates[(Index(Rate) + 1) % Rates.Length];
            Preset.Tag = 2;
        }
        else
        {
            button.Tag = (Index(button) + 1) % 3;
            if (button == Preset && Index(Preset) != 2)
            {
                bool economy = Index(Preset) == 1;
                LowMemory.IsChecked = economy;
                Effects.IsChecked = !economy;
                _sampleMs = economy ? 3000 : 1500;
            }
        }
        RenderChoices();
    }

    private void PlaceOnMonitor()
    {
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _monitor);
        if (screen == null) return;
        var area = screen.WorkingArea;
        var handle = new WindowInteropHelper(this).Handle;
        if (Screen.FromHandle(handle).DeviceName == _monitor && Remember.IsChecked == true && !_gameBounds.IsEmpty) return;
        // Screen coordinates are physical pixels, including on mixed-DPI desktops.
        MoveWindowToScreen(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, 0x0015);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        Width = Math.Min(Width, area.Width / dpi.DpiScaleX);
        Height = Math.Min(Height, area.Height / dpi.DpiScaleY);
        MoveWindowToScreen(handle, IntPtr.Zero, area.Left + (int)((area.Width - Width * dpi.DpiScaleX) / 2),
            area.Top + (int)((area.Height - Height * dpi.DpiScaleY) / 2), 0, 0, 0x0015);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowPos")]
    private static extern bool MoveWindowToScreen(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}