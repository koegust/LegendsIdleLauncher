using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LegendsIdleLauncher;

public partial class StreamingAccount : UserControl
{
    private string _platform = "";
    private WebView2CompositionControl? _view;
    private bool _clearing;
    internal event Action<string>? Returning;
    internal event Action<string>? Disconnecting;

    public StreamingAccount() => InitializeComponent();

    internal async void Open(string platform)
    {
        Release();
        _platform = platform;
        var home = StreamingProfile.Home(platform);
        Heading.Text = $"Conta · {platform}";
        Origin.Text = home.GetLeftPart(UriPartial.Authority);
        Visibility = Visibility.Visible;
        Disconnect.IsEnabled = false;
        Notice.Text = "Abrindo a página oficial…";
        var view = new WebView2CompositionControl
        {
            CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = StreamingProfile.Folder(platform) },
            DefaultBackgroundColor = System.Drawing.Color.FromArgb(8, 15, 25)
        };
        _view = view;
        Surface.Children.Add(view);
        try
        {
            await view.EnsureCoreWebView2Async().WaitAsync(TimeSpan.FromSeconds(45));
            if (view != _view) return;
            var core = view.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsWebMessageEnabled = false;
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                Notice.Text = "Janelas externas estão bloqueadas. Use o login direto da plataforma.";
            };
            core.NavigationStarting += (_, args) =>
            {
                if (_clearing && args.Uri == "about:blank") return;
                if (!StreamingProfile.Allowed(platform, args.Uri))
                {
                    args.Cancel = true;
                    Notice.Text = "Endereço externo bloqueado. Use o login direto da plataforma.";
                }
            };
            core.SourceChanged += (_, _) =>
            {
                if (view == _view && StreamingProfile.Allowed(platform, core.Source))
                    Origin.Text = new Uri(core.Source).GetLeftPart(UriPartial.Authority);
            };
            core.NavigationCompleted += (_, args) =>
            {
                if (view != _view || _clearing || args.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                Notice.Text = args.IsSuccess && args.HttpStatusCode < 400
                    ? "Confira o menu da conta na página oficial. Se aparecer Entrar, faça login aqui."
                    : "Não foi possível abrir a página. Verifique a conexão e clique em Reabrir.";
            };
            core.ProcessFailed += (_, _) =>
            {
                if (view == _view) Notice.Text = "O navegador foi interrompido. Clique em Reabrir.";
            };
            Disconnect.IsEnabled = true;
            core.Navigate(home.AbsoluteUri);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or IOException
            or UnauthorizedAccessException or TimeoutException or ArgumentException or NotImplementedException)
        {
            if (view == _view) Notice.Text = "Não foi possível abrir a conta. Verifique o WebView2 e clique em Reabrir.";
        }
    }

    private void Reopen(object sender, RoutedEventArgs e) => Open(_platform);

    private void Return(object sender, RoutedEventArgs e)
    {
        Release();
        Visibility = Visibility.Collapsed;
        Returning?.Invoke(_platform);
    }

    private async void SignOut(object sender, RoutedEventArgs e)
    {
        if (_view is not { } view || _clearing) return;
        if (!LauncherDialog.ShowPrompt(Window.GetWindow(this), $"Desconectar · {_platform}",
            $"Fechar as lives da {_platform} e limpar os dados desta plataforma no launcher? O vínculo no jogo será mantido.",
            "Desconectar")) return;

        _clearing = true;
        Back.IsEnabled = Retry.IsEnabled = Disconnect.IsEnabled = false;
        Notice.Text = "Limpando a sessão local…";
        try
        {
            Disconnecting?.Invoke(_platform);
            var core = view.CoreWebView2;
            var blank = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Completed(object? source, CoreWebView2NavigationCompletedEventArgs args)
            {
                if (core.Source == "about:blank" && args.IsSuccess) blank.TrySetResult(true);
            }
            core.NavigationCompleted += Completed;
            try
            {
                core.Navigate("about:blank");
                await blank.Task.WaitAsync(TimeSpan.FromSeconds(10));
            }
            finally { if (_view == view) core.NavigationCompleted -= Completed; }
            if (_view != view) return;
            await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.AllSite);
            if (_view != view) return;
            Release();
            Notice.Text = "Sessão local apagada. Use Reabrir para entrar novamente.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or TimeoutException or NotImplementedException or IOException or UnauthorizedAccessException)
        {
            Notice.Text = "Não foi possível confirmar a limpeza. Reabra a página e tente novamente.";
        }
        finally
        {
            _clearing = false;
            Back.IsEnabled = Retry.IsEnabled = true;
        }
    }

    internal void Release()
    {
        var previous = _view;
        _view = null;
        Surface.Children.Clear();
        previous?.Dispose();
    }
}
