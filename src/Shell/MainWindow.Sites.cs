using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private static readonly Uri WikiHome = new("https://wiki.legendsidle.lol/");
    private void OpenWiki() => OpenSite(WikiHome);

    private sealed class SiteTab(Uri address)
    {
        public bool IsWiki => Address.IdnHost == WikiHome.Host;
        public Uri Address { get; } = address;
        public RadioButton Tab { get; } = new() { GroupName = "Workspace" };
        public WebView2CompositionControl View { get; } = new();
        public string Domain { get; set; } = address.IdnHost;
        public string Message { get; set; } = "Abrindo…";
        public bool Ready { get; set; }
        public bool Pinned { get; set; }
        public Image Icon { get; } = new() { Width = 16, Height = 16 };
        public int IconRequest { get; set; }
    }

    private readonly List<SiteTab> _sites = [];
    private SiteTab? _activeSite;

    private static bool GoogleAccount(Uri target) =>
        target.IdnHost.TrimEnd('.').Equals("accounts.google.com", StringComparison.OrdinalIgnoreCase);

    private static bool TopIdle(Uri target) =>
        target.IdnHost is "topidle.com" or "www.topidle.com" && IsSiteLink(target);

    private const string GoogleHint = "Entre com Google e conclua o voto no navegador.";
    private bool _votePromptOpen;

    private static bool IsSite(Uri target)
    {
        if (target.Scheme != Uri.UriSchemeHttps || !target.IsDefaultPort ||
            target.UserInfo.Length != 0 || target.HostNameType != UriHostNameType.Dns ||
            target.IsLoopback || IsGameOrigin(target.AbsoluteUri)) return false;
        string host = target.IdnHost.TrimEnd('.');
        return host.Contains('.') && !host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            && host != GamePage.Host;
    }

    private static bool IsSiteLink(Uri target) =>
        IsSite(target) && !GoogleAccount(target) && !target.AbsolutePath.Contains("oauth", StringComparison.OrdinalIgnoreCase)
        && target.IdnHost is not ("twitch.tv" or "www.twitch.tv" or "kick.com" or "www.kick.com")
        && !(IsDiscordPage(target) && target.AbsolutePath.StartsWith("/login", StringComparison.OrdinalIgnoreCase));

    private void OpenSite(Uri target, bool pinned = false, bool activate = true)
    {
        if (!_inGame || _discordAuthorization || _closing || !IsSiteLink(target)) return;
        var existing = _sites.FirstOrDefault(s => s.Address.AbsoluteUri == target.AbsoluteUri || (s.IsWiki && target == WikiHome));
        if (existing != null) { if (activate) SwitchWorkspace(false, existing); return; }

        var site = new SiteTab(target) { Pinned = pinned };
        string path = target.AbsolutePath.ToLowerInvariant();
        bool vote = TopIdle(target) || path.Contains("vot") || target.IdnHost.StartsWith("vote.");
        string label = site.IsWiki ? "Wiki" : vote ? "Votação" : target.IdnHost;
        site.Tab.Style = (Style)FindResource("WorkspaceTab");
        AutomationProperties.SetName(site.Tab, label);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var logo = new Grid();
        row.Children.Add(logo);
        logo.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(vote ? "M2,9 L7,14 16,3 M1,18 H18" : "M9,2 H2 V17 H17 V10 M8,11 L18,1 M10,1 H18 V9"),
            Stroke = (Brush)FindResource("Gold"), StrokeThickness = 1.6,
            Width = 15, Height = 15, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center
        });
        logo.Children.Add(site.Icon);
        row.Children.Add(new TextBlock { Text = label, MaxWidth = 156, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9,0,0,0) });
        var close = new Button { Template = (ControlTemplate)FindResource("CloseWorkspaceTab"),
            Width = 22, Height = 22, Margin = new Thickness(8,-2,-11,-2), Cursor = Cursors.Hand, ToolTip = "Fechar aba" };
        AutomationProperties.SetName(close, "Fechar " + label);
        close.Click += (_, e) => { e.Handled = true; CloseSite(site); };
        row.Children.Add(close);
        site.Tab.Content = row;
        site.Tab.Checked += (_, _) => SwitchWorkspace(false, site);

        site.View.CreationProperties = new CoreWebView2CreationProperties
        {
            UserDataFolder = Path.Combine(Path.GetDirectoryName(SettingsFile)!, site.IsWiki ? "Wiki" : "Sites")
        };
        site.View.DefaultBackgroundColor = System.Drawing.Color.FromArgb(8, 15, 25);
        ConfigureTab(site, row, close);
        InsertTab(site);
        SiteHost.Children.Add(site.View);
        UpdateTabs();
        if (activate) SwitchWorkspace(false, site);
        else site.View.Visibility = Visibility.Hidden;
        SaveSession();
        _ = StartSite(site);
    }

    private async Task StartSite(SiteTab site)
    {
        try
        {
            await site.View.EnsureCoreWebView2Async().WaitAsync(TimeSpan.FromSeconds(45));
            if (!_sites.Contains(site)) return;
            var core = site.View.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (!e.IsUserInitiated || site != _activeSite || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var link)) return;
                if (site.IsWiki)
                {
                    if (IsSiteLink(link) && link.IdnHost == WikiHome.Host) core.Navigate(link.AbsoluteUri);
                    return;
                }
                if (GoogleAccount(link)) { ShowGoogleHelp(site); return; }
                Dispatcher.InvokeAsync(() => { if (site == _activeSite) OpenSite(link); });
            };
            core.NavigationStarting += (_, e) =>
            {
                e.Cancel = !Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || !IsSite(uri) ||
                    (site.IsWiki && uri.IdnHost != WikiHome.Host);
                if (!site.IsWiki && uri != null && GoogleAccount(uri))
                {
                    e.Cancel = true;
                    ShowGoogleHelp(site);
                    return;
                }
                SiteStatus(site, e.Cancel ? "Navegação bloqueada." : "Carregando…");
            };
            core.SourceChanged += (_, _) =>
            {
                if (Uri.TryCreate(core.Source, UriKind.Absolute, out var current) && IsSite(current))
                    site.Domain = current.IdnHost;
                UpdateSiteBar(site);
            };
            core.HistoryChanged += (_, _) => UpdateSiteBar(site);
            core.NavigationCompleted += (_, e) =>
            {
                if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    SiteStatus(site, e.IsSuccess && e.HttpStatusCode < 400 ? "" : "Não foi possível carregar esta página.");
            };
            try { core.FaviconChanged += (_, _) => LoadIcon(site, core); }
            catch (Exception ex) when (ex is NotImplementedException or COMException) { }
            site.Ready = true;
            core.Navigate(site.Address.AbsoluteUri);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or IOException
            or UnauthorizedAccessException or TimeoutException or NotImplementedException or ArgumentException)
        {
            SiteStatus(site, "Não foi possível abrir o site. Feche a aba e tente novamente.");
        }
    }

    private void SiteStatus(SiteTab site, string message)
    {
        site.Message = message;
        UpdateSiteBar(site);
    }

    private void ShowGoogleHelp(SiteTab? site)
    {
        if (site != null && !TopIdle(site.Address))
        {
            SiteStatus(site, "O login do Google exige um navegador externo.");
            return;
        }
        if (site == null) ShowAuthorizationBar(GoogleHint, true);
        else SiteStatus(site, GoogleHint);
        if (_votePromptOpen || _closing || site != _activeSite) return;
        _votePromptOpen = true;
        // Leave the WebView2 navigation callback before opening a modal window.
        Dispatcher.InvokeAsync(() =>
        {
            try
            {
                var button = site == null ? BrowserVoteFallback : BrowserVote;
                if (_closing || !IsActive || !button.IsVisible || _activeSite != site) return;
                if (LauncherDialog.ShowPrompt(this, "Votar com o Google",
                    "Para votar com o Google, faça login e conclua o voto no navegador.\n\n" +
                    "No TopIdle, escolha “Continuar com o Google”, confira seu nome de jogador e confirme o voto.",
                    "Abrir no navegador") && site == _activeSite && button.IsVisible)
                    OpenTopIdle(button, new RoutedEventArgs());
            }
            finally { _votePromptOpen = false; }
        });
    }

    private void OpenTopIdle(object sender, RoutedEventArgs e)
    {
        if (_closing || !_inGame) return;
        bool fallback = sender == BrowserVoteFallback && BrowserVoteFallback.IsVisible;
        var site = fallback ? null : _activeSite;
        var address = fallback ? new Uri("https://topidle.com/jogo/legendsidle-9b5903") : site?.Address;
        if (address == null || !TopIdle(address)) return;
        void Report(string message)
        {
            if (site != null) SiteStatus(site, message);
            else AuthorizationStatus.Text = message;
        }
        try
        {
            // Restart at the original voting link, never the OAuth redirect or its state.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address.AbsoluteUri)
                { UseShellExecute = true });
            Report("Confira seu nome de jogador e conclua o voto no navegador.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Report("Não foi possível abrir o navegador padrão do Windows.");
        }
    }

    private void UpdateSiteBar(SiteTab site)
    {
        if (site != _activeSite) return;
        BrowserVote.Visibility = TopIdle(site.Address) ? Visibility.Visible : Visibility.Collapsed;
        SiteDomain.Text = site.Domain;
        SiteMessage.Text = site.Message;
        BackSite.IsEnabled = site.Ready && site.View.CanGoBack;
    }

    private void GoBackSite(object sender, RoutedEventArgs e)
    {
        if (_activeSite is { Ready: true } site && site.View.CanGoBack) site.View.GoBack();
    }

    private void RefreshSite(object sender, RoutedEventArgs e)
    {
        if (_activeSite is { Ready: true } site) site.View.Reload();
    }

    private void CloseSite(SiteTab site)
    {
        if (!_sites.Remove(site)) return;
        if (!_endingSession) _lastClosed = site.Address;
        if (_activeSite == site) SwitchWorkspace(false);
        SiteTabs.Children.Remove(site.Tab);
        SiteHost.Children.Remove(site.View);
        site.View.Dispose();
        SaveSession();
        UpdateTabs();
    }
}
