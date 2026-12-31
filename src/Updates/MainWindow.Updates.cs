using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private static readonly string UpdateFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LegendsIdleLauncher", "Atualizacoes");

    private bool _updateAvailable;
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(4) };
    private readonly CancellationTokenSource _updatesLifetime = new();
    private bool _checking;
    private UpdateManager? _pendingRestart;
    private UpdateInfo? _offer;
    private UpdateManager? _source;
    private int? _progress;
    private bool _installed;

    private string? _downloadError;
    private bool WaitingForUpdate => _progress != null || (_checking && _installed && _destination == StartPage);

    private void ClearOffer()
    {
        _offer = null;
        _source = null;
        _downloadError = null;
        ReleaseCard.Visibility = System.Windows.Visibility.Collapsed;
    }

    private void ShowOffer(UpdateManager manager, UpdateInfo release)
    {
        var target = release.TargetFullRelease;
        _source = manager;
        _offer = release;
        _downloadError = null;
        var notes = target.NotesMarkdown?.Trim() ?? "";
        const string marker = "[obrigatoria]";
        if (notes.Split('\n', 2)[0].Trim().Equals(marker, StringComparison.OrdinalIgnoreCase)) notes = notes[marker.Length..].TrimStart();
        ReleaseTitle.Text = $"Novidades da versão {target.Version}";
        ReleaseNotes.Text = notes.Length == 0 ? "O lançamento não inclui notas de versão." : notes[..Math.Min(8000, notes.Length)];
        ReleaseAction.Text = "Atualize para jogar. O launcher reinicia após a instalação.";
        ReleaseCard.Visibility = System.Windows.Visibility.Visible;
        UpdateHint.Text = $"Versão {target.Version} disponível. Consulte Atualizações na tela inicial.";
        if (MenuList.SelectedIndex == 0) MenuList.SelectedIndex = 1;
        RefreshAvailability();
    }

    private async Task DownloadRelease(UpdateManager manager, UpdateInfo release, bool restart)
    {
        var token = _updatesLifetime.Token;
        var target = release.TargetFullRelease;
        _downloadError = null;
        _progress = 0;
        if (restart) Status.Text = "Iniciando download…";
        RefreshAvailability();
        CheckLauncher.Content = "Baixando…";
        _transferTime.Restart();
        int attempt = 0;
        try
        {
            if (target.Size <= 0 || target.SHA256 is not { Length: 64 } || !target.SHA256.All(Uri.IsHexDigit))
                throw new InvalidDataException("Pacote sem SHA-256 válido.");
            while (true)
            {
                int current = ++attempt;
                try
                {
                    await manager.DownloadUpdatesAsync(release, percent => Dispatcher.InvokeAsync(() =>
                    {
                        if (_progress == null || current != attempt) return;
                        _progress = Math.Clamp(percent, _progress.Value, 99);
                        RefreshAvailability();
                    }), token);
                    break;
                }
                catch (Exception ex) when (attempt == 1 && !token.IsCancellationRequested &&
                    ex is not (OutOfMemoryException or UnauthorizedAccessException or ArgumentException))
                {
                    if (restart) Status.Text = "Falha no download. Tentando novamente…";
                    await Task.Delay(1500, token);
                    _progress = 0;
                }
            }
            token.ThrowIfCancellationRequested();
            _progress = 100;
            RefreshAvailability();
            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
            token.ThrowIfCancellationRequested();
            var ready = manager.UpdatePendingRestart ?? throw new IOException();
            if (!ready.Version.Equals(target.Version)) throw new InvalidDataException();
            if (restart && !_inGame && !_closing)
            {
                if (AnimationsEnabled)
                {
                    int remaining = Math.Max(300, 2800 - (int)_transferTime.ElapsedMilliseconds);
                    await Task.Delay(remaining, token);
                }
                await RestartForUpdate(manager, ready);
                return;
            }
            ClearOffer();
            UpdateHint.Text = $"A versão {ready.Version} será aplicada na próxima abertura do launcher.";
            Notify("launcher", "Atualização pronta", UpdateHint.Text);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && !token.IsCancellationRequested)
        {
            _downloadError = ex is Velopack.Exceptions.ChecksumFailedException or InvalidDataException
                ? "Pacote inválido. Tente novamente." : "Falha ao atualizar. Tente novamente.";
            UpdateHint.Text = _downloadError;
            if (restart) ReleaseAction.Text = _downloadError + " A atualização é obrigatória.";
            else Notify("launcher", "Falha na atualização", _downloadError);
        }
        finally
        {
            _progress = null;
            RefreshAvailability();
        }
    }

    private async Task InstallOffer()
    {
        if (_checking || _source == null || _offer == null) return;
        _checking = true;
        CheckLauncher.IsEnabled = false;
        try { await DownloadRelease(_source, _offer, true); }
        catch (OperationCanceledException) when (_updatesLifetime.IsCancellationRequested) { }
        finally { FinishCheck(); }
    }

    private void FinishCheck()
    {
        _checking = false;
        CheckLauncher.IsEnabled = true;
        CheckLauncher.Content = "Ver atualizações";
        RefreshAvailability();
    }


    private void StartUpdateChecks()
    {
        _updateTimer.Stop();
        _updateTimer.Tick -= CheckOnTimer;
        bool online = Program.Setting("LauncherFeed").Length > 0;
        bool installed = Velopack.Locators.VelopackLocator.Current.CurrentlyInstalledVersion != null;
        UpdateHint.Text = !installed ? "A versão de desenvolvimento permite apenas a verificação local."
            : online ? "Verifica ao abrir e a cada quatro horas. Durante a partida, instala na próxima abertura."
            : "Verifica pacotes na pasta Atualizacoes e aplica na próxima abertura.";
        _installed = installed;
        if (!installed) return;
        _updateTimer.Tick += CheckOnTimer;
        _updateTimer.Start();
        _ = CheckBuild(false, startup: true);
    }

    private void StopUpdateChecks()
    {
        _updateTimer.Stop();
        _updatesLifetime.Cancel();
    }

    private void CheckOnTimer(object? sender, EventArgs e) => _ = CheckBuild(false);
    private async void CheckLauncherNow(object sender, System.Windows.RoutedEventArgs e)
    {
#if LOCAL_BUILDS
        if (_localTimer.IsEnabled)
        {
            CheckLocalBuild(manual: true);
            UpdateHint.Text = _localOffer != null ? "Nova compilação disponível no sino de notificações." : "Nenhuma compilação nova.";
            return;
        }
#endif
        await CheckBuild(true);
    }

    private async Task CheckBuild(bool manual, bool startup = false)
    {
        if (_checking || _updatesLifetime.IsCancellationRequested) return;
        _checking = true;
        CheckLauncher.IsEnabled = false;
        CheckLauncher.Content = "Verificando…";
        RefreshAvailability();
        try
        {
            var feed = Program.Setting("LauncherFeed");
            if (feed.Length == 0 && !File.Exists(Path.Combine(UpdateFolder, "releases.win.json")))
            {
                RefreshAvailability();
                if (!manual) return;
                UpdateHint.Text = FindUpdate() is Version local
                    ? $"Versão {local.ToString(3)} disponível na pasta local."
                    : "Nenhuma versão nova na pasta local. Canal online ainda não configurado.";
                return;
            }
            UpdateManager manager;
            if (feed.Length == 0) manager = new UpdateManager(UpdateFolder);
            else
            {
                if (!Uri.TryCreate(feed, UriKind.Absolute, out var address) || address.Scheme != "https" ||
                    address.UserInfo.Length > 0 || !address.IsDefaultPort) throw new InvalidDataException();
                manager = address.Host == "github.com"
                    ? new UpdateManager(new GithubSource(feed, null, false))
                    : new UpdateManager(feed);
            }
            if (!manager.IsInstalled)
            {
                UpdateHint.Text = "A atualização automática requer a versão instalada do launcher.";

                return;
            }
            var ready = manager.UpdatePendingRestart;
            _pendingRestart = null;
            if (ready == null)
            {
                var release = await manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(12), _updatesLifetime.Token);
                if (_updatesLifetime.IsCancellationRequested) return;
                if (release == null)
                {
                    ClearOffer();
                    if (manual) UpdateHint.Text = "Você está usando a versão mais recente.";
                    return;
                }
                if (!_inGame && _destination == StartPage)
                {
                    ShowOffer(manager, release);
                    return;
                }
                await DownloadRelease(manager, release, false);
                return;
            }
            if (!_inGame && _destination == StartPage)
            {
                _pendingRestart = manager;
                if (startup && TransitionId() == null)
                {
                    try { await RestartForUpdate(manager, ready); }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        UpdateHint.Text = "Falha ao iniciar a instalação. Tente reiniciar novamente.";
                        if (_browser == null && !_closing) await StartBrowserAsync();
                    }
                    return;
                }
            }
            UpdateHint.Text = $"A versão {ready.Version} será aplicada na próxima abertura do launcher.";
            Notify("launcher", "Atualização pronta", UpdateHint.Text);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (startup) _directPending = false;
            if (!_updatesLifetime.IsCancellationRequested)
                UpdateHint.Text = "Não foi possível verificar a atualização. Confira a conexão e tente novamente.";
        }
        finally { FinishCheck(); }
    }

    private static Version? FindUpdate()
    {
        const string name = "LegendsIdleLauncher";
        var assembly = Path.Combine(UpdateFolder, name + ".dll");
        if (!File.Exists(assembly) || !File.Exists(Path.Combine(UpdateFolder, name + ".exe")))
            return null;

        try
        {
            var candidate = AssemblyName.GetAssemblyName(assembly);
            return candidate.Name == name && candidate.Version > typeof(MainWindow).Assembly.GetName().Version
                ? candidate.Version : null;
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void RefreshAvailability()
    {
        if (!_readyToPlay || _installing) return;
        bool offer = _offer != null && !WaitingForUpdate;
        ReadNotes.Visibility = offer && MenuList.SelectedIndex != 1 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        DownloadBar.Visibility = _progress == null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        RenderDownload();
        if (WaitingForUpdate && _progress == null)
        {
            Play.IsEnabled = false;
            Status.Text = "Verificando atualizações…";
            return;
        }
        if (_pendingRestart != null)
        {
            Play.Content = "REINICIAR";
            Play.ToolTip = "Reiniciar para concluir a atualização";
            Play.IsEnabled = true;
            Status.Text = "Atualização pronta para instalar";
            Indicator.Fill = (Brush)FindResource("Warning");
            AutomationProperties.SetName(Play, "Reiniciar");
            return;
        }
        if (_progress != null || _offer != null)
        {
            _updateAvailable = true;
            UpdateBadge.Visibility = System.Windows.Visibility.Visible;
            Indicator.Fill = (Brush)FindResource("Warning");
            Play.IsEnabled = _progress == null;
            Play.Content = _progress != null ? "BAIXANDO" : _downloadError == null ? "ATUALIZAR" : "TENTAR NOVAMENTE";
            if (_progress == null) Status.Text = _downloadError
                ?? $"Atualização obrigatória · v{_offer!.TargetFullRelease.Version}";
            Play.ToolTip = "Baixar a atualização e reiniciar o launcher";
            AutomationProperties.SetName(Play, Play.Content.ToString());
            return;
        }
        Play.IsEnabled = true;
#if LOCAL_BUILDS
        if (_localOffer != null)
        {
            _updateAvailable = true;
            UpdateBadge.Visibility = System.Windows.Visibility.Visible;
            Indicator.Fill = (Brush)FindResource("Warning");
            Status.Text = "Nova compilação local disponível";
            Play.Content = "ATUALIZAR";
            Play.ToolTip = "Reiniciar e atualizar a cópia local";
            AutomationProperties.SetName(Play, "Atualizar");
            return;
        }
#endif
        var version = _installed ? null : FindUpdate();
        _updateAvailable = version != null;
        if (version != null) Notify("launcher-local", "Atualização local", $"Versão {version.ToString(3)} disponível.");
        UpdateBadge.Visibility = _updateAvailable ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        Indicator.Fill = (Brush)FindResource(_updateAvailable ? "Warning" : "Ready");
        Status.Text = _updateAvailable ? $"Atualização disponível · v{version!.ToString(3)}" : "Pronto para jogar";
        Play.Content = _updateAvailable ? "Atualizar" : "JOGAR";
        AutomationProperties.SetName(Play, _updateAvailable ? "Atualizar" : "Jogar");
        Play.ToolTip = _updateAvailable ? "Abrir a pasta da nova versão para atualização manual" : null;
        if (!_directPending || _checking || _updateAvailable || WindowState == System.Windows.WindowState.Minimized) return;
        _directPending = false;
        Dispatcher.InvokeAsync(() =>
        {
            if (IsVisible && !_closing && !_installing && _readyToPlay && !_updateAvailable &&
                MenuList.SelectedIndex == 0 && _pendingRestart == null && _offer == null && !_checking)
                OnPlay(Play, new System.Windows.RoutedEventArgs());
        });
    }

    private void OpenUpdateFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{UpdateFolder}\"") { UseShellExecute = false });
            Status.Text = "Atualização manual · feche o launcher e use a nova versão da pasta aberta.";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Status.Text = "Não foi possível abrir a pasta de atualização.";
        }
    }
}
