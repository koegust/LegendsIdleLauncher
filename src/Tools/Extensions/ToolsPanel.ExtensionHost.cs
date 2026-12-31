using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LegendsIdleLauncher;

public partial class ToolsPanel
{
    private const string RegistryFile = "extensions.json";
    private sealed record Entry(string Folder, string? Id = null, string? Source = null);
    private sealed record Card(Entry Entry, string Name, string Version, Brush Accent, ImageSource? Icon,
        bool Available, bool Enabled, Uri? Popup)
    {
        public string Folder => Entry.Folder;
        public Visibility CanOpen => Popup == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility CanRestore => HasBackup(Folder) ? Visibility.Visible : Visibility.Collapsed;
    }
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<string, CoreWebView2BrowserExtension> _installed = [];
    private WebView2CompositionControl? _extensionView;
    private Uri? _popup;
    private bool _busy;

    private async void OpenExtensions()
    {
        Page(ExtensionsPage, "Extensões");
        await RunExtensionAction(async () =>
        {
            await RefreshPinkward();
            _entries.Clear();
            string path = Path.Combine(Root, RegistryFile);
            if (File.Exists(path))
                foreach (var entry in JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(path)) ?? [])
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.Folder)) _entries.Add(entry);
            foreach (var entry in _entries) RecoverPackage(entry.Folder);
            if (_entries.Any(x => x.Id != null)) await LoadProfile();
        });
    }

    private async Task<CoreWebView2Profile> LoadProfile()
    {
        if (_extensionView == null)
        {
            var view = new WebView2CompositionControl
            {
                Focusable = false,
                CreationProperties = new CoreWebView2CreationProperties
                {
                    UserDataFolder = Path.Combine(Root, "ExtensionProfile"),
                    AreBrowserExtensionsEnabled = true
                }
            };
            ExtensionHost.Children.Add(view);
            try
            {
                await view.EnsureCoreWebView2Async().WaitAsync(TimeSpan.FromSeconds(30));
                view.CoreWebView2.NewWindowRequested += (_, args) => args.Handled = true;
                view.CoreWebView2.NavigationStarting += (_, args) =>
                    args.Cancel = args.Uri != "about:blank" && (_popup == null ||
                        !Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) ||
                        uri.Scheme != _popup.Scheme || uri.Host != _popup.Host);
                _extensionView = view;
            }
            catch
            {
                ExtensionHost.Children.Remove(view);
                view.Dispose();
                throw;
            }
        }
        var profile = _extensionView.CoreWebView2.Profile;
        var extensions = await profile.GetBrowserExtensionsAsync();
        _installed.Clear();
        foreach (var extension in extensions) _installed[extension.Id] = extension;
        return profile;
    }

    private async Task RunExtensionAction(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        ExtensionsPage.IsEnabled = false;
        ExtensionNotice.Text = "";
        try
        {
            ClosePopup();
            await action();
        }
        catch (InvalidDataException error)
        {
            ExtensionNotice.Text = error.Message;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            ExtensionNotice.Text = "Não foi possível concluir a operação. Confira a pasta, o manifesto e o WebView2.";
        }
        finally
        {
            _busy = false;
            ExtensionsPage.IsEnabled = true;
            RenderExtensions();
            if (ExtensionNotice.Text.Length > 0) ExtensionNotice.BringIntoView();
        }
    }

    private async void AddExtension(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Escolha a pasta com manifest.json" };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        await RunExtensionAction(() =>
        {
            RegisterFolder(picker.FolderName);
            return Task.CompletedTask;
        });
    }

    private void RegisterFolder(string folder)
    {
        var info = ReadExtension(folder);
        if (info == null)
        {
            ExtensionNotice.Text = "Escolha uma pasta com manifest.json válido.";
            return;
        }
        if (info.Name == PinkName && ReadExtension(PinkFolder)?.Name == PinkName)
        {
            ExtensionNotice.Text = "A PINKWARD já está na lista. Use Atualizar no cartão dela.";
            return;
        }
        if (_entries.Any(x => string.Equals(x.Source ?? x.Folder, folder, StringComparison.OrdinalIgnoreCase)))
        {
            ExtensionNotice.Text = "Esta pasta já está na lista.";
            return;
        }
        var destination = NewPackagePath();
        using var package = ExtensionPackage.Stage(folder, Root);
        Directory.Move(package.DirectoryPath, destination);
        try { SaveEntries([.. _entries, new Entry(destination, Source: folder)]); }
        catch { ExtensionPackage.Discard(destination); throw; }
    }

    private void SaveEntries(Entry[] entries)
    {
        Store(RegistryFile, entries);
        _entries.Clear();
        _entries.AddRange(entries);
    }

    private async void ToggleExtension(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: Card card } box) return;
        box.SetCurrentValue(CheckBox.IsCheckedProperty, (bool?)card.Enabled);
        if (!card.Enabled && !LauncherDialog.ShowPrompt(Window.GetWindow(this), "Ativar extensão",
            $"Permitir que {card.Name} execute código no perfil de extensões? Ative apenas pastas de origem confiável. A extensão pode acessar a internet e os dados desse perfil.", "Ativar")) return;
        await RunExtensionAction(() => SetEnabled(card.Entry, !card.Enabled));
    }

    private async Task SetEnabled(Entry entry, bool enabled)
    {
        var profile = await LoadProfile();
        if (entry.Id != null && _installed.TryGetValue(entry.Id, out var existing))
        {
            if (enabled) await Reinstall(profile, entry.Folder, existing.Id);
            else await existing.EnableAsync(false);
            await LoadProfile();
            return;
        }
        if (!enabled || ReadExtension(entry.Folder) == null) throw new InvalidDataException();
        if (_entries.Any(x => x != entry && string.Equals(x.Folder, entry.Folder, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException();
        var extension = await profile.AddBrowserExtensionAsync(entry.Folder);
        try
        {
            SaveEntries(_entries.Select(x => x == entry ? entry with { Id = extension.Id } : x).ToArray());
            _installed[extension.Id] = extension;
        }
        catch
        {
            await extension.RemoveAsync();
            throw;
        }
    }

    private async void RemoveExtension(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Card card }) return;
        await RunExtensionAction(async () =>
        {
            if (card.Entry.Id is string id)
            {
                await LoadProfile();
                if (_installed.TryGetValue(id, out var extension)) await extension.RemoveAsync();
                _installed.Remove(id);
            }
            SaveEntries(_entries.Where(x => x != card.Entry).ToArray());
            if (IsManaged(card.Folder))
            {
                ExtensionPackage.Discard(card.Folder);
                ExtensionPackage.Discard(BackupPath(card.Folder));
            }
        });
    }

    private void OpenPopup(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Card { Popup: Uri uri } } || _extensionView == null) return;
        if (_popup == uri) { ClosePopup(); return; }
        _popup = uri;
        _extensionView.Focusable = true;
        ExtensionHost.Height = 360;
        ExtensionHost.Opacity = 1;
        ExtensionHost.IsHitTestVisible = true;
        _extensionView.CoreWebView2.Navigate(uri.AbsoluteUri);
        ExtensionHost.BringIntoView();
    }

    private void ClosePopup()
    {
        if (_popup == null) return;
        _popup = null;
        if (_extensionView != null) _extensionView.Focusable = false;
        ExtensionHost.Height = 1;
        ExtensionHost.Opacity = 0;
        ExtensionHost.IsHitTestVisible = false;
        _extensionView?.CoreWebView2?.Navigate("about:blank");
    }

    internal void DisposeExtensions() => _extensionView?.Dispose();

    private void RenderExtensions()
    {
        ExtensionCards.Children.Clear();
        foreach (var entry in _entries)
        {
            var info = ReadExtension(entry.Folder);
            _installed.TryGetValue(entry.Id ?? "", out var extension);
            bool enabled = extension?.IsEnabled == true;
            Uri? popup = null;
            if (enabled && !string.IsNullOrWhiteSpace(info?.Popup) &&
                Uri.TryCreate($"chrome-extension://{entry.Id}/{info.Popup.TrimStart('/')}", UriKind.Absolute, out var target)
                && target.Host == entry.Id) popup = target;
            var card = new Card(entry, info?.Name ?? extension?.Name ?? Path.GetFileName(entry.Folder),
                info == null ? "Pasta indisponível" : "v" + info.Version,
                info?.Accent ?? (Brush)FindResource("Muted"), info?.Icon,
                enabled || info != null, enabled, popup);
            ExtensionCards.Children.Add(new ContentControl
            {
                ContentTemplate = (DataTemplate)FindResource("ExtensionCard"), Content = card
            });
        }
    }
}
