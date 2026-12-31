using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LegendsIdleLauncher;

public partial class ToolsPanel : UserControl
{
    private static readonly string Root = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "LegendsIdleLauncher", "Ferramentas");
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private MultiviewPanel? _multiview;
    internal event Action? Dismiss;
    internal event Action? WikiRequested;

    public ToolsPanel()
    {
        InitializeComponent();
        foreach (var page in new[] { StatsPage, MixerPage, ExtensionsPage })
            page.Visibility = Visibility.Collapsed;
        _clock.Tick += (_, _) => Tick();
        LoadStats();
    }

    internal void Open(MultiviewPanel multiview)
    {
        _multiview = multiview;
        Visibility = Visibility.Visible;
        ShowMenu();
    }

    private void Page(StackPanel page, string title)
    {
        foreach (var section in new[] { MenuPage, StatsPage, MixerPage, ExtensionsPage })
            section.Visibility = section == page ? Visibility.Visible : Visibility.Collapsed;
        Title.Text = title;
        Back.Visibility = page == MenuPage ? Visibility.Collapsed : Visibility.Visible;
        Scroll.ScrollToTop();
        if (page != MenuPage) Back.Focus();
    }

    private void ShowMenu()
    {
        ClosePopup();
        Page(MenuPage, "Ferramentas");
        Mixer.Children.Clear();
        Items.Children.Clear();
        void Add(string title, string hint, string icon, Action click)
        {
            var item = new Button { Style = (Style)FindResource("ToolItem"),
                Content = new { Title = title, Hint = hint, Symbol = icon.StartsWith("Icon") ? (Geometry)FindResource(icon) : Geometry.Parse(icon) } };
            System.Windows.Automation.AutomationProperties.SetName(item, title);
            item.Click += (_, _) => click();
            Items.Children.Add(item);
        }
        Add("Wiki", "Consulte a Wiki do jogo", "IconBook", () => WikiRequested?.Invoke());
        Add("Estatísticas", "Confira o tempo de uso", "M3 3 V21 H21 M8 17 V12 M13 17 V6 M18 17 V9", () =>
        {
            Page(StatsPage, "Estatísticas");
            RenderStats();
        });
        Add("Extensões", "Gerencie suas extensões", "IconExtension", OpenExtensions);
        if (_multiview is { HasChannels: true, IsVisible: false } multi)
            Add("Mixer de lives", "Ajuste o áudio das transmissões", "M3 6 H8 M12 6 H21 M3 12 H14 M18 12 H21 M3 18 H6 M10 18 H21 M8 4 H12 V8 H8 Z M14 10 H18 V14 H14 Z M6 16 H10 V20 H6 Z", () =>
            {
                multi.PopulateMixer(Mixer);
                Page(MixerPage, "Mixer de lives");
            });
        Items.Children[0].Focus();
    }

    private void GoBack(object sender, RoutedEventArgs e) => ShowMenu();
    private void ClosePanel(object sender, RoutedEventArgs e) => Dismiss?.Invoke();

    internal void HidePanel()
    {
        ClosePopup();
        Mixer.Children.Clear();
        Visibility = Visibility.Collapsed;
    }

    private static void Store<T>(string name, T data)
    {
        Directory.CreateDirectory(Root);
        var path = Path.Combine(Root, name);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(data));
        File.Move(path + ".tmp", path, true);
    }
}
