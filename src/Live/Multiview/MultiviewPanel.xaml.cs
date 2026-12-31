using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LegendsIdleLauncher;

public partial class MultiviewPanel : UserControl
{
    private sealed record Tile(DockPanel Panel, StreamView Player, RadioButton Tab, Button Mute);
    internal IEnumerable<LiveChannel> Channels => _tiles.Keys;
    internal bool HasChannels => _tiles.Count > 0;
    private readonly Dictionary<LiveChannel, Tile> _tiles = [];
    private LiveChannel? _selected;
    private StreamView? _chat;
    private bool _showChat = true;
    internal event Action? Emptied;
    internal event Action<int>? ChannelCountChanged;

    public MultiviewPanel()
    {
        InitializeComponent();
        _kickAudio = CreateAudio("Kick", KickVolume, KickLevel, KickAudioNotice);
        _twitchAudio = CreateAudio("Twitch", TwitchVolume, TwitchLevel, TwitchAudioNotice);
    }

    private void Jump(object sender, RoutedEventArgs e)
    {
        var group = ((Button)sender).Tag as string == "Kick" ? KickGroup : TwitchGroup;
        Viewport.ScrollToVerticalOffset(group.TranslatePoint(new Point(), Viewport).Y + Viewport.VerticalOffset);
    }
    private static Button ActionButton(string label, string tip, Action action)
    {
        var button = new Button { Content = label, ToolTip = tip, Padding = new Thickness(9, 5, 9, 5) };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => action();
        return button;
    }

    internal void AddChannel(LiveChannel channel)
    {
        if (!_tiles.ContainsKey(channel))
        {
            var player = new StreamView(channel, false);
            var audio = channel.Platform == "Kick" ? _kickAudio : _twitchAudio;
            player.SetGroupSilent(audio.Chosen && audio.Slider.Value == 0);
            player.AudioStarted += () => ScheduleVolume(audio);
            var card = new DockPanel { Margin = new Thickness(4), Background = (Brush)FindResource("TitleBar") };
            var header = new DockPanel { Height = 36, Margin = new Thickness(4, 0, 4, 0) };
            DockPanel.SetDock(header, Dock.Top);
            card.Children.Add(header);
            card.Children.Add(player);
            void Right(Button button)
            {
                DockPanel.SetDock(button, Dock.Right);
                header.Children.Add(button);
            }
            Right(ActionButton("×", "Remover " + channel.Name, () => Remove(channel)));
            Right(ActionButton("↻", "Recarregar vídeo", player.Reload));
            const string tip = "Abrir a página oficial e conferir a conta na transmissão";
            var mode = new Button { Content = "Canal completo", ToolTip = tip, Padding = new Thickness(9, 5, 9, 5) };
            System.Windows.Automation.AutomationProperties.SetName(mode, tip);
            mode.Click += (_, _) =>
            {
                player.ToggleChannel();
                _selected = channel;
                mode.Content = player.FullChannel ? "Player compacto" : "Canal completo";
                mode.ToolTip = player.FullChannel ? "Voltar ao player incorporado" : tip;
                System.Windows.Automation.AutomationProperties.SetName(mode, mode.ToolTip.ToString());
                ArrangeTiles();
                card.BringIntoView();
            };
            Right(mode);
            var mute = new Button { FontFamily = new FontFamily("Segoe MDL2 Assets"), Padding = new Thickness(8,5,8,5) };
            void AudioIcon(bool muted)
            {
                mute.Content = muted ? "\uE74F" : "\uE767";
                mute.Foreground = (Brush)FindResource(muted ? "Gold" : "Text");
                mute.ToolTip = (muted ? "Restaurar som de " : "Silenciar ") + channel.Name;
                System.Windows.Automation.AutomationProperties.SetName(mute, mute.ToolTip.ToString());
            }
            AudioIcon(false);
            mute.Click += (_, _) =>
            {
                try { AudioIcon(player.ToggleMute()); }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                { mute.ToolTip = "Recarregue o vídeo para controlar o som."; }
            };
            Right(mute);
            var title = ActionButton(channel.Name, "Chat de " + channel.Name, () => SelectChat(channel));
            title.Content = new TextBlock { Text = channel.Name, TextTrimming = TextTrimming.CharacterEllipsis };
            title.Foreground = (Brush)FindResource(channel.Platform + "Accent");
            title.HorizontalContentAlignment = HorizontalAlignment.Left;
            header.Children.Add(title);
            var tab = new RadioButton
            {
                Style = (Style)FindResource("PlatformTab"),
                GroupName = "ChannelChat", Tag = channel.Platform, Content = channel.Name, MaxWidth = 210,
                ToolTip = channel.Platform + " · " + channel.Name, Margin = new Thickness(3)
            };
            System.Windows.Automation.AutomationProperties.SetName(tab, $"{channel.Platform} · {channel.Name}");
            tab.Checked += (_, _) =>
            {
                if (_selected != channel) SelectChat(channel);
            };
            (channel.Platform == "Kick" ? KickTabs : TwitchTabs).Children.Add(tab);
            (channel.Platform == "Kick" ? KickTiles : TwitchTiles).Children.Add(card);
            _tiles.Add(channel, new(card, player, tab, mute));
            ChannelCountChanged?.Invoke(_tiles.Count);
        }
        _selected = channel;
        ArrangeTiles();
        _tiles[channel].Panel.BringIntoView();
    }

    private void SelectChat(LiveChannel channel)
    {
        _selected = channel;
        _showChat = true;
        ArrangeTiles();
    }

    private void Remove(LiveChannel channel)
    {
        if (!_tiles.Remove(channel, out var tile)) return;
        ChannelCountChanged?.Invoke(_tiles.Count);
        (channel.Platform == "Kick" ? KickTiles : TwitchTiles).Children.Remove(tile.Panel);
        (channel.Platform == "Kick" ? KickTabs : TwitchTabs).Children.Remove(tile.Tab);
        tile.Player.Dispose();
        if (_tiles.Count == 0)
        {
            Stop();
            Emptied?.Invoke();
            return;
        }
        if (_selected == channel) _selected = _tiles.Keys.First();
        ArrangeTiles();
    }

    private void ToggleChat(object sender, RoutedEventArgs e)
    {
        if (!ChatSide.IsVisible && _selected != null) SelectChat(_selected);
        else { _showChat = false; ArrangeTiles(); }
    }

    private void ResizeGrid(object sender, SizeChangedEventArgs e) => ArrangeTiles();

    private void ArrangeTiles()
    {
        if (_tiles.Count == 0) return;
        var integrated = _selected != null && _tiles.TryGetValue(_selected, out var selected) && selected.Player.FullChannel;
        var visible = _showChat && !integrated;
        ChatToggle.Visibility = integrated ? Visibility.Collapsed : Visibility.Visible;
        ChatSide.Width = Math.Clamp(ActualWidth - 450, 255, 318);
        ChatSide.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ChatToggle.Content = visible ? "Ocultar chat" : "Mostrar chat";
        if (!visible || _chat?.Channel != _selected)
        {
            _chat?.Dispose();
            _chat = null;
            ChatHost.Children.Clear();
            if (visible && _selected != null)
            {
                _chat = new StreamView(_selected, true);
                ChatHost.Children.Add(_chat);
                var tab = _tiles[_selected].Tab;
                tab.IsChecked = true;
                Dispatcher.InvokeAsync(() =>
                {
                    if (tab.IsVisible && tab.IsChecked == true) tab.BringIntoView();
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }
        int twitch = TwitchTiles.Children.Count, kick = KickTiles.Children.Count;
        TwitchGroup.Visibility = TwitchJump.Visibility = TwitchChatGroup.Visibility = twitch > 0 ? Visibility.Visible : Visibility.Collapsed;
        KickGroup.Visibility = KickJump.Visibility = KickChatGroup.Visibility = kick > 0 ? Visibility.Visible : Visibility.Collapsed;
        TwitchCount.Text = twitch.ToString();
        KickCount.Text = kick.ToString();
        double width = Math.Max(1, Viewport.ActualWidth - 29);
        double available = Math.Max(1, Viewport.ActualHeight - 42);
        void Layout(System.Windows.Controls.Primitives.UniformGrid grid, string platform)
        {
            int count = grid.Children.Count;
            if (count == 0) return;
            bool full = _tiles.Any(t => t.Key.Platform == platform && t.Value.Player.FullChannel);
            int columns = full ? 1 : Math.Clamp((int)(width / 408), 1, count);
            grid.Columns = columns;
            grid.Rows = (count + columns - 1) / columns;
            double row = full ? Math.Max(440, available) : Math.Clamp((width / columns - 8) * 9 / 16 + 44, 294, Math.Max(344, available));
            grid.Height = grid.Rows * row;
        }
        Layout(TwitchTiles, "Twitch");
        Layout(KickTiles, "Kick");
    }

    internal void ClosePlatform(string platform)
    {
        foreach (var channel in _tiles.Keys.Where(c => c.Platform == platform).ToArray())
            Remove(channel);
    }

    internal void RefreshAll()
    {
        foreach (var tile in _tiles.Values) tile.Player.RefreshPage();
        _chat?.RefreshPage();
    }

    internal void RefreshChat(string platform)
    {
        if (_chat?.Channel.Platform == platform) _chat.Reload();
    }

    internal void Stop()
    {
        _kickAudio.Pending?.Cancel();
        _twitchAudio.Pending?.Cancel();
        _chat?.Dispose();
        _chat = null;
        _selected = null;
        ChatHost.Children.Clear();
        foreach (var tile in _tiles.Values) tile.Player.Dispose();
        _tiles.Clear();
        ChannelCountChanged?.Invoke(0);
        TwitchTabs.Children.Clear(); KickTabs.Children.Clear();
        TwitchTiles.Children.Clear(); KickTiles.Children.Clear();
    }
}
