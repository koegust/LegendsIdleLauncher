using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace LegendsIdleLauncher;

public partial class MultiviewPanel
{
    internal void PopulateMixer(StackPanel panel)
    {
        panel.Children.Clear();
        foreach (var group in new[] { _twitchAudio, _kickAudio })
        {
            var channels = _tiles.Values.Where(x => x.Player.Channel.Platform == group.Platform).ToList();
            if (channels.Count == 0) continue;
            var list = new StackPanel();
            var row = new DockPanel();
            row.Children.Add(new TextBlock { Text = group.Platform, Foreground = (Brush)FindResource(group.Platform + "Accent"),
                FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var volume = new Slider { Maximum = 100, SmallChange = 5, Margin = new Thickness(12,0,12,0) };
            System.Windows.Automation.AutomationProperties.SetName(volume, "Volume da " + group.Platform);
            volume.SetBinding(Slider.ValueProperty, new Binding("Value") { Source = group.Slider, Mode = BindingMode.TwoWay });
            var percent = new TextBlock { Width = 43, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            percent.SetBinding(TextBlock.TextProperty, new Binding("Value") { Source = group.Slider, StringFormat = "{0:0}%" });
            DockPanel.SetDock(percent, Dock.Right);
            row.Children.Add(percent);
            row.Children.Add(volume);
            list.Children.Add(row);
            var notice = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            notice.SetBinding(TextBlock.TextProperty, new Binding("Text") { Source = group.Notice });
            notice.SetBinding(VisibilityProperty, new Binding("Visibility") { Source = group.Notice });
            list.Children.Add(notice);
            foreach (var tile in channels)
            {
                var line = new DockPanel { Margin = new Thickness(0,12,0,0) };
                var toggle = new Button { BorderBrush = (Brush)FindResource("Line") };
                void Update()
                {
                    toggle.Content = tile.Player.Muted ? "Ativar som" : "Silenciar";
                    toggle.ToolTip = tile.Mute.ToolTip;
                }
                Update();
                toggle.Click += (_, _) =>
                {
                    tile.Mute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Update();
                };
                DockPanel.SetDock(toggle, Dock.Right);
                line.Children.Add(toggle);
                line.Children.Add(new TextBlock { Text = tile.Player.Channel.Name, TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center });
                list.Children.Add(line);
            }
            panel.Children.Add(new Border { Child = list, BorderThickness = new Thickness(1), BorderBrush = (Brush)FindResource("Line"),
                Background = (Brush)FindResource("TitleBar"), Padding = new Thickness(13), Margin = new Thickness(0,0,0,12), CornerRadius = new CornerRadius(5) });
        }
    }
}
