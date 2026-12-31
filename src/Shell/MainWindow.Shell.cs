using System.IO;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Media.Animation;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LegendsIdleLauncher", "window.json");

    private bool _inGame;
    private bool FullScreen { get; set; }
    private WindowPlacement _beforeFull;
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public int Length, Flags, Show;
        public System.Drawing.Point Min, Max;
        public NativeRect Normal;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowPlacement(nint handle, ref WindowPlacement placement);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPlacement(nint handle, ref WindowPlacement placement);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint handle, int attribute, ref int value, int size);

    private void OpenSection(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && int.TryParse(button.Tag?.ToString(), out int index))
            MenuList.SelectedIndex = index;
    }

    private void SwitchPage(object sender, SelectionChangedEventArgs e)
    {
        if (Pages == null || MenuList.SelectedIndex < 0) return;
        if (_readyToPlay) RefreshAvailability();
        bool settings = MenuList.SelectedIndex == 3;
        HomeRail.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumn(PageHost, settings ? 0 : 1);
        Grid.SetColumnSpan(PageHost, settings ? 2 : 1);
        Footer.Visibility = settings || Loading.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        if (settings)
        {
            BackLabel.Text = _settingsInGame ? "Voltar ao jogo" : "Voltar ao início";
            SettingsNav.SelectedIndex = _settingsInGame ? 1 : 0;
            SettingsPage.ScrollToTop();
            SettingsNav.Focus();
        }
        for (int i = 0; i < Pages.Children.Count; i++)
            Pages.Children[i].Visibility = i == MenuList.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        Pages.BeginAnimation(OpacityProperty, AnimationsEnabled ? new DoubleAnimation(0.82, 1, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        } : null);
        CopyStatus.Text = "";
    }

    private void CopyLink(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(GamePage.AbsoluteUri);
            CopyStatus.Text = "Link copiado.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            CopyStatus.Text = "Não foi possível copiar. Tente novamente.";
        }
    }

    private void ShowGame(bool game)
    {
        var entering = game && !_inGame;
        bool leaving = !game && _inGame;
        if (leaving)
        {
            SetFullScreen(false);
            RememberGameWindow();
            SwitchWorkspace(false);
            WindowState = WindowState.Normal;
            SizeStartWindow();
        }
        Tools.TrackGame(game);
        _inGame = game;
        UpdatePresence();
        ResizeMode = game ? ResizeMode.CanResize : ResizeMode.CanMinimize;
        SessionButtons.Visibility = MaxButton.Visibility = game ? Visibility.Visible : Visibility.Collapsed;
        if (entering) RestoreGameWindow();
        UpdateTabs();
        UpdateMetrics();
        if (!game || entering) SetGameSettings(false);
        CaptionText.Text = game ? "LEGENDS IDLE"
                                : "LEGENDS IDLE  —  LAUNCHER";

        if (entering && Index(DisplayMode) == 2 && !FullScreen) SetFullScreen(true);
        if (game) ApplyZoom();
    }

    private void UpdateFrame()
    {
        var max = WindowState == WindowState.Maximized;
        Frame.Margin = max && !FullScreen ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        MaxButton.Content = max ? "\uE923" : "\uE922";
        MaxButton.ToolTip = max ? "Restaurar" : "Maximizar";
    }

    private void ToggleLives(object sender, RoutedEventArgs e) => SetLives(!Lives.IsVisible);

    private void SelectPrimary(object sender, RoutedEventArgs e) => SwitchWorkspace(false);
    private void SelectMulti(object sender, RoutedEventArgs e) => SwitchWorkspace(true);

    private bool _syncingTabs;

    private void SwitchWorkspace(bool multi, SiteTab? site = null)
    {
        if (_syncingTabs) return;
        SetLives(false);
        _activeSite = site;
        Sites.Visibility = site != null ? Visibility.Visible : Visibility.Collapsed;
        // Keyboard navigation and accessibility can change the selection without raising Click.
        _syncingTabs = true;
        try
        {
            (site?.Tab ?? (multi ? MultiTab : PrimaryTab)).IsChecked = true;
        }
        finally { _syncingTabs = false; }
        foreach (var item in _sites)
            item.View.Visibility = item == site ? Visibility.Visible : Visibility.Hidden;
        PrimaryView.Visibility = multi || site != null ? Visibility.Hidden : Visibility.Visible;
        Multiview.Visibility = multi ? Visibility.Visible : Visibility.Hidden;
        GameTools.Visibility = site == null && !Account.IsVisible && !multi && _inGame && !_settingsInGame ? Visibility.Visible : Visibility.Collapsed;
        UpdateDrawerClip();
        if (Account.IsVisible) return;
        if (site != null)
        {
            UpdateSiteBar(site);
            site.Tab.Focus();
            Dispatcher.InvokeAsync(() => { if (_activeSite == site) site.Tab.BringIntoView(); });
        }
        else if (multi) MultiTab.Focus();
        else if (_inGame && !_settingsInGame) _browser?.Focus();
        else PrimaryTab.Focus();
    }

    private void EndMultiview(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Multiview.Stop();
        HideMultiview();
    }

    private void HideMultiview()
    {
        if (_activeSite == null) SwitchWorkspace(false);
        UpdateTabs();
    }

    private void SetLives(bool open)
    {
        if (Tools.IsVisible)
        {
            Tools.HidePanel();
            ToolsButton.Focus();
        }
        Lives.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open) Lives.FocusAccount();
        else if (Lives.IsKeyboardFocusWithin) LivesButton.Focus();
    }

    private long _nextRefresh;

    private void RefreshSession()
    {
        if (_closing || !IsLoaded || Account.IsVisible) return;
        if (!_inGame)
        {
            if (_readyToPlay) RefreshAvailability();
            else if (Play.IsEnabled) OnPlay(Play, new RoutedEventArgs());
            return;
        }

        if (_activeSite != null) { RefreshSite(this, new RoutedEventArgs()); return; }
        Multiview.RefreshAll();
        try { _browser?.CoreWebView2?.Reload(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Retry("Não foi possível recarregar o jogo. Tente novamente.", true);
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _capturing == null && _settingsInGame && !Inbox.IsOpen)
        {
            SetGameSettings(false);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Inbox.IsOpen) { Bell.IsChecked = false; e.Handled = true; return; }
        if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (_capturing != null) return;
            e.Handled = true;
            if (e.IsRepeat || Account.IsVisible || Environment.TickCount64 < _nextRefresh) return;
            _nextRefresh = Environment.TickCount64 + 800;
            // Return from WebView2's synchronous keyboard callback before navigating.
            Dispatcher.InvokeAsync(() =>
            {
                if (_closing || _installing || Account.IsVisible) return;
                if (!_inGame || AskRefresh.IsChecked != true || LauncherDialog.ShowPrompt(this, "Recarregar?",
                    _activeSite != null ? "A aba atual será recarregada." :
                    "O jogo, as lives e o chat serão recarregados.", "Recarregar")) RefreshSession();
            });
            return;
        }
        if (Account.IsVisible && e.Key != Key.F11) return;
        if (e.Key == Key.Escape && (Lives.IsVisible || Tools.IsVisible))
        {
            SetLives(false);
            e.Handled = true;
            return;
        }
        if (_capturing != null) return;
        var key = Shortcut(e.Key);
        if (e.Key == Key.F11) { if (!e.IsRepeat) SetFullScreen(!FullScreen); }
        else if (RunWorkspaceKey(key, e)) { e.Handled = true; return; }
        else if (_discordAuthorization) return;
        else if (key == _optionsKey)
        {
            if (!e.IsRepeat)
            {
                if (_inGame) GameSettings(sender, e);
                else MenuList.SelectedIndex = MenuList.SelectedIndex == 3 ? 0 : 3;
            }
        }
        else return;
        e.Handled = true;
    }

    private void SetFullScreen(bool enabled)
    {
        if (enabled == FullScreen || (enabled && !_inGame)) return;
        var handle = new WindowInteropHelper(this).Handle;
        var screen = System.Windows.Forms.Screen.FromHandle(handle);
        if (enabled)
        {
            _beforeFull.Length = Marshal.SizeOf<WindowPlacement>();
            if (!GetWindowPlacement(handle, ref _beforeFull)) return;
            RememberGameWindow();
            SetLives(false);
        }
        var next = _beforeFull;
        if (enabled)
        {
            // WINDOWPLACEMENT uses workspace coordinates, including taskbars at the left or top.
            var bounds = screen.Bounds;
            bounds.Offset(bounds.Left - screen.WorkingArea.Left, bounds.Top - screen.WorkingArea.Top);
            next.Show = 1;
            next.Flags = 0;
            next.Normal = new NativeRect { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom };
        }
        const int transitionsForcedDisabled = 3;
        int disable = 1, reset = 0;
        FullScreen = enabled;
        DwmSetWindowAttribute(handle, transitionsForcedDisabled, ref disable, sizeof(int));
        try
        {
            if (!SetWindowPlacement(handle, ref next))
            {
                FullScreen = !enabled;
                return;
            }
        }
        finally { DwmSetWindowAttribute(handle, transitionsForcedDisabled, ref reset, sizeof(int)); }
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(Frame, enabled);
        _folded = enabled && FoldOnFull.IsChecked == true;
        _peeking = false;
        UpdateFrame();
        ApplyHeader();
    }

    private void ToggleScreen(object sender, RoutedEventArgs e) => SetFullScreen(!FullScreen);
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
