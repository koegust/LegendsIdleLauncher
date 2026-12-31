using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private readonly DispatcherTimer _pingTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Stopwatch _frameTime = new();
    private TimeSpan _lastFrame;
    private int _frames;
    private int _pingSession;
    private bool _metricsClosed;
    private CancellationTokenSource? _usageSession;

    private void ResizeCaption(object sender, SizeChangedEventArgs e) => FitCaption(e.NewSize.Width);

    private void FitCaption(double width)
    {
        int count = !_inGame
            ? 0 : new[] { FpsSwitch, PingSwitch, CpuSwitch, GpuSwitch }.Count(s => s.IsChecked == true);
        bool compact = width - count * 76 < 575 && count > 2;
        MetricValues.Rows = compact ? 2 : 1;
        MetricValues.Margin = count == 0 ? default : new Thickness(10, 0, -6, 0);
        MetricValues.Width = compact ? 132 : count * 76;
        System.Windows.Documents.TextElement.SetFontSize(MetricValues, compact ? 10 : 12);
        double available = width - MetricValues.Width - (Bell.Visibility == Visibility.Visible ? Bell.Width : 0);
        ToolsCaption.Visibility = available < 890 ? Visibility.Collapsed : Visibility.Visible;
        LivesCaption.Visibility = available < 805 ? Visibility.Collapsed : Visibility.Visible;
        CaptionText.Visibility = available < 765 ? Visibility.Collapsed : Visibility.Visible;
        CaptionLogo.Visibility = available < 650 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetupMetrics()
    {
        Caption.IsVisibleChanged += (_, _) => UpdateMetrics();
        StateChanged += (_, _) => UpdateMetrics();
        _pingTimer.Tick += (_, _) => MeasurePing();
    }

    private void ChangeMetrics(object sender, RoutedEventArgs e)
    {
        UpdateMetrics();
        SaveWindow();
    }

    private void UpdateMetrics()
    {
        FitCaption(Caption.ActualWidth);
        bool visible = _inGame && !_metricsClosed && Caption.IsVisible && WindowState != WindowState.Minimized;
        if (!visible) MetricsButton.IsChecked = false;
        bool fps = visible && FpsSwitch.IsChecked == true;
        bool ping = visible && PingSwitch.IsChecked == true;
        UpdateHardware(visible && CpuSwitch.IsChecked == true, visible && GpuSwitch.IsChecked == true);
        if (fps != _frameTime.IsRunning)
        {
            FpsValue.Visibility = fps ? Visibility.Visible : Visibility.Collapsed;
            if (fps)
            {
                FpsValue.Text = "— FPS";
                _frames = 0;
                _lastFrame = TimeSpan.MinValue;
                _frameTime.Restart();
                CompositionTarget.Rendering += CountFrame;
            }
            else
            {
                CompositionTarget.Rendering -= CountFrame;
                _frameTime.Reset();
            }
        }
        if (ping == _pingTimer.IsEnabled) return;
        _pingSession++;
        PingValue.Visibility = ping ? Visibility.Visible : Visibility.Collapsed;
        if (ping)
        {
            PingValue.Text = "— ms";
            _pingTimer.Start();
            MeasurePing();
        }
        else _pingTimer.Stop();
    }

    private bool _diagnosing;

    private void DiagnosticVisibility(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded) UpdateMetrics();
    }

    private static void Gauge(System.Windows.Controls.ProgressBar bar, System.Windows.Controls.TextBlock text, double? value)
    {
        bar.Value = value ?? 0;
        text.Text = value is double n ? $"{n:0}%" : "—";
    }

    private void UpdateHardware(bool cpu, bool gpu)
    {
        bool diagnostics = !_metricsClosed && Diagnostics.IsVisible && WindowState != WindowState.Minimized;
        if (diagnostics == _diagnosing && cpu == (CpuValue.Visibility == Visibility.Visible) &&
            gpu == (GpuValue.Visibility == Visibility.Visible)) return;
        _usageSession?.Cancel();
        _usageSession = null;
        CpuValue.Visibility = cpu ? Visibility.Visible : Visibility.Collapsed;
        GpuValue.Visibility = gpu ? Visibility.Visible : Visibility.Collapsed;
        _diagnosing = diagnostics;
        if (!cpu && !gpu && !diagnostics) return;
        CpuValue.Text = "CPU —";
        GpuValue.Text = "GPU —";
        _usageSession = new CancellationTokenSource();
        _ = MonitorHardwareAsync(cpu || diagnostics, gpu || diagnostics, diagnostics, _usageSession);
    }

    private async Task MonitorHardwareAsync(bool cpu, bool gpu, bool diagnostics, CancellationTokenSource session)
    {
        var token = session.Token;
        try
        {
            await Task.Run(async () =>
            {
                using var counters = new HardwareUsage(cpu, gpu);
                var memory = diagnostics ? new Microsoft.VisualBasic.Devices.ComputerInfo() : null;
                while (true)
                {
                    await Task.Delay(_sampleMs, token);
                    var usage = counters.Read();
                    double? ram = null;
                    if (memory != null)
                    {
                        try { ram = 100 - 100.0 * memory.AvailablePhysicalMemory / memory.TotalPhysicalMemory; }
                        catch (InvalidOperationException) { }
                    }
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (token.IsCancellationRequested) return;
                        if (_diagnosing)
                        {
                            Gauge(CpuGauge, CpuRead, usage.Cpu);
                            Gauge(GpuGauge, GpuRead, usage.Gpu);
                            Gauge(RamGauge, RamRead, ram);
                        }
                        if (cpu) CpuValue.Text = usage.Cpu is double c ? $"CPU {c:0}%" : "CPU —";
                        if (gpu) GpuValue.Text = usage.Gpu is double g ? $"GPU {g:0}%" : "GPU —";
                    }, DispatcherPriority.Background, token);
                }
            }, token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Debug.WriteLine(ex.Message);
        }
        finally
        {
            if (_usageSession == session) _usageSession = null;
            session.Dispose();
        }
    }

    private void CountFrame(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs frame || frame.RenderingTime == _lastFrame) return;
        _lastFrame = frame.RenderingTime;
        _frames++;
        double seconds = _frameTime.Elapsed.TotalSeconds;
        if (seconds * 1000 < _sampleMs) return;
        FpsValue.Text = $"{_frames / seconds:0} FPS";
        _frames = 0;
        _frameTime.Restart();
    }

    private async void MeasurePing()
    {
        int session = _pingSession;
        string result = "— ms";
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(IPAddress.Parse("1.1.1.1"), 1500);
            if (reply.Status == IPStatus.Success)
                result = reply.RoundtripTime == 0 ? "<1 ms" : $"{reply.RoundtripTime} ms";
        }
        catch (Exception ex) when (ex is PingException or UnauthorizedAccessException or System.Net.Sockets.SocketException)
        {
            // A rede pode bloquear ICMP mesmo com o jogo conectado.
        }
        if (session == _pingSession) PingValue.Text = result;
    }

    private void StopMetrics()
    {
        _metricsClosed = true;
        UpdateMetrics();
    }
}
