using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private Uri? _lastClosed;

    private void InsertTab(SiteTab site)
    {
        int index = site.Pinned ? _sites.Count(t => t.Pinned) : _sites.Count;
        _sites.Insert(index, site);
        SiteTabs.Children.Insert(index, site.Tab);
    }

    private void MoveTab(SiteTab site, int index)
    {
        int from = _sites.IndexOf(site);
        if (from < 0 || from == index || index < 0 || index >= _sites.Count) return;
        _sites.RemoveAt(from);
        _sites.Insert(index, site);
        SiteTabs.Children.RemoveAt(from);
        SiteTabs.Children.Insert(index, site.Tab);
        site.Tab.IsChecked = _activeSite == site;
        site.Tab.BringIntoView();
        SaveSession();
    }

    private void ConfigureTab(SiteTab site, StackPanel row, Button close)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("LauncherMenu") };
        site.Tab.ContextMenu = menu;
        MenuItem Option(string label, string icon, Action onClick)
        {
            var item = new MenuItem { Header = label, Tag = Geometry.Parse(icon), Style = (Style)FindResource("LauncherOption") };
            item.Click += (_, _) => onClick();
            menu.Items.Add(item);
            return item;
        }

        const string pinShape = "M7 3 H17 M9 3 V10 L5 15 H19 L15 10 V3 M12 15 V22";
        var pinIcon = new System.Windows.Shapes.Path { Data = Geometry.Parse(pinShape), StrokeThickness = 1.6,
            Stroke = (Brush)FindResource("Gold"), Stretch = Stretch.Uniform, Width = 13, Height = 16, Margin = new Thickness(9,0,-4,0) };
        row.Children.Insert(row.Children.Count - 1, pinIcon);
        MenuItem? pin = null;
        pin = Option("Fixar aba", pinShape, () =>
        {
            int boundary = _sites.Count(t => t.Pinned);
            site.Pinned = !site.Pinned;
            MoveTab(site, site.Pinned ? boundary : boundary - 1);
            RenderPin();
            SaveSession();
        });
        void RenderPin()
        {
            pin!.Header = site.Pinned ? "Desafixar aba" : "Fixar aba";
            pinIcon.Visibility = site.Pinned ? Visibility.Visible : Visibility.Collapsed;
            close.Visibility = site.Pinned ? Visibility.Collapsed : Visibility.Visible;
            site.Tab.ToolTip = site.Address.IdnHost + (site.Pinned ? " · Fixada" : "") + " · Botão direito para opções";
        }
        pin.IsEnabled = SessionAddress(site.Address) != null;
        RenderPin();
        var refresh = Option("Recarregar aba", "M20 10 A8 8 0 1 0 19 17 M20 4 V10 H14", () =>
        {
            if (site.Ready) site.View.Reload();
        });
        var reopen = Option("Reabrir última aba", "M3 4 V10 H9 M3 10 A9 9 0 1 1 5 18", () => ReopenSite(this, new RoutedEventArgs()));
        Option("Fechar aba", "M5 5 L19 19 M19 5 L5 19", () => CloseSite(site));
        menu.Opened += (_, _) =>
        {
            refresh.IsEnabled = site.Ready;
            reopen.IsEnabled = _lastClosed != null;
        };

        Point? origin = null;
        site.Tab.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                e.Handled = true;
                CloseSite(site);
            }
            else if (e.ChangedButton == MouseButton.Left && !close.IsMouseOver)
                origin = e.GetPosition(SiteTabs);
        };
        site.Tab.PreviewMouseMove += (_, e) =>
        {
            if (origin == null || e.LeftButton != MouseButtonState.Pressed) return;
            var point = e.GetPosition(SiteTabs);
            if (Math.Abs(point.X - origin.Value.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            origin = null;
            _dragTab = site;
            try { DragDrop.DoDragDrop(site.Tab, new DataObject("LegendsIdleLauncher.Tab", "move"), DragDropEffects.Move); }
            finally { _dragTab = null; }
        };
        site.Tab.AllowDrop = true;
        site.Tab.DragOver += (_, e) =>
        {
            e.Effects = _dragTab != null && _dragTab.Pinned == site.Pinned ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        site.Tab.Drop += (_, e) =>
        {
            if (_dragTab is { } source && source.Pinned == site.Pinned) MoveTab(source, _sites.IndexOf(site));
            e.Handled = true;
        };
    }

    private SiteTab? _dragTab;

    private void ReopenSite(object sender, RoutedEventArgs e)
    {
        if (_lastClosed == null || !_inGame || _discordAuthorization || _settingsInGame) return;
        var address = _lastClosed;
        _lastClosed = null;
        OpenSite(address);
        UpdateTabs();
    }

    private async void LoadIcon(SiteTab site, CoreWebView2 core)
    {
        int request = ++site.IconRequest;
        try
        {
            using var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (!_sites.Contains(site) || request != site.IconRequest) return;
            BitmapImage? image = null;
            if (stream != null && stream.Length is > 0 and <= 524288)
            {
                image = new BitmapImage();
                image.BeginInit();
                image.DecodePixelWidth = 32;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
            }
            site.Icon.Source = image;
            ((Grid)site.Icon.Parent).Children[0].Visibility = image == null ? Visibility.Visible : Visibility.Hidden;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* Keep the local glyph. */ }
    }
}
