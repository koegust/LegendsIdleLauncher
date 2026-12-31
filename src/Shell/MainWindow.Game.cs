using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private bool _settingsInGame;
    private bool _syncZoom;

    private void GameSettings(object sender, RoutedEventArgs e)
    {
        if (!_inGame) return;
        SetGameSettings(!_settingsInGame);
    }

    private void SetGameSettings(bool show)
    {
        SetLives(false);
        if (show && (_activeSite != null || Multiview.IsVisible)) SwitchWorkspace(false);
        _settingsInGame = show;
        UpdateTabs();
        if (show)
        {
            if (FullScreen) SetFullScreen(false);
            MenuList.SelectedIndex = 3;
            SettingsNav.SelectedIndex = 1;
        }
        else if (MenuList.SelectedIndex == 3) MenuList.SelectedIndex = 0;
        MenuList.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Footer.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        GameTools.Visibility = _inGame && !show && !Account.IsVisible && !Multiview.IsVisible && _activeSite == null ? Visibility.Visible : Visibility.Collapsed;
        Lobby.Visibility = _inGame && !show ? Visibility.Collapsed : Visibility.Visible;
        Host.Visibility = _inGame && !show ? Visibility.Visible : Visibility.Hidden;
        if (_inGame && !show && !Account.IsVisible && !Multiview.IsVisible && _activeSite == null) _browser?.Focus();
    }

    private void ZoomIn(object sender, RoutedEventArgs e) => Zoom.Value += 5;
    private void ZoomOut(object sender, RoutedEventArgs e) => Zoom.Value -= 5;
    private void ZoomReset(object sender, RoutedEventArgs e) => Zoom.Value = 100;
    private void MemoryChanged(object sender, RoutedEventArgs e) => ApplyMemoryMode();
    private void ApplyZoom()
    {
        if (_restart || _browser == null || _syncZoom || _applying) return;
        try
        {
            if (_browser.CoreWebView2 == null) return;
            if (Math.Abs(_browser.ZoomFactor - Zoom.Value / 100) > 0.001)
                _browser.ZoomFactor = Zoom.Value / 100;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            Zoom.ToolTip = "Os controles estarão disponíveis após a recuperação do WebView2.";
        }
    }

    private void ApplyMemoryMode()
    {
        if (_restart || _browser == null || _applying) return;
        try
        {
            if (_browser.CoreWebView2 is { } core)
                core.MemoryUsageTargetLevel = LowMemory.IsChecked == true && WindowState == WindowState.Minimized
                    ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or NotImplementedException)
        {
            LowMemory.ToolTip = "Modo de economia indisponível neste runtime.";
        }
    }
}
