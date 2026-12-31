using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private readonly Queue<string> _supportEvents = new();

    // Only fixed categories are recorded. Do not include URLs, exceptions or profile paths.
    private void RecordProblem(string category)
    {
        if (_supportEvents.Count == 12) _supportEvents.Dequeue();
        _supportEvents.Enqueue($"{DateTime.Now:HH:mm}  {category}");
    }

    private static string RuntimeVersion()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return "Indisponível"; }
    }

    private static byte[] OriginalPage()
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("Launcher.StartPage")
            ?? throw new InvalidDataException();
        using var contents = new MemoryStream();
        stream.CopyTo(contents);
        return contents.ToArray();
    }

    private static string InspectFiles()
    {
        var issues = new List<string>();
        try
        {
            var page = OriginalPage();
            if (!File.Exists(StartPage.LocalPath) || new FileInfo(StartPage.LocalPath).Length != page.Length ||
                !File.ReadAllBytes(StartPage.LocalPath).SequenceEqual(page)) issues.Add("teste.html");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { issues.Add("teste.html"); }
        foreach (var name in new[] { "LegendsIdleLauncher.dll", "Microsoft.Web.WebView2.Core.dll",
            "Microsoft.Web.WebView2.Wpf.dll", "LegendsIdleTransition.exe" })
        {
            try { AssemblyName.GetAssemblyName(Path.Combine(AppContext.BaseDirectory, name)); }
            catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
            { issues.Add(name); }
        }
        return issues.Count == 0 ? "Página local e componentes disponíveis" : "Verifique " + string.Join(", ", issues);
    }

    private void ShowSupportStatus() => IntegrityStatus.Text = $"WebView2  ·  {RuntimeVersion()}";

    private void InspectLauncher(object sender, RoutedEventArgs e)
    {
        ShowSupportStatus();
        IntegrityStatus.Text += "\n" + InspectFiles();
    }

    private void RepairStartPage(object sender, RoutedEventArgs e)
    {
        if (!LauncherDialog.ShowPrompt(this, "Reparar página inicial?",
            "O arquivo local teste.html será restaurado a partir desta versão do launcher.", "Reparar")) return;
        try
        {
            var file = StartPage.LocalPath;
            File.WriteAllBytes(file + ".tmp", OriginalPage());
            File.Move(file + ".tmp", file, true);
            InspectLauncher(sender, e);
            if (!_inGame && !_readyToPlay) IntegrityStatus.Text += "\nVolte ao início e tente novamente.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            IntegrityStatus.Text = "Não foi possível restaurar a página. Verifique a permissão da pasta.";
            RecordProblem("Falha no reparo da página local");
        }
    }

    private async void ClearGameCache(object sender, RoutedEventArgs e)
    {
        if (_browser?.CoreWebView2 is not { } game)
        {
            CacheHint.Text = "Aguarde a inicialização do WebView2.";
            return;
        }
        if (!LauncherDialog.ShowPrompt(this, "Limpar cache do jogo?",
            "A próxima abertura pode demorar mais. O jogo continuará aberto.", "Limpar")) return;
        var button = (System.Windows.Controls.Button)sender;
        button.IsEnabled = false;
        CacheHint.Text = "Limpando…";
        try
        {
            await game.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);
            CacheHint.Text = "Cache do jogo limpo.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CacheHint.Text = "Não foi possível limpar o cache. Tente novamente.";
            RecordProblem("Falha na limpeza de cache");
        }
        finally { button.IsEnabled = true; }
    }

    private string SupportReport() => string.Join(Environment.NewLine, new[]
    {
        "Legends Idle Launcher  " + VersionText.Text,
        "Windows  " + Environment.OSVersion.Version + "  " + RuntimeInformation.OSArchitecture,
        RuntimeInformation.FrameworkDescription,
        "WebView2  " + RuntimeVersion(),
        InspectFiles(),
        "Eventos desta execução",
        _supportEvents.Count == 0 ? "Nenhuma falha registrada." : string.Join(Environment.NewLine, _supportEvents)
    });

    private void ExportSupport(object sender, RoutedEventArgs e)
    {
        var picker = new SaveFileDialog { FileName = "LegendsIdle-diagnostico.txt", Filter = "Texto (*.txt)|*.txt" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(picker.FileName, SupportReport());
            SupportHint.Text = "Relatório salvo localmente. Revise o arquivo antes de compartilhar.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { SupportHint.Text = "Não foi possível salvar. Escolha outra pasta."; }
    }

    private void ReportIssue(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/koegust/LegendsIdleLauncher/issues/new")
                { UseShellExecute = true });
            SupportHint.Text = "Formulário solicitado no navegador. Nenhum relatório foi enviado.";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { SupportHint.Text = "Não foi possível abrir o navegador padrão."; }
    }
}
