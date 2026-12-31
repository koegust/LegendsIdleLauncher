using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LegendsIdleLauncher;

internal sealed class StreamView : Grid, IDisposable
{
    private const string HostName = "lives.launcher.example";
    private readonly bool _chat;
    private readonly string _root;
    private readonly TextBlock _message = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16)
    };
    private WebView2CompositionControl? _browser;
    private string? _page;
    private bool _disposed;
    public LiveChannel Channel { get; }
    internal bool FullChannel { get; private set; }
    private bool _muted;
    private bool _groupSilent;
    internal bool Muted => _muted;
    internal event Action? AudioStarted;
    internal CoreWebView2? Core => _browser?.CoreWebView2;

    internal bool ToggleMute()
    {
        if (Core is { } core) core.IsMuted = !_muted || _groupSilent;
        return _muted = !_muted;
    }

    internal void SetGroupSilent(bool silent)
    {
        _groupSilent = silent;
        if (Core is { } core) core.IsMuted = _muted || silent;
    }

    internal void ToggleChannel()
    {
        FullChannel = !FullChannel;
        Reload();
    }

    internal StreamView(LiveChannel channel, bool chat)
    {
        Channel = channel;
        _chat = chat;
        _root = StreamingProfile.Folder(channel.Platform);
        Children.Add(_message);
        Loaded += Start;
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        Loaded -= Start;
        Reload();
    }

    private Uri PlayerPage(CoreWebView2 core)
    {
        if (_chat && Channel.Platform == "Kick")
            return new Uri($"https://kick.com/popout/{Channel.Name}/chat");

        // The local HTTPS origin hosts only a static iframe, separate from the game.
        var folder = Path.Combine(_root, "Frames");
        Directory.CreateDirectory(folder);
        var source = Channel.Platform == "Kick"
            ? $"https://player.kick.com/{Channel.Name}?autoplay=false"
            : _chat
                ? $"https://www.twitch.tv/embed/{Channel.Name}/chat?parent={HostName}&darkpopout"
                : $"https://player.twitch.tv/?channel={Channel.Name}&parent={HostName}&autoplay=false";
        var file = $"{Guid.NewGuid():N}.html";
        _page = Path.Combine(folder, file);
        File.WriteAllText(_page, $$"""
            <!doctype html><html lang="pt-BR"><meta charset="utf-8">
            <style>body{margin:0;background:#080f19}iframe{display:block;border:0;width:100vw;height:100vh}</style>
            <iframe title="{{Channel.Name}}" src="{{System.Net.WebUtility.HtmlEncode(source)}}" allowfullscreen></iframe></html>
            """);
        core.SetVirtualHostNameToFolderMapping(HostName, folder, CoreWebView2HostResourceAccessKind.Deny);
        return new Uri($"https://{HostName}/{file}");
    }

    internal void RefreshPage()
    {
        try
        {
            if (Core is { } core) core.Reload();
            else Reload();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Reload();
        }
    }

    internal async void Reload()
    {
        if (_disposed) return;
        Release();
        _message.Text = _chat ? "Abrindo chat…" : "Abrindo player…";
        var view = new WebView2CompositionControl
        {
            CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = _root },
            DefaultBackgroundColor = System.Drawing.Color.FromArgb(8, 15, 25)
        };
        _browser = view;
        Children.Insert(0, view);
        try
        {
            await view.EnsureCoreWebView2Async().WaitAsync(TimeSpan.FromSeconds(45));
            if (_browser != view) return;
            var core = view.CoreWebView2;
            core.IsMuted = _muted || _groupSilent;
            if (!_chat)
                core.IsDocumentPlayingAudioChanged += (_, _) =>
                {
                    if (_browser == view && core.IsDocumentPlayingAudio) AudioStarted?.Invoke();
                };
            var full = FullChannel;
            var target = full ? Channel.Address : PlayerPage(core);
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsWebMessageEnabled = false;
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.NavigationStarting += (_, args) =>
                args.Cancel = full ? !StreamingProfile.Allowed(Channel.Platform, args.Uri)
                    : !Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) || uri != target;
            core.NavigationCompleted += (_, args) =>
            {
                if (_browser == view) _message.Text = args.IsSuccess && args.HttpStatusCode < 400
                    ? "" : "Não foi possível carregar. Tente recarregar o painel.";
            };
            core.ProcessFailed += (_, _) =>
            {
                if (_browser == view) _message.Text = "Falha no WebView2. Reabra o painel.";
            };
            core.Navigate(target.AbsoluteUri);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException
            or IOException or UnauthorizedAccessException or TimeoutException or ArgumentException)
        {
            if (_browser == view) _message.Text = "Falha ao iniciar. Tente recarregar o painel.";
        }
    }

    private void Release()
    {
        if (_browser != null)
        {
            var previous = _browser;
            _browser = null;
            Children.Remove(previous);
            previous.Dispose();
        }
        if (_page == null) return;
        try { File.Delete(_page); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _page = null;
    }

    public void Dispose()
    {
        _disposed = true;
        Loaded -= Start;
        Release();
    }
}
