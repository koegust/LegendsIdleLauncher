using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using Velopack;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private const string TransitionPrefix = @"Local\LegendsIdleTransition.";
    private readonly Stopwatch _transferTime = new();
    private int _barTarget;
    private bool _installing;

    private static string? TransitionId()
    {
        var args = Environment.GetCommandLineArgs();
        return args.Length == 3 && args[1] == "--update-transition" && Guid.TryParseExact(args[2], "N", out _)
            ? args[2] : null;
    }

    private void FinishTransition(object? sender, EventArgs e)
    {
        ContentRendered -= FinishTransition;
        if (TransitionId() is not string id) return;
        try
        {
            if (EventWaitHandle.TryOpenExisting(TransitionPrefix + id + ".Done", out var done))
                using (done) done.Set();
        }
        catch (UnauthorizedAccessException) { }
    }

    private void ShowDownloadPercent(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_progress == null || _installing || !_readyToPlay) return;
        Status.Text = e.NewValue >= 100 ? "Download verificado" : $"Baixando atualização · {(int)e.NewValue}%";
    }

    private void RenderDownload()
    {
        if (_progress is not int percent || percent == 0)
        {
            DownloadBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
            DownloadBar.Value = _barTarget = 0;
            return;
        }
        if (_barTarget == percent) return;
        var from = DownloadBar.Value;
        _barTarget = percent;
        DownloadBar.Value = percent;
        if (!AnimationsEnabled) return;
        var duration = Math.Max(200, 23.5 * percent - _transferTime.Elapsed.TotalMilliseconds);
        DownloadBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, new DoubleAnimation(from, percent,
            TimeSpan.FromMilliseconds(duration))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    private async Task RestartForUpdate(UpdateManager manager, VelopackAsset package)
    {
        if (_installing || _closing || _inGame) return;
        _installing = true;
        Frame.IsEnabled = false;
        Status.Text = "Preparando a instalação…";
        string id = Guid.NewGuid().ToString("N");
        using var shown = new EventWaitHandle(false, EventResetMode.ManualReset, TransitionPrefix + id);
        using var done = new EventWaitHandle(false, EventResetMode.ManualReset, TransitionPrefix + id + ".Done");
        try
        {
            SaveWindow();
            try
            {
                // Keep the splash outside Velopack's current directory so it can be replaced.
                const string name = "LegendsIdleTransition.exe";
                var folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(SettingsFile)!, "Transition"));
                var splash = Path.Combine(folder.FullName, name);
                File.Copy(Path.Combine(AppContext.BaseDirectory, name), splash, true);
                using var child = Process.Start(new ProcessStartInfo(splash)
                {
                    WorkingDirectory = folder.FullName,
                    UseShellExecute = false,
                    ArgumentList = { id, package.Version.ToString() }
                });
                if (child != null) await Task.Run(() => shown.WaitOne(2500));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                // The visual helper is optional. Installation still uses the silent updater.
            }
            _updatesLifetime.Token.ThrowIfCancellationRequested();
            manager.WaitExitThenApplyUpdates(package, silent: true, restart: true,
                restartArgs: ["--update-transition", id]);
            _closing = true;
            _fadeComplete = true;
            Close();
        }
        catch
        {
            done.Set();
            _installing = false;
            Frame.IsEnabled = true;
            throw;
        }
    }
}
