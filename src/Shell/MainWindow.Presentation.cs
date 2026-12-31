using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private bool _folded, _peeking;
    private bool _hidingHeader;
    private bool HeaderOverContent => _peeking || _hidingHeader;
    private readonly DispatcherTimer _peekTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private bool BarRetracted => _folded && !_peeking;

    private void UpdateTabs()
    {
        bool hide = (BarRetracted && !_hidingHeader);
        bool showSites = _sites.Count > 0;
        bool reopen = _lastClosed != null;
        ReopenButton.Visibility = reopen ? Visibility.Visible : Visibility.Collapsed;
        SiteStrip.Visibility = showSites ? Visibility.Visible : Visibility.Collapsed;
        MultiTab.Visibility = Multiview.HasChannels ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceTabs.Visibility = _inGame && Workspace.Visibility == Visibility.Visible && !_settingsInGame && (Multiview.HasChannels || showSites || reopen) && !hide ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyHeader()
    {
        _peekTimer.Stop();
        bool wasHidden = Caption.Visibility != Visibility.Visible || _hidingHeader;
        HeaderStack.BeginAnimation(OpacityProperty, null);
        Grid.SetRowSpan(HeaderStack, _folded ? 2 : 1);
        _hidingHeader = BarRetracted && !wasHidden && AnimationsEnabled;
        HeaderStack.IsHitTestVisible = !_hidingHeader;
        bool hide = BarRetracted;
        if (hide) Bell.IsChecked = false;
        Caption.Visibility = hide && !_hidingHeader ? Visibility.Collapsed : Visibility.Visible;
        RevealEdge.Visibility = _folded ? Visibility.Visible : Visibility.Collapsed;
        WindowButtons.Visibility = FullScreen ? Visibility.Collapsed : Visibility.Visible;
        FoldButton.Visibility = FullScreen ? Visibility.Visible : Visibility.Collapsed;
        FoldIcon.Data = Geometry.Parse(_peeking
            ? "M4,1 H11 L10,3 V7 L13,10 H2 L5,7 V3 Z M7.5,10 V15"
            : "M1,10 L7,4 13,10");
        FoldButton.ToolTip = _peeking ? "Fixar barra e abas" : "Recolher barra e abas";
        AutomationProperties.SetName(FoldButton, (string)FoldButton.ToolTip);
        Expand.Content = FullScreen ? "\uE73F" : "\uE740";
        Expand.ToolTip = FullScreen ? "Sair da tela cheia (F11)" : "Tela cheia (F11)";
        AutomationProperties.SetName(Expand, (string)Expand.ToolTip);
        MetricsButton.Visibility = Visibility.Visible;
        UpdateTabs();
        UpdateMetrics();
        UpdateNetworkNotice();
        if (_peeking) _peekTimer.Start();
        UpdateDrawerClip();
        Dispatcher.InvokeAsync(UpdateDrawerClip, DispatcherPriority.Loaded);
        if (_hidingHeader || (wasHidden && !hide && AnimationsEnabled))
        {
            var fade = new DoubleAnimation(_hidingHeader ? 1 : 0.25, _hidingHeader ? 0 : 1,
                TimeSpan.FromMilliseconds(_hidingHeader ? 135 : 170))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            if (_hidingHeader) fade.Completed += (_, _) =>
            {
                if (!_hidingHeader || !BarRetracted) return;
                _hidingHeader = false;
                Caption.Visibility = Visibility.Collapsed;
                UpdateTabs();
                UpdateDrawerClip();
            };
            HeaderStack.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void FoldHeader(object sender, RoutedEventArgs e)
    {
        if (!FullScreen) return;
        _folded = !_peeking;
        _peeking = false;
        ApplyHeader();
        if (_folded && Host.IsVisible) _browser?.Focus();
    }

    private void RevealHeader(object sender, MouseEventArgs e)
    {
        if (!FullScreen || !BarRetracted || !IsActive) return;
        _peeking = true;
        ApplyHeader();
    }

    private void CheckHeaderPointer(object? sender, EventArgs e)
    {
        if (!_peeking || Inbox.IsOpen || MetricsPopup.IsOpen || HeaderStack.IsMouseOver ||
            RevealEdge.IsMouseOver || _dragTab != null || _sites.Any(s => s.Tab.ContextMenu?.IsOpen == true)) return;
        _peeking = false;
        ApplyHeader();
    }
}
