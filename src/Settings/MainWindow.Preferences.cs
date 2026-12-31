using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private sealed record Preferences
    {
        public bool ShowFps { get; init; }
        public bool DiscordPresence { get; init; }
        public string? DiscordApplication { get; init; }
        public bool ShowPing { get; init; }
        public bool ShowCpu { get; init; }
        public bool ShowGpu { get; init; }
        public bool Remember { get; init; } = true;
        public int? Mode { get; init; }
        public string? Monitor { get; init; }
        public bool CloseToTray { get; init; }
        public bool StartHidden { get; init; }
        public bool News { get; init; } = true;
        public bool Fold { get; init; }
        public bool Ask { get; init; }
        public bool RestoreOnStart { get; init; }
        public bool Direct { get; init; }
        public int Profile { get; init; }
        public int Interval { get; init; } = 1500;
        public bool Effects { get; init; } = true;
        public Dictionary<string,string>? Actions { get; init; }
        public bool AutoFull { get; init; }
        public double Left { get; init; }
        public double Top { get; init; }
        public double Width { get; init; }
        public double Height { get; init; }
        public bool Maximized { get; init; }
        public bool ToTray { get; init; }
        public bool ConfirmExit { get; init; }
        public double Zoom { get; init; } = 100;
        public bool LowMemory { get; init; }
        public bool Acceleration { get; init; } = true;
        public string[]? Keys { get; init; }
    }

    private bool _applying;
    private Button? _capturing;
    private string _optionsKey = "F10";
    private Rect _gameBounds = Rect.Empty;
    private bool _directPending;

    private void SizeStartWindow()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1100, area.Width);
        Height = Math.Min(660, area.Height);
        if (!IsLoaded) return;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
    }

    private void SetupShell()
    {
        MenuList.SelectedIndex = 0;
        GameLink.Text = GamePage.AbsoluteUri;
        StateChanged += (_, _) => DesktopStateChanged();
        try { StartWindows.IsChecked = IsStartupEnabled(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            StartWindows.IsEnabled = false;
        }
        Preferences p = new();
        try
        {
            if (File.Exists(SettingsFile))
                p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(SettingsFile)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
        ApplyPreferences(p);
        SizeStartWindow();
        if (p.Width >= MinWidth && p.Height >= MinHeight)
            _gameBounds = new Rect(p.Left, p.Top, p.Width, p.Height);
        _directPending = p.Direct;
        Effects.Click += Customize;
        LowMemory.Click += Customize;
        Acceleration.Click += Customize;
    }

    private void RestoreGameWindow()
    {
        RestoreBoundsIfSaved();
        PlaceOnMonitor();
        if (Index(DisplayMode) == 1) WindowState = WindowState.Maximized;
    }

    private void RestoreBoundsIfSaved()
    {
        if (Remember.IsChecked != true || _gameBounds.IsEmpty) return;
        Width = Math.Min(_gameBounds.Width, SystemParameters.VirtualScreenWidth);
        Height = Math.Min(_gameBounds.Height, SystemParameters.VirtualScreenHeight);
        var bounds = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (bounds.Contains(new Rect(_gameBounds.Left, _gameBounds.Top, Width, Height)))
        {
            Left = _gameBounds.Left;
            Top = _gameBounds.Top;
        }

    }

    private void RememberGameWindow()
    {
        if (!_inGame || FullScreen || RestoreBounds.IsEmpty) return;
        _gameBounds = RestoreBounds;

    }

    private void ApplyPreferences(Preferences p)
    {
        _applying = true;
        DiscordSwitch.IsChecked = p.DiscordPresence;
        DiscordId.Text = DefaultAppId.Length > 0 ? DefaultAppId : p.DiscordApplication ?? "";
        DiscordSetup.Visibility = DefaultAppId.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdatePresence();
        FpsSwitch.IsChecked = p.ShowFps;
        PingSwitch.IsChecked = p.ShowPing;
        CpuSwitch.IsChecked = p.ShowCpu;
        GpuSwitch.IsChecked = p.ShowGpu;
        UpdateMetrics();
        Remember.IsChecked = p.Remember;
        SetChoices(p);
        StartHidden.IsChecked = p.StartHidden;
        News.IsChecked = p.News;
        FoldOnFull.IsChecked = p.Fold;
        AskRefresh.IsChecked = p.Ask;
        DirectPlay.IsChecked = p.Direct;
        RestoreOnStart.IsChecked = p.RestoreOnStart;
        Effects.IsChecked = p.Effects;
        ToTray.IsChecked = p.ToTray;

        Zoom.Value = p.Zoom;
        Acceleration.IsChecked = p.Acceleration;
        LowMemory.IsChecked = p.LowMemory;
        // Nas versões anteriores, Configurações era o último atalho salvo.
        _optionsKey = p.Keys is { Length: >= 1 and <= 3 } keys && !string.IsNullOrWhiteSpace(keys[^1])
            ? keys[^1] : "F10";
        if (_optionsKey == "F5") _optionsKey = "F10";
        LoadKeys(p.Actions);
        _applying = false;
        ApplyZoom();
        ApplyMemoryMode();
    }

    private bool SaveWindow()
    {
        RememberGameWindow();
        var r = _gameBounds.IsEmpty ? new Rect() : _gameBounds;
        var preferences = new Preferences
        {
            DiscordPresence = DiscordSwitch.IsChecked == true,
            DiscordApplication = DefaultAppId.Length == 0 ? DiscordId.Text.Trim() : null,
            ShowFps = FpsSwitch.IsChecked == true, ShowPing = PingSwitch.IsChecked == true,
            ShowCpu = CpuSwitch.IsChecked == true, ShowGpu = GpuSwitch.IsChecked == true,
            Remember = Remember.IsChecked == true, Mode = Index(DisplayMode),
            Monitor = _monitor, CloseToTray = Index(ExitMode) == 2,
            StartHidden = StartHidden.IsChecked == true, News = News.IsChecked == true,
            Fold = FoldOnFull.IsChecked == true, Ask = AskRefresh.IsChecked == true,
            RestoreOnStart = RestoreOnStart.IsChecked == true,
            Direct = DirectPlay.IsChecked == true, Effects = Effects.IsChecked == true,
            Profile = Index(Preset), Interval = _sampleMs,
            Actions = _bindings.Where(pair => pair.Key != OptionsKey)
                .ToDictionary(pair => pair.Key.Name, pair => pair.Value),
            Left = r.Left, Top = r.Top, Width = r.Width, Height = r.Height,

            ToTray = ToTray.IsChecked == true, ConfirmExit = Index(ExitMode) == 1,
            Zoom = Zoom.Value,
            LowMemory = LowMemory.IsChecked == true, Acceleration = Acceleration.IsChecked == true,
            Keys = [_optionsKey]
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            File.WriteAllText(SettingsFile + ".tmp", JsonSerializer.Serialize(preferences));
            File.Move(SettingsFile + ".tmp", SettingsFile, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LauncherDialog.ShowPrompt(this, "Erro ao salvar", "Não foi possível salvar as preferências. " + ex.Message);
            return false;
        }
    }

    private void ResetPreferences(object sender, RoutedEventArgs e)
    {
        if (!LauncherDialog.ShowPrompt(this, "Restaurar padrões?",
            "As preferências serão redefinidas e a inicialização automática será desativada. O perfil do jogo será mantido.", "Restaurar")) return;
        if (StartWindows.IsChecked == true)
        {
            StartWindows.IsChecked = false;
            ChangeStartup(sender, e);
        }
        ApplyPreferences(new());
        SavePreferences(sender, e);
    }

    private int _saveFeedback;

    private async void SavePreferences(object sender, RoutedEventArgs e)
    {
        if (DiscordSwitch.IsChecked == true && !ValidId(DiscordId.Text.Trim()))
        {
            LauncherDialog.ShowPrompt(this, "Discord", "Informe o ID público do aplicativo Discord ou desative a presença.");
            return;
        }
        if (!SaveWindow()) return;
        UpdatePresence();
        int request = ++_saveFeedback;
        SaveSettings.Content = sender == Reset ? "Padrões restaurados" : "Configurações salvas";
        await Task.Delay(1800);
        if (request == _saveFeedback) SaveSettings.Content = "Salvar configurações";
    }

    private void LeaveSettings(object sender, RoutedEventArgs e)
    {
        if (_settingsInGame) SetGameSettings(false);
        else MenuList.SelectedIndex = 0;
    }

    private void ResizeSettings(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 900;
        bool shortWindow = e.NewSize.Height < 540;
        SettingsRail.Width = narrow ? 210 : 238;
        SettingsRail.Padding = new Thickness(narrow ? 10 : 18, 0, narrow ? 10 : 18, 0);
        SettingsHeading.Margin = shortWindow ? new Thickness(8, 12, 0, 10) : new Thickness(12, 28, 0, 21);
        SettingsActions.Margin = shortWindow ? new Thickness(0, 6, 0, 6) : new Thickness(0, 12, 0, 18);
        foreach (ListBoxItem item in SettingsNav.Items)
            item.Height = shortWindow ? Math.Clamp(Math.Floor((e.NewSize.Height - 206) / SettingsNav.Items.Count), 32, 48) : 48;
        SettingsPage.Padding = narrow || shortWindow ? new Thickness(20) : new Thickness(36, 40, 36, 24);
        GroupTitle.FontSize = narrow ? 25 : 32;
        ShortcutCards.Columns = narrow ? 1 : 2;
    }

    private void SelectSettingsGroup(object sender, SelectionChangedEventArgs e)
    {
        int selected = SettingsNav.SelectedIndex;
        if (selected < 0 || SettingsGroups == null) return;
        for (int i = 0; i < SettingsGroups.Children.Count; i++)
            SettingsGroups.Children[i].Visibility = i == selected ? Visibility.Visible : Visibility.Collapsed;
        GroupTitle.Text = ((ListBoxItem)SettingsNav.SelectedItem).Content.ToString();
        GroupHint.Text = selected switch
        {
            0 => "Escolha como iniciar e fechar o launcher e gerencie os avisos.",
            1 => "Personalize a janela, o zoom e a entrada na partida.",
            2 => "Ajuste o uso de recursos e acompanhe os indicadores do computador.",
            3 => "Clique na tecla para trocar. Use a seta para restaurar o atalho.",
            4 => "Verifique a instalação, resolva problemas e consulte o guia.",
            _ => "Versão, tecnologia e créditos do projeto."
        };
        if (selected == 4) ShowSupportStatus();
        SettingsPage.ScrollToTop();
    }

    private void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        ZoomMinus.IsEnabled = e.NewValue > 50;
        ZoomPlus.IsEnabled = e.NewValue < 200;
        if (!IsLoaded || _applying) return;
        ApplyZoom();
    }

    private void CaptureKey(object sender, RoutedEventArgs e)
    {
        _capturing = (Button)sender;
        _capturing.Focus();
        _capturing.Content = "Pressione…";
    }

    private void CancelKey(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_capturing == sender) EndCapture();
    }

    private void EndCapture()
    {
        if (_capturing == null) return;
        _capturing.Content = _bindings[_capturing];
        _capturing = null;
    }
}
