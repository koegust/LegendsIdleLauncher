using System.IO;

using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Web.WebView2.Core;

namespace LegendsIdleLauncher;

public partial class ToolsPanel
{
    private static string NewPackagePath() => Path.Combine(Root, "package-" + Guid.NewGuid().ToString("N"));
    private static string BackupPath(string path) => path + ".previous";
    private static bool IsManaged(string path)
    {
        var name = Path.GetFileName(path);
        return Path.GetDirectoryName(path) == Root && name.StartsWith("package-", StringComparison.Ordinal)
            && Guid.TryParseExact(name[8..], "N", out _);
    }
    private static bool HasBackup(string path) => (path == PinkFolder || IsManaged(path)) &&
        File.Exists(Path.Combine(BackupPath(path), "manifest.json"));

    // Resume interrupted directory swaps before the WebView2 profile loads.
    private static void RecoverPackage(string folder)
    {
        if (folder != PinkFolder && !IsManaged(folder)) return;
        string backup = BackupPath(folder);
        string retired = backup + ".retiring";
        try
        {
            if (!Directory.Exists(folder) && HasBackup(folder)) Directory.Move(backup, folder);
            if (!Directory.Exists(retired) || ReadExtension(folder) == null) return;
            if (!Directory.Exists(backup)) Directory.Move(retired, backup);
            else if (HasBackup(folder)) ExtensionPackage.Discard(retired);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leave locked files intact. A pending swap blocks new updates.
        }
    }

    private void UpdatePackage(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var entry = (button.DataContext as Card)?.Entry;
        var menu = new ContextMenu
        {
            PlacementTarget = button, Placement = PlacementMode.Bottom, VerticalOffset = 5,
            Style = (Style)FindResource("LauncherMenu"), MinWidth = button.ActualWidth
        };
        MenuItem Option(string title, string icon) => new()
        {
            Header = title, Tag = FindResource(icon), Style = (Style)FindResource("LauncherOption")
        };
        if (entry == null)
        {
            var check = Option("Verificar versão", "PackageRefresh");
            check.ToolTip = "Consultar o aviso da PINKWARD no GitHub";
            check.Click += async (_, _) => await RunExtensionAction(() => QueryPinkVersion(false));
            menu.Items.Add(check);
        }
        foreach (bool zip in new[] { true, false })
        {
            var item = zip ? Option("Escolher ZIP", "PackageZip") : Option("Escolher pasta", "PackageFolder");
            item.Click += async (_, _) =>
            {
                var owner = Window.GetWindow(this);
                string source;
                if (zip)
                {
                    var picker = new Microsoft.Win32.OpenFileDialog { Title = "Nova versão", Filter = "Arquivo ZIP|*.zip" };
                    if (picker.ShowDialog(owner) != true) return;
                    source = picker.FileName;
                }
                else
                {
                    var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Pasta da nova versão" };
                    if (picker.ShowDialog(owner) != true) return;
                    source = picker.FolderName;
                }
                await RunExtensionAction(() => ChangePackage(entry, source, false));
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async void RestorePackage(object sender, RoutedEventArgs e)
    {
        var entry = (((Button)sender).DataContext as Card)?.Entry;
        await RunExtensionAction(() => ChangePackage(entry, BackupPath(entry?.Folder ?? PinkFolder), true));
    }

    private static async Task Reinstall(CoreWebView2Profile profile, string folder, string expectedId)
    {
        var extension = await profile.AddBrowserExtensionAsync(folder);
        if (extension.Id != expectedId)
        {
            await extension.RemoveAsync();
            throw new InvalidDataException("O identificador da extensão mudou.");
        }
        // Reinstalling a disabled package can return a stale enabled flag.
        var current = (await profile.GetBrowserExtensionsAsync()).Single(x => x.Id == expectedId);
        await current.EnableAsync(true);
        if (!(await profile.GetBrowserExtensionsAsync()).Any(x => x.Id == expectedId && x.IsEnabled))
            throw new InvalidDataException("O WebView2 não confirmou a ativação da extensão.");
    }

    private static string ManifestKey(JsonElement manifest) =>
        manifest.TryGetProperty("key", out var key) ? key.GetString() ?? "" : "";

    private static void ValidateIdentity(string current, string next, bool pink)
    {
        var a = ExtensionPackage.Manifest(current);
        var b = ExtensionPackage.Manifest(next);
        if (ManifestKey(a) != ManifestKey(b) || a.GetProperty("name").GetString() != b.GetProperty("name").GetString())
            throw new InvalidDataException("Escolha um pacote da mesma extensão.");
        if (!pink) return;
        static IEnumerable<string> Permissions(JsonElement manifest)
        {
            foreach (string key in new[] { "permissions", "host_permissions", "optional_permissions", "optional_host_permissions" })
                if (manifest.TryGetProperty(key, out var values))
                    foreach (var value in values.EnumerateArray()) yield return key + "/" + value.GetString();
            if (manifest.TryGetProperty("content_scripts", out var scripts))
                foreach (var script in scripts.EnumerateArray())
                    foreach (var match in script.GetProperty("matches").EnumerateArray()) yield return "match/" + match.GetString();
        }
        if (Permissions(b).Except(Permissions(a)).Any())
            throw new InvalidDataException("Essa versão da PINKWARD pede novos acessos. Confira o manifesto antes de instalar.");
    }

    private async Task ChangePackage(Entry? entry, string source, bool restore, byte[]? download = null, string? expectedVersion = null)
    {
        bool pink = entry == null;
        var current = entry?.Folder ?? PinkFolder;
        var original = ReadExtension(current) ?? throw new InvalidDataException("A pasta atual está indisponível.");
        using var package = await Task.Run(() => ExtensionPackage.Stage(source, Root, download));
        var next = ReadExtension(package.DirectoryPath) ?? throw new InvalidDataException("Manifesto inválido.");
        if (download != null && (!pink || next.Version != expectedVersion))
            throw new InvalidDataException("A versão baixada não confere com a versão anunciada.");
        ValidateIdentity(current, package.DirectoryPath, pink);
        if (original.Name != next.Name || (pink && next.Name != PinkName))
            throw new InvalidDataException("O nome da extensão não confere.");
        int comparison = ExtensionPackage.VersionNumber(next.Version).CompareTo(ExtensionPackage.VersionNumber(original.Version));
        if (comparison == 0) throw new InvalidDataException("A versão " + next.Version + " já está instalada.");
        if (!restore && comparison < 0) throw new InvalidDataException("Selecione uma versão mais recente.");
        if (restore && !HasBackup(current)) throw new InvalidDataException("Backup indisponível.");

        var browser = pink ? GameBrowser?.Invoke() ?? throw new InvalidOperationException() : null;
        var profile = browser?.Profile ?? (entry!.Id == null ? null : await LoadProfile());
        var installed = browser != null ? await FindPinkward(browser) : _installed.GetValueOrDefault(entry!.Id ?? "");
        bool active = installed?.IsEnabled == true;
        bool migrate = !pink && !IsManaged(current);
        string verb = restore ? "Reverter" : "Atualizar";
        string warning = active && pink ? "\nO jogo será recarregado e a ação em andamento poderá ser interrompida." : "";
        if (migrate && installed != null) warning += "\nA pasta antiga será preservada. A migração pode redefinir as preferências.";
        if (!ExtensionsPage.IsVisible || !LauncherDialog.ShowPrompt(Window.GetWindow(this), verb + " extensão",
            $"{original.Name}\nv{original.Version} → v{next.Version}\n\nA v{original.Version} será o único backup e substituirá o anterior. Use apenas pacotes de origem confiável.{warning}", verb)) return;

        string folder = migrate ? NewPackagePath() : current;
        string backup = BackupPath(folder);
        string retired = backup + ".retiring";
        if (Directory.Exists(retired))
            throw new InvalidDataException("Há uma troca pendente. Reinicie o launcher antes de atualizar.");
        if (migrate)
        {
            using var copy = await Task.Run(() => ExtensionPackage.Stage(current, Root));
            Directory.Move(copy.DirectoryPath, folder);
        }

        bool moved = false, replaced = false, committed = false;
        CoreWebView2BrowserExtension? migrated = null;
        try
        {
            if (Directory.Exists(backup)) Directory.Move(backup, retired);
            Directory.Move(folder, backup);
            moved = true;
            Directory.Move(package.DirectoryPath, folder);
            replaced = true;
            if (active)
            {
                if (migrate) migrated = await profile!.AddBrowserExtensionAsync(folder);
                else await Reinstall(profile!, folder, installed!.Id);
            }
            if (migrate)
            {
                var replacement = new Entry(folder, migrated?.Id, current);
                SaveEntries(_entries.Select(x => x == entry ? replacement : x).ToArray());
            }
            committed = true;
            ExtensionPackage.Discard(retired);
            if (migrate && installed != null && installed.Id != migrated?.Id) await installed.RemoveAsync();
            if (pink && active) browser!.Reload();
            ExtensionNotice.Text = $"{next.Name} · v{next.Version} instalada. Backup da v{original.Version} disponível.";
            ExtensionNoticePosted?.Invoke(pink ? "pink" : "extension-" + next.Name, "Extensão atualizada", ExtensionNotice.Text);
            if (Directory.Exists(retired))
                ExtensionNotice.Text += " O Windows bloqueou a limpeza do backup antigo. Reinicie o launcher.";
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (committed) throw new InvalidDataException("Versão instalada. Reinicie o launcher para conferir a alteração.", error);
            try
            {
                if (migrated != null && migrated.Id != installed?.Id) await migrated.RemoveAsync();
                if (replaced) Directory.Move(folder, package.DirectoryPath);
                if (moved) Directory.Move(backup, folder);
                if (Directory.Exists(retired)) Directory.Move(retired, backup);
                if (migrate) ExtensionPackage.Discard(folder);
                else if (active && replaced) await Reinstall(profile!, folder, installed!.Id);
            }
            catch (Exception recovery) when (recovery is not OutOfMemoryException)
            {
                throw new InvalidDataException("Falha na recuperação. Confira a pasta da extensão e o backup antes de tentar novamente.", recovery);
            }
            throw new InvalidDataException("A troca falhou. A versão anterior foi mantida.", error);
        }
        finally
        {
            if (pink) await RefreshPinkward();
            else if (profile != null) await LoadProfile();
        }
    }
}
