using System.IO;
using System.Text.Json;
using System.Windows;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private sealed record SavedTab(string Address, bool Pinned);
    private sealed record WorkspaceSnapshot(bool Closed, SavedTab[] Tabs, string[] Streams);
    private static string SessionFile => Path.Combine(Path.GetDirectoryName(SettingsFile)!, "sessao.json");
    private bool _endingSession, _sessionStarted, _restoring;

    // Persist public entry points only. Never store the current navigation, login redirects or vote parameters.
    private static string? SessionAddress(Uri address)
    {
        if (!IsSiteLink(address) || address.AbsolutePath.Split('/').Any(part =>
            part.ToLowerInvariant() is "login" or "signin" or "callback" or "logout" or "authorize" or "auth" or "reset"))
            return null;
        if (TopIdle(address)) return "https://topidle.com/jogo/legendsidle-9b5903";
        // Preserve public article and repository paths on known hosts. For other hosts remember only the origin.
        if ((address.IdnHost == "wiki.legendsidle.lol" || address.IdnHost == "github.com") &&
            System.Text.RegularExpressions.Regex.IsMatch(address.AbsolutePath, @"^/[a-zA-Z0-9._/-]{1,200}$") &&
            !address.AbsolutePath.Contains("token", StringComparison.OrdinalIgnoreCase))
            return address.GetLeftPart(UriPartial.Path);
        return address.GetLeftPart(UriPartial.Authority) + "/";
    }

    private void SaveSession(bool closed = false)
    {
        if (!_sessionStarted || _endingSession || _restoring) return;
        try
        {
            bool all = !closed || RestoreOnStart.IsChecked == true;
            var tabs = _sites.Where(s => all || s.Pinned)
                .Select(s => (Address: SessionAddress(s.Address), s.Pinned))
                .Where(s => s.Address != null)
                .Select(s => new SavedTab(s.Address!, s.Pinned))
                .DistinctBy(t => t.Address).ToArray();
            var streams = all ? Multiview.Channels.Select(c => c.Address.AbsoluteUri).ToArray() : [];
            if (tabs.Length == 0 && streams.Length == 0)
            {
                if (File.Exists(SessionFile)) File.Delete(SessionFile);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(SessionFile)!);
            var data = new WorkspaceSnapshot(closed, tabs, streams);
            File.WriteAllText(SessionFile + ".tmp", JsonSerializer.Serialize(data));
            File.Move(SessionFile + ".tmp", SessionFile, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RecordProblem("Não foi possível gravar a sessão");
        }
    }

    private static WorkspaceSnapshot? ReadSession()
    {
        if (!File.Exists(SessionFile) || new FileInfo(SessionFile).Length > 262144) return null;
        var saved = JsonSerializer.Deserialize<WorkspaceSnapshot>(File.ReadAllText(SessionFile));
        if (saved?.Tabs == null || saved.Streams == null) return null;
        var tabs = saved.Tabs.Where(t => t != null && Uri.TryCreate(t.Address, UriKind.Absolute, out var address)
            && SessionAddress(address) == t.Address).DistinctBy(t => t.Address).Take(40).ToArray();
        var streams = saved.Streams.Where(s => s != null && LiveChannel.FromGameLink(s)?.Address.AbsoluteUri == s)
            .Distinct().Take(40).ToArray();
        return new(saved.Closed, tabs, streams);
    }

    private void OfferSession()
    {
        if (_sessionStarted || _endingSession || !_inGame || _closing || _discordAuthorization ||
            _settingsInGame || !IsVisible || WindowState == WindowState.Minimized) return;
        _sessionStarted = _restoring = true;
        try
        {
            var saved = ReadSession();
            if (saved == null) return;
            int optional = saved.Tabs.Count(t => !t.Pinned);
            bool offer = !saved.Closed || RestoreOnStart.IsChecked == true;
            bool restore = offer && optional + saved.Streams.Length > 0 && LauncherDialog.Restore(this,
                saved.Closed ? "Retomar sessão?" : "Sessão interrompida",
                $"Abas de sites  ·  {optional}\nTransmissões no Multiview  ·  {saved.Streams.Length}\n\n" +
                "As abas fixadas abrem sempre. Alguns sites voltam à página inicial. Inicie os vídeos pelo player.");
            foreach (var item in saved.Tabs.Where(item => item.Pinned || restore))
                OpenSite(new Uri(item.Address), item.Pinned, activate: false);
            if (restore)
                foreach (string link in saved.Streams)
                    if (LiveChannel.FromGameLink(link) is { } channel) Multiview.AddChannel(channel);
            if (_sites.Count > 0 || Multiview.HasChannels) SwitchWorkspace(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            RecordProblem("Falha ao recuperar a sessão");
        }
        finally
        {
            _restoring = false;
            SaveSession();
        }
    }
}
