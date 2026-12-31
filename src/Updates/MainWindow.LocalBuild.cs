#if LOCAL_BUILDS
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private readonly DispatcherTimer _localTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private string? _localOffer;
    private bool _localUnread, _localBusy;

    private void StartLocalChecks()
    {
        if (_localTimer.IsEnabled) return;
        try { LocalBuild.Commit(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UpdateHint.Text = "Falha ao registrar a cópia local. " + ex.Message;
            return;
        }
        VersionText.Text += $" · DEV {LocalBuild.Current[..6]}";
        UpdateHint.Text = "Monitorando compilações locais.";
        _localTimer.Tick += (_, _) => CheckLocalBuild();
        _localTimer.Start();
        CheckLocalBuild();
    }

    private void CheckLocalBuild(bool manual = false)
    {
        if (_closing || _localBusy) return;
        string latest;
        try { latest = LocalBuild.Latest(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        if (!manual && latest == LocalBuild.Skipped && _localOffer == null) return;
        string? offer = latest == LocalBuild.Current ? null : latest;
        if (_localOffer == offer) return;
        _localOffer = offer;
        _localUnread = offer != null && !Inbox.IsOpen;
        UpdateHint.Text = offer == null ? "Monitorando compilações locais." : "Compilação local disponível no sino.";
        RenderInbox();
        RefreshAvailability();
    }

    private void RenderLocalNotice()
    {
        if (_localOffer == null) return;
        if (_localUnread) Unread.Visibility = Visibility.Visible;
        var card = new StackPanel { Margin = new Thickness(0, 4, 6, 14) };
        card.Children.Add(new TextBlock
        {
            Text = $"Nova compilação local · {_localOffer[..6]}",
            Foreground = (Brush)FindResource("Gold"), FontWeight = FontWeights.SemiBold
        });
        card.Children.Add(new TextBlock
        {
            Text = "Atualize quando quiser. O reinício fecha o jogo e as lives.",
            Foreground = (Brush)FindResource("Text"), TextWrapping = TextWrapping.Wrap,
            FontSize = 12, Margin = new Thickness(0, 6, 0, 10)
        });
        var action = new Button { Content = "Reiniciar e atualizar", Foreground = (Brush)FindResource("Gold"),
            BorderBrush = (Brush)FindResource("Rule"), Background = (Brush)FindResource("Active") };
        action.Click += (_, _) => ApplyLocalBuild();
        card.Children.Add(action);
        Alerts.Children.Add(card);
    }

    private async void ApplyLocalBuild()
    {
        if (_localBusy || _closing || _installing || _localOffer is not string id) return;
        _localBusy = true;
        Bell.IsChecked = false;
        try
        {
            if (_inGame && !LauncherDialog.ShowPrompt(this, "Reiniciar e atualizar?",
                "A partida será interrompida e as lives serão fechadas. Suas configurações serão preservadas.", "Reiniciar")) return;
            if (!SaveWindow()) return;
            Frame.IsEnabled = false;
            _installing = true;
            await Task.Run(() => LocalBuild.PrepareRestart(id));
            _closing = _fadeComplete = true;
            Close();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _installing = false;
            Frame.IsEnabled = true;
            LauncherDialog.ShowPrompt(this, "Atualização local", ex.Message);
        }
        finally { _localBusy = false; }
    }
}
#endif
