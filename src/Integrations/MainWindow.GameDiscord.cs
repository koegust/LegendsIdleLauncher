using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private bool _discordAuthorization;
    private ulong? _gameRedirect;

    private static bool IsDiscordPage(Uri target) =>
        target.Scheme == Uri.UriSchemeHttps && target.IsDefaultPort &&
        target.UserInfo.Length == 0 && target.Host == "discord.com";

    private static bool IsDiscordConsent(Uri target)
    {
        if (!IsDiscordPage(target) || target.AbsolutePath.TrimEnd('/') is not
            ("/oauth2/authorize" or "/api/oauth2/authorize")) return false;

        var query = System.Web.HttpUtility.ParseQueryString(target.Query);
        var client = query.GetValues("client_id");
        var callback = query.GetValues("redirect_uri");
        return client is [var id] && id.Length is >= 17 and <= 20 && id.All(char.IsAsciiDigit)
            && callback is [var address] && IsGameOrigin(address);
    }

    private bool NavigateDiscord(Uri target, CoreWebView2NavigationStartingEventArgs args)
    {
        if (!_inGame || !IsDiscordPage(target)) return false;
        bool fromGame = args.IsRedirected
            ? _gameRedirect == args.NavigationId
            : args.IsUserInitiated && IsGameOrigin(_browser?.CoreWebView2?.Source);
        bool login = _discordAuthorization && target.AbsolutePath.TrimEnd('/') is
            "/login" or "/login/mfa" or "/login/verify" or "/verify";
        if (!login && !((_discordAuthorization || fromGame) && IsDiscordConsent(target))) return false;

        _discordAuthorization = true;
        _gameRedirect = null;
        _navigation = args.NavigationId;
        _timer.Stop();
        ShowAuthorizationBar("Discord  ·  discord.com     Confira as permissões antes de autorizar.");
        return true;
    }

    private void ShowAuthorizationBar(string text, bool offerVoting = false)
    {
        BrowserVoteFallback.Visibility = offerVoting ? Visibility.Visible : Visibility.Collapsed;
        AuthorizationStatus.Text = text;
        AuthorizationBack.Content = _discordAuthorization ? "Voltar ao jogo" : "Fechar";
        AuthorizationBar.Visibility = Visibility.Visible;
    }

    private void EndAuthorization()
    {
        _discordAuthorization = false;
        _gameRedirect = null;
        AuthorizationBar.Visibility = Visibility.Collapsed;
    }

    private void ReturnFromAuthorization(object sender, RoutedEventArgs e)
    {
        bool returnToGame = _discordAuthorization;
        EndAuthorization();
        if (returnToGame && _inGame && !_closing)
        {
            _destination = GamePage;
            Navigate();
        }
    }
}
