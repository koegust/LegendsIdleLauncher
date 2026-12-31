using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LegendsIdleLauncher;

public partial class ToolsPanel
{
    private const string StatsFile = "uso.json";
    private readonly Stopwatch _session = new();
    private TimeSpan _counted;
    private Dictionary<DateOnly, double> _days = [];
    private bool _statsWritable = true;
    private long _lastFlush;

    private void LoadStats()
    {
        try
        {
            var path = Path.Combine(Root, StatsFile);
            if (!File.Exists(path)) return;
            var days = JsonSerializer.Deserialize<Dictionary<DateOnly, double>>(File.ReadAllText(path));
            if (days == null || days.Values.Any(n => n < 0 || n > 172800)) throw new JsonException();
            _days = days;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _statsWritable = false;
            StatsWarning.Text = "Histórico indisponível. O arquivo de uso foi preservado.";
        }
    }

    internal void TrackGame(bool active)
    {
        if (_session.IsRunning == active) return;
        if (!active) { Stop(); return; }
        _counted = TimeSpan.Zero;
        _lastFlush = 0;
        _session.Restart();
        _clock.Start();
    }

    private void Tick()
    {
        var elapsed = _session.Elapsed;
        var now = DateTime.Now;
        var cursor = now - (elapsed - _counted);
        while (cursor < now)
        {
            var day = DateOnly.FromDateTime(cursor);
            var end = cursor.Date == now.Date ? now : cursor.Date.AddDays(1);
            _days[day] = _days.GetValueOrDefault(day) + (end - cursor).TotalSeconds;
            cursor = end;
        }
        _counted = elapsed;
        if (StatsPage.IsVisible) RenderStats();
        if (_session.ElapsedMilliseconds - _lastFlush >= 30000) FlushStats();
    }

    private void FlushStats()
    {
        _lastFlush = _session.ElapsedMilliseconds;
        if (!_statsWritable) return;
        try { Store(StatsFile, _days); StatsWarning.Text = ""; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        { StatsWarning.Text = "Não foi possível salvar o tempo de uso."; }
    }

    internal void Stop()
    {
        _clock.Stop();
        if (!_session.IsRunning) return;
        _session.Stop();
        Tick();
        FlushStats();
    }

    private static string Duration(double seconds) => $"{(long)seconds / 3600}h {(int)(seconds / 60 % 60):00}min";

    private void RenderStats()
    {
        Session.Text = _session.IsRunning ? _session.Elapsed.ToString(@"hh\:mm\:ss") : "Jogo fechado";
        Total.Text = "Total registrado  ·  " + Duration(_days.Values.Sum());
        var today = DateOnly.FromDateTime(DateTime.Now);
        var dates = Enumerable.Range(-6, 7).Select(i => today.AddDays(i)).ToArray();
        var maximum = Math.Max(60, dates.Max(d => _days.GetValueOrDefault(d)));
        Chart.Children.Clear();
        foreach (var date in dates)
        {
            var seconds = _days.GetValueOrDefault(date);
            var row = new DockPanel { Margin = new Thickness(0,7,0,7) };
            row.Children.Add(new TextBlock { Width = 52, Text = date == today ? "Hoje" : date.ToString("dd/MM") });
            var label = new TextBlock { Width = 78, TextAlignment = TextAlignment.Right, Text = Duration(seconds) };
            DockPanel.SetDock(label, Dock.Right);
            row.Children.Add(label);
            row.Children.Add(new Border { Background = (Brush)FindResource("Tile"), Height = 6,
                Child = new Border { Background = (Brush)FindResource("Gold"), RenderTransform = new ScaleTransform(seconds / maximum, 1) } });
            Chart.Children.Add(row);
        }
    }
}
