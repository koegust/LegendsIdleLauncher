using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;

namespace LegendsIdleLauncher;

public partial class ToolsPanel
{
    public static readonly DependencyProperty UpdateDotProperty = DependencyProperty.Register(
        nameof(UpdateDot), typeof(Visibility), typeof(ToolsPanel), new PropertyMetadata(Visibility.Collapsed));
    public Visibility UpdateDot
    {
        get => (Visibility)GetValue(UpdateDotProperty);
        private set => SetValue(UpdateDotProperty, value);
    }

    private string? _pinkRelease;
    internal event Action<string, string, string>? ExtensionNoticePosted;
    private int _checkNumber;
    private static HttpClient PinkClient(int maxBytes, int seconds)
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(seconds), MaxResponseContentBufferSize = maxBytes
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LegendsIdleLauncher");
        return client;
    }

    internal Task CheckPinkVersionOnStartup()
    {
        RecoverPackage(PinkFolder);
        return Directory.Exists(PinkFolder) ? QueryPinkVersion(true) : Task.CompletedTask;
    }

    private void ShowPinkOffer(string? installed)
    {
        bool newer = false;
        if (installed != null && _pinkRelease != null)
        {
            try { newer = ExtensionPackage.VersionNumber(_pinkRelease) > ExtensionPackage.VersionNumber(installed); }
            catch (InvalidDataException) { }
        }
        UpdateDot = PinkDownload.Visibility = newer ? Visibility.Visible : Visibility.Collapsed;
        if (newer) ExtensionNoticePosted?.Invoke("pink", "Atualização da PINKWARD",
            $"Versão {_pinkRelease} disponível em Ferramentas → Extensões.");
        PinkDownload.Content = newer ? $"Baixar e atualizar para v{_pinkRelease}" : "";
    }

    private async Task QueryPinkVersion(bool silent)
    {
        const string noticeUrl = "https://raw.githubusercontent.com/melinha-legendsidle/pinkward/main/aviso.json";
        int check = ++_checkNumber;
        if (!silent) PinkStatus.Text = "Consultando o GitHub…";
        try
        {
            using var client = PinkClient(65536, 10);
            using var notice = JsonDocument.Parse(await client.GetByteArrayAsync(noticeUrl));
            string version = notice.RootElement.GetProperty("chrome").GetString() ?? "";
            ExtensionPackage.VersionNumber(version);
            if (check != _checkNumber) return;
            var info = ReadExtension(PinkFolder);
            if (info?.Name != PinkName) throw new InvalidDataException();
            _pinkRelease = version;
            ShowPinkOffer(info.Version);
            if (!silent) PinkStatus.Text = UpdateDot == Visibility.Visible ? "" : $"A versão {info.Version} está atualizada.";
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!silent && check == _checkNumber)
                PinkStatus.Text = "Não foi possível verificar a versão. Tente mais tarde ou escolha um arquivo local.";
        }
    }

    private static async Task<byte[]> FetchPinkZip(string version)
    {
        const string repo = "melinha-legendsidle/pinkward";
        ExtensionPackage.VersionNumber(version);
        string url = $"https://github.com/{repo}/releases/download/v{version}/PINKWARD.zip";
        using var api = PinkClient(512 * 1024, 15);
        using var release = JsonDocument.Parse(await api.GetByteArrayAsync(
            $"https://api.github.com/repos/{repo}/releases/tags/v{version}"));
        var asset = release.RootElement.GetProperty("assets").EnumerateArray().Single(a =>
            a.GetProperty("browser_download_url").GetString() == url);
        var digest = asset.GetProperty("digest").GetString();
        const int maxSize = 32 * 1024 * 1024;
        long size = asset.GetProperty("size").GetInt64();
        if (size is <= 0 or > maxSize || string.IsNullOrEmpty(digest)) throw new InvalidDataException();

        using var client = PinkClient(maxSize, 45);
        using var request = await client.GetAsync(url);
        byte[] bytes;
        if (request.IsSuccessStatusCode) bytes = await request.Content.ReadAsByteArrayAsync();
        else
        {
            var location = request.Headers.Location;
            if ((int)request.StatusCode is < 300 or >= 400 || location is not { IsAbsoluteUri: true } ||
                location.Scheme != "https" || !location.IsDefaultPort || location.UserInfo.Length != 0 ||
                location.Host != "release-assets.githubusercontent.com")
                throw new InvalidDataException();
            bytes = await client.GetByteArrayAsync(location);
        }
        if (bytes.LongLength != size ||
            !string.Equals("sha256:" + Convert.ToHexString(SHA256.HashData(bytes)), digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        return bytes;
    }

    private async void DownloadPinkward(object sender, RoutedEventArgs e)
    {
        if (_pinkRelease is not string version) return;
        await RunExtensionAction(async () =>
        {
            PinkStatus.Text = $"Baixando e verificando a versão {version}…";
            byte[] bytes;
            try { bytes = await FetchPinkZip(version); }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                PinkStatus.Text = "Falha ao baixar ou validar o ZIP oficial. Tente novamente ou escolha o ZIP local.";
                return;
            }
            PinkStatus.Text = "";
            await ChangePackage(null, "", false, bytes, version);
        });
    }
}
