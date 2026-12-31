using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace LegendsIdleLauncher;

public partial class ToolsPanel
{
    private const string PinkName = "PINKWARD · Legends Idle";
    private static string PinkFolder => Path.Combine(Root, "PINKWARD");
    internal Func<CoreWebView2?>? GameBrowser { get; set; }

    private static async Task<CoreWebView2BrowserExtension?> FindPinkward(CoreWebView2 browser) =>
        (await browser.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(item => item.Name == PinkName);

    private async Task RefreshPinkward()
    {
        var info = ReadExtension(PinkFolder);
        PinkRestore.Visibility = HasBackup(PinkFolder) ? Visibility.Visible : Visibility.Collapsed;
        PinkSwitch.IsEnabled = false;
        PinkState.Visibility = Visibility.Collapsed;
        PinkSwitch.IsChecked = false;
        PinkStatus.Text = "Verificando…";
        GameExtensions.Visibility = Directory.Exists(PinkFolder) ? Visibility.Visible : Visibility.Collapsed;
        try
        {
            if (GameBrowser?.Invoke() is not { } browser) throw new InvalidOperationException();
            var installed = await FindPinkward(browser);
            if (installed != null) GameExtensions.Visibility = Visibility.Visible;
            bool active = installed?.IsEnabled == true;
            bool valid = info?.Name == PinkName;
            PinkIcon.Source = valid ? info!.Icon : null;
            PinkVersion.Text = valid ? $"v{info!.Version}" : "";
            PinkSwitch.IsChecked = active;
            PinkSwitch.IsEnabled = valid || active;
            if (PinkSwitch.IsEnabled) PinkState.Visibility = Visibility.Visible;
            PinkStatus.Text = valid ? "" : "Confira os arquivos da PINKWARD.";
            ShowPinkOffer(info?.Version);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            PinkStatus.Text = "Não foi possível verificar a extensão no WebView2.";
        }
    }

    private async void TogglePinkward(object sender, RoutedEventArgs e)
    {
        bool enable = PinkSwitch.IsChecked == true;
        PinkSwitch.IsChecked = !enable;
        string action = enable ? "Ativar" : "Desativar";
        string message = enable
            ? "A PINKWARD poderá ler a página e realizar ações no jogo. O jogo será recarregado e uma ação em andamento poderá ser interrompida."
            : "O jogo será recarregado para retirar a PINKWARD. Uma ação em andamento poderá ser interrompida.";
        if (!LauncherDialog.ShowPrompt(Window.GetWindow(this), action + " PINKWARD", message, action)) return;
        await RunExtensionAction(async () =>
        {
            try
            {
                await ApplyPinkward(enable);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                ExtensionNotice.Text = "Confira o estado da PINKWARD. Se a página não foi recarregada, reinicie o launcher.";
            }
            finally
            {
                await RefreshPinkward();
            }
        });
    }

    private async Task ApplyPinkward(bool enable)
    {
        var browser = GameBrowser?.Invoke() ?? throw new InvalidOperationException();
        var installed = await FindPinkward(browser);
        if (enable && ReadExtension(PinkFolder)?.Name != PinkName) throw new InvalidDataException();
        if (installed != null && enable) await Reinstall(browser.Profile, PinkFolder, installed.Id);
        else if (installed != null) await installed.EnableAsync(false);
        else if (enable) await browser.Profile.AddBrowserExtensionAsync(PinkFolder);
        if (browser != GameBrowser?.Invoke() || ((await FindPinkward(browser))?.IsEnabled == true) != enable)
            throw new InvalidOperationException();
        browser.Reload();
    }
}
