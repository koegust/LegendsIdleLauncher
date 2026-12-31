using System.IO;
using System.Net.NetworkInformation;
using System.Windows.Media.Animation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LegendsIdleLauncher;

public partial class MainWindow : Window
{
    private static readonly Uri GamePage = new("https://legendsidle.lol/jogar");
    private static readonly Uri StartPage = new(Path.Combine(AppContext.BaseDirectory, "teste.html"));
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(45) };
    private WebView2? _browser;
    private Uri _destination = StartPage;
    private ulong? _navigation;
    private bool _restart;
    private bool _readyToPlay;
    private Task _opening = Task.CompletedTask;
    private bool _closing;
    private bool _fadeComplete;

    public MainWindow()
    {
        InitializeComponent();
        PrimaryTab.Checked += SelectPrimary;
        MultiTab.Checked += SelectMulti;
        ContentRendered += FinishTransition;
        HeaderStack.SizeChanged += (_, _) => UpdateDrawerClip();
        Workspace.IsVisibleChanged += (_, _) => UpdateTabs();
        Tools.IsVisibleChanged += (_, _) => UpdateDrawerClip();
        Lives.IsVisibleChanged += (_, _) => UpdateDrawerClip();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(UpdateDrawerClip, DispatcherPriority.Loaded);
        Tools.Dismiss += () => SetLives(false);
        Tools.WikiRequested += OpenWiki;
        Tools.GameBrowser = () => _browser?.CoreWebView2;
        Lives.Dismiss += () => SetLives(false);
        Lives.AccountRequested += platform =>
        {
            Workspace.Visibility = Visibility.Hidden;
            LivesButton.IsEnabled = false;
            GameTools.Visibility = Visibility.Collapsed;
            Account.Open(platform);
        };
        Account.Disconnecting += Multiview.ClosePlatform;
        Account.Returning += platform =>
        {
            Workspace.Visibility = Visibility.Visible;
            LivesButton.IsEnabled = Loading.Visibility != Visibility.Visible;
            GameTools.Visibility = _inGame && !_settingsInGame && !Multiview.IsVisible && _activeSite == null
                ? Visibility.Visible : Visibility.Collapsed;
            Multiview.RefreshChat(platform);
            if (Lives.IsVisible) Lives.FocusAccount();
        };
        Multiview.Emptied += HideMultiview;
        Multiview.ChannelCountChanged += count =>
        {
            OpenChannelCount.Text = count.ToString();
            SaveSession();
            UpdateTabs();
        };
        _peekTimer.Tick += CheckHeaderPointer;
        var version = typeof(MainWindow).Assembly.GetName().Version!;
        var label = version.ToString(version.Build == 0 ? 2 : 3);
        Title = $"Legends Idle Launcher v{label}";
        VersionText.Text = $"v{version.ToString(3)}";
        SetupMetrics();
        SetupInbox();
        SetupShell();
        Activated += (_, _) =>
        {
            RefreshAvailability();
            if (_inGame) Dispatcher.InvokeAsync(() => { OfferSession(); OfferGuide(); });
        };
        _timer.Tick += (_, _) => Retry("O carregamento está demorando. Aguarde ou tente novamente.");
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        if (AnimationsEnabled)
            Frame.BeginAnimation(OpacityProperty, (DoubleAnimation)FindResource("PageFade"));
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
        UpdateNetworkNotice();
        Status.Text = "Preparando o launcher…";
        SetLoading(true);
        _opening = Task.Delay(TimeSpan.FromSeconds(3));
        if (StartHidden.IsChecked == true && Environment.GetCommandLineArgs().Contains("--tray"))
        {
            WindowState = WindowState.Minimized;
            if (IsVisible) HideToTray();
        }
        SetupCarousel();
        _ = Tools.CheckPinkVersionOnStartup();
        StartUpdateChecks();
        if (_installing) return;
        await StartBrowserAsync();
    }

    private void OnNetworkChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted) Dispatcher.InvokeAsync(() =>
        {
            UpdateNetworkNotice();
        });
    }

    private void UpdateNetworkNotice()
    {
        if (!IsLoaded) return;
        NetworkNotice.Visibility = NetworkInterface.GetIsNetworkAvailable()
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetLoading(bool active)
    {
        LivesButton.IsEnabled = !active && !Account.IsVisible;
        if (active) SetLives(false);
        Loading.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        Pages.Visibility = active ? Visibility.Hidden : Visibility.Visible;
        Footer.Visibility = active || _settingsInGame ? Visibility.Collapsed : Visibility.Visible;
        MenuList.Visibility = active || _settingsInGame ? Visibility.Collapsed : Visibility.Visible;
        LoadProgress.IsIndeterminate = active && AnimationsEnabled;
    }

    private async Task StartBrowserAsync()
    {
        EndAuthorization();
        _restart = false;
        _navigation = null;
        Play.IsEnabled = false;
        Status.Text = "Iniciando WebView2…";
        SetLoading(true);
        var previous = _browser;
        _browser = null;
        Host.Children.Clear();
        previous?.Dispose();

        try
        {
            var view = new WebView2
            {
                DefaultBackgroundColor = System.Drawing.Color.FromArgb(16, 19, 27),
                CreationProperties = new CoreWebView2CreationProperties
                {
                    AreBrowserExtensionsEnabled = true,
                    AdditionalBrowserArguments = Acceleration.IsChecked == true ? "" : "--disable-gpu",
                    UserDataFolder = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "LegendsIdleLauncher", "WebView2")
                }
            };
            _browser = view;
            view.SizeChanged += (_, _) => UpdateDrawerClip();
            Host.Children.Add(view);
            await view.EnsureCoreWebView2Async().WaitAsync(TimeSpan.FromSeconds(45));
            if (view != _browser) return;
            UpdateDrawerClip();

            view.CoreWebView2.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (view != _browser || !args.IsUserInitiated) return;
                try
                {
                    if (IsGameOrigin(args.OriginalSourceFrameInfo?.Source))
                        QueueGameLink(view, args.Uri);
                }
                catch (Exception ex) when (ex is NotImplementedException or COMException)
                {
                    // Without the originating frame the popup stays blocked.
                }
            };
            view.CoreWebView2.ProcessFailed += (_, args) =>
            {
                if (view == _browser && args.ProcessFailedKind is
                    CoreWebView2ProcessFailedKind.BrowserProcessExited or
                    CoreWebView2ProcessFailedKind.RenderProcessExited)
                    Retry("O WebView2 foi interrompido. Tente novamente.", true);
            };
            view.ZoomFactorChanged += (_, _) =>
            {
                if (_browser != view || _restart) return;
                _syncZoom = true;
                try { Zoom.Value = Math.Round(view.ZoomFactor * 100); }
                finally { _syncZoom = false; }
            };
            ApplyZoom();
            ApplyMemoryMode();
            view.NavigationStarting += OnStarting;
            view.NavigationCompleted += OnCompleted;
            Navigate();
        }
        catch (Exception) when (!IsLoaded) { }
        catch (TimeoutException)
        {
            Retry("O WebView2 demorou para iniciar. Tente novamente.", true);
        }
        catch (Exception)
        {
            Retry("Falha ao iniciar o WebView2. Verifique a instalação do runtime.", true);
        }
    }

    private void Navigate()
    {
        _navigation = null;
        _readyToPlay = false;
        Indicator.Fill = (Brush)FindResource("Muted");
        if (_destination == StartPage && !File.Exists(StartPage.LocalPath))
        {
            Retry("Arquivo teste.html ausente ou inacessível. Restaure o arquivo e tente novamente.");
            return;
        }

        Play.IsEnabled = false;
        Status.Text = _destination == StartPage ? "Abrindo página inicial…" : "Abrindo Legends Idle…";
        SetLoading(_destination == StartPage);
        _timer.Stop();
        _timer.Start();
        try
        {
            _browser!.CoreWebView2.Navigate(_destination.AbsoluteUri);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            Retry("Não foi possível navegar. Tente reiniciar o WebView2.", true);
        }
    }

    private static bool IsGameOrigin(string? source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == GamePage.Scheme &&
        uri.Host == GamePage.Host && uri.Port == GamePage.Port && uri.UserInfo.Length == 0;

    private void WatchChannel(LiveChannel channel)
    {
        SwitchWorkspace(true);
        Multiview.AddChannel(channel);
    }

    private void QueueGameLink(WebView2 view, string address)
    {
        if (!_inGame || _discordAuthorization || !Uri.TryCreate(address, UriKind.Absolute, out var target)) return;
        var channel = LiveChannel.FromGameLink(address);
        if (channel == null && !IsSiteLink(target)) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (view != _browser || _closing || _restart || !_inGame || !Host.IsVisible ||
                _navigation != null || !IsGameOrigin(view.CoreWebView2?.Source)) return;
            if (channel != null) WatchChannel(channel);
            else OpenSite(target);
        });
    }

    private ulong? _clickedLink;

    private void OnStarting(object? sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (sender != _browser || _restart) return;
        Uri.TryCreate(args.Uri, UriKind.Absolute, out var target);
        if (target != null && NavigateDiscord(target, args)) return;
        if (target == null || (target == StartPage ? _destination != StartPage : !IsGameOrigin(args.Uri)))
        {
            args.Cancel = true;
            bool clicked = args.IsRedirected ? _clickedLink == args.NavigationId : args.IsUserInitiated;
            bool openSite = clicked && !_discordAuthorization && target != null && IsSiteLink(target);
            if (sender is WebView2 view && (openSite || (clicked && !args.IsRedirected && !_discordAuthorization)))
                QueueGameLink(view, args.Uri);
            if (args.NavigationId == _navigation)
            {
                _navigation = null;
                _gameRedirect = null;
                _timer.Stop();
                _clickedLink = null;
                if (openSite && _inGame) return;
                if (!_inGame) Retry("Redirecionamento bloqueado pelo launcher.");
                else
                {
                    // Never display the query or fragment of an authorization URL.
                    string host = target is { Scheme: "https", HostNameType: UriHostNameType.Dns }
                        ? target.IdnHost : "destino externo";
                    if (target != null && GoogleAccount(target) && !_discordAuthorization)
                        ShowGoogleHelp(null);
                    else ShowAuthorizationBar($"Redirecionamento bloqueado · {host}");
                }
            }
            return;
        }

        if (!args.IsRedirected)
        {
            _gameRedirect = _inGame && !_discordAuthorization && IsGameOrigin(_browser?.CoreWebView2?.Source)
                ? args.NavigationId : null;
            _clickedLink = args.IsUserInitiated ? _gameRedirect : null;
        }
        _navigation = args.NavigationId;
        _destination = target == StartPage ? StartPage : GamePage;
        _readyToPlay = false;
        Play.IsEnabled = false;
        _timer.Start();
    }

    private async void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (sender != _browser || _restart || args.NavigationId != _navigation) return;
        _navigation = null;
        _gameRedirect = null;
        _clickedLink = null;
        _timer.Stop();
        if (_discordAuthorization)
        {
            if (!args.IsSuccess || args.HttpStatusCode >= 400)
            {
                ShowAuthorizationBar("A autorização do Discord não foi concluída. Volte ao jogo para tentar novamente.");
                return;
            }
            if (!IsGameOrigin(_browser?.CoreWebView2?.Source)) return;
            EndAuthorization();
        }
        if (!args.IsSuccess || args.HttpStatusCode >= 400)
        {
            var reason = args.HttpStatusCode >= 400 ? $"HTTP {args.HttpStatusCode}"
                : args.WebErrorStatus switch
                {
                    CoreWebView2WebErrorStatus.HostNameNotResolved or
                    CoreWebView2WebErrorStatus.CannotConnect => "verifique sua conexão",
                    CoreWebView2WebErrorStatus.ConnectionAborted or
                    CoreWebView2WebErrorStatus.ConnectionReset or
                    CoreWebView2WebErrorStatus.Disconnected => "conexão interrompida",
                    CoreWebView2WebErrorStatus.Timeout => "tempo esgotado",
                    CoreWebView2WebErrorStatus.OperationCanceled => "carregamento cancelado",
                    _ => args.WebErrorStatus.ToString()
                };
            var message = _destination == GamePage && args.HttpStatusCode >= 500
                ? $"Jogo indisponível ({reason})."
                : $"Não foi possível abrir a página ({reason}).";
            Retry(message);
            return;
        }

        var local = _destination == StartPage;
        if (local && !_opening.IsCompleted)
        {
            Status.Text = "Preparando o launcher…";
            await _opening;
            if (!IsLoaded || sender != _browser || _restart || _navigation != null || _closing) return;
        }
        Status.Text = "";
        _readyToPlay = local;
#if LOCAL_BUILDS
        if (local && !_installed && LocalBuild.IsSession) StartLocalChecks();
#endif
        SetLoading(false);
        ShowGame(!local);
        if (!local) _ = Dispatcher.InvokeAsync(() => { OfferSession(); OfferGuide(); });
        RefreshAvailability();
        Play.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        Play.IsEnabled = local && !WaitingForUpdate;
    }

    private void Retry(string message, bool restart = false)
    {
        EndAuthorization();
        _opening = Task.CompletedTask;
        _timer.Stop();
        _readyToPlay = false;
        _restart = restart;
        RecordProblem(restart ? "Falha ao iniciar o WebView2" : "Falha de navegação");
        Indicator.Fill = (Brush)FindResource("Failure");
        Play.ToolTip = null;
        Status.Text = message;
        SetLoading(false);
        if (FullScreen) SetFullScreen(false);
        ShowGame(false);
        AutomationProperties.SetName(Play, "Tentar novamente");
        Play.Content = "Tentar novamente";
        Play.Visibility = Visibility.Visible;
        Play.IsEnabled = true;
    }

    private async void OnPlay(object sender, RoutedEventArgs e)
    {
        if (_readyToPlay)
        {
            if (WaitingForUpdate) return;
#if LOCAL_BUILDS
            if (_localOffer != null) { ApplyLocalBuild(); return; }
#endif
            if (_pendingRestart != null)
            {
                try
                {
                    var package = _pendingRestart.UpdatePendingRestart ?? throw new IOException();
                    await RestartForUpdate(_pendingRestart, package);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Status.Text = "Não foi possível reiniciar. Feche e abra o launcher.";
                }
                return;
            }
            var wasUpdate = _updateAvailable;
            RefreshAvailability();
            if (_updateAvailable)
            {
                if (wasUpdate && _offer != null) await InstallOffer();
                else if (wasUpdate && _progress == null) OpenUpdateFolder();
                return;
            }
            if (wasUpdate) return;
        }
        Indicator.Fill = (Brush)FindResource("Muted");
        if (_restart) await StartBrowserAsync();
        else
        {
            if (_readyToPlay) _destination = GamePage;
            Play.Content = _destination == GamePage ? "JOGAR" : "Carregando…";
            Navigate();
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _fadeComplete) return;
        if (_closing || _installing)
        {
            e.Cancel = true;
            return;
        }
        if (Index(ExitMode) == 2 && !_exitFromTray)
        {
            e.Cancel = true;
            WindowState = WindowState.Minimized;
            if (IsVisible) HideToTray();
            return;
        }
        if (Index(ExitMode) == 1 && !LauncherDialog.ShowPrompt(this, "Fechar launcher?",
            "Deseja encerrar o Legends Idle Launcher?", "Sair"))
        {
            e.Cancel = true;
            return;
        }
        SaveWindow();
        if (!AnimationsEnabled || !IsVisible || WindowState == WindowState.Minimized) return;
        _closing = true;
        e.Cancel = true;
        Frame.IsEnabled = false;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150));
        fade.Completed += (_, _) =>
        {
            _fadeComplete = true;
            Close();
        };
        Frame.BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnClosed(EventArgs e)
    {
        SaveSession(closed: true);
        _endingSession = true;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        _timer.Stop();
        StopRotation();
        _peekTimer.Stop();
        StopMetrics();
        Tools.Stop();
        _activeSite = null;
        foreach (var site in _sites.ToArray()) CloseSite(site);
#if LOCAL_BUILDS
        _localTimer.Stop();
#endif
        StopUpdateChecks();
        StopPresence();
        Tools.DisposeExtensions();
        Account.Release();
        Multiview.Stop();
        DisposeDesktop();
        var view = _browser;
        _browser = null;
        view?.Dispose();
        base.OnClosed(e);
    }
}
