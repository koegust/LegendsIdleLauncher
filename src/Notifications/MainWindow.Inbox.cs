using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private sealed record Notice(string Key, string Title, string Message, DateTime Created, bool Read = false);
    private static string InboxFile => Path.Combine(Path.GetDirectoryName(SettingsFile)!, "notificacoes.json");
    private readonly List<Notice> _notices = [];
    private bool _canSaveInbox = true;

    private void SetupInbox()
    {
        try
        {
            if (File.Exists(InboxFile))
                _notices.AddRange((JsonSerializer.Deserialize<Notice[]>(File.ReadAllText(InboxFile)) ?? [])
                    .Where(item => item != null && !string.IsNullOrEmpty(item.Key) && item.Key is not ("repair" or "network") && !item.Key.StartsWith("sound-", StringComparison.Ordinal)).Take(20));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _canSaveInbox = false;
        }
        Tools.ExtensionNoticePosted += (key, title, message) =>
        {
            if (News.IsChecked == true) Notify(key, title, message);
        };
        RenderInbox();
    }

    private void Notify(string key, string title, string message)
    {
        if (_notices.FirstOrDefault(n => n.Key == key) is { } previous && previous.Message == message) return;
        _notices.RemoveAll(n => n.Key == key);
        _notices.Insert(0, new(key, title, message, DateTime.Now, Inbox.IsOpen));
        if (_notices.Count > 20) _notices.RemoveAt(20);
        SaveInbox();
    }

    private void SaveInbox()
    {
        RenderInbox();
        if (!_canSaveInbox) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(InboxFile)!);
            File.WriteAllText(InboxFile + ".tmp", JsonSerializer.Serialize(_notices));
            File.Move(InboxFile + ".tmp", InboxFile, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _canSaveInbox = false;
        }
    }

    private void RenderInbox()
    {
        Alerts.Children.Clear();
        ClearAlerts.Visibility = _notices.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Unread.Visibility = _notices.Any(n => !n.Read) ? Visibility.Visible : Visibility.Collapsed;
#if LOCAL_BUILDS
        RenderLocalNotice();
#endif
        if (Alerts.Children.Count == 0 && _notices.Count == 0)
            Alerts.Children.Add(new TextBlock { Text = "Nenhuma notificação", Margin = new Thickness(0,14,0,24),
                HorizontalAlignment = HorizontalAlignment.Center, Foreground = (Brush)FindResource("Muted") });
        foreach (var item in _notices)
        {
            var panel = new StackPanel { Margin = new Thickness(0,0,5,12) };
            var row = new DockPanel();
            var time = new TextBlock { Text = item.Created.ToString("dd/MM  HH:mm"), FontSize = 11,
                Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(8,2,0,0) };
            DockPanel.SetDock(time, Dock.Right);
            row.Children.Add(time);
            row.Children.Add(new TextBlock { Text = item.Title, Foreground = (Brush)FindResource("Gold"),
                TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 13 });
            panel.Children.Add(row);
            panel.Children.Add(new TextBlock { Text = item.Message, Foreground = (Brush)FindResource("Text"),
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0,5,0,0) });
            Alerts.Children.Add(new Border
            {
                Child = panel, Padding = new Thickness(0,12,0,0),
                BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(0,1,0,0)
            });
        }
    }

    private void InboxOpened(object sender, EventArgs e)
    {
#if LOCAL_BUILDS
        _localUnread = false;
        RenderInbox();
#endif
        if (!_notices.Any(n => !n.Read)) return;
        for (int i = 0; i < _notices.Count; ++i) _notices[i] = _notices[i] with { Read = true };
        SaveInbox();
    }

    private void ClearInbox(object sender, RoutedEventArgs e)
    {
        _notices.Clear();
        SaveInbox();
    }
}
