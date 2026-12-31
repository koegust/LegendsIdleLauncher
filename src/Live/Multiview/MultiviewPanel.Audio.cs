using System.Windows.Controls;
using NAudio.CoreAudioApi.Interfaces;
using System.Runtime.InteropServices;
using System.Windows;
using NAudio.CoreAudioApi;

namespace LegendsIdleLauncher;

public partial class MultiviewPanel
{
    private sealed class GroupAudio(string platform, Slider slider,
        TextBlock level, TextBlock notice)
    {
        internal string Platform => platform;
        internal Slider Slider => slider;
        internal TextBlock Notice => notice;
        internal CancellationTokenSource? Pending;
        internal bool Chosen;
        internal bool Syncing;

        internal void Update(bool chosen = true)
        {
            Chosen = chosen;
            level.Text = $"{Slider.Value:0}%";
        }
    }

    private readonly GroupAudio _kickAudio;
    private readonly GroupAudio _twitchAudio;

    private GroupAudio CreateAudio(string platform, Slider slider,
        TextBlock level, TextBlock notice)
    {
        var group = new GroupAudio(platform, slider, level, notice);
        slider.ValueChanged += (_, _) =>
        {
            if (group.Syncing) return;
            group.Update();
            ScheduleVolume(group);
        };
        return group;
    }

    private async void ScheduleVolume(GroupAudio group)
    {
        group.Pending?.Cancel();
        using var change = new CancellationTokenSource();
        group.Pending = change;
        try
        {
            await Task.Delay(80, change.Token);
            var level = (float)(group.Slider.Value / 100);
            if (group.Chosen)
            {
                // Windows can reuse a WebView2 session's saved volume across profiles.
                // Keep zero local to these players and preserve per-channel mute.
                foreach (var tile in _tiles.Values.Where(t => t.Player.Channel.Platform == group.Platform))
                    tile.Player.SetGroupSilent(level == 0);
                if (level == 0) { group.Notice.Visibility = Visibility.Collapsed; return; }
            }
            for (int attempt = 0; attempt < 3; attempt++)
            {
                change.Token.ThrowIfCancellationRequested();
                var environment = _tiles.Values.FirstOrDefault(t => t.Player.Channel.Platform == group.Platform
                    && t.Player.Core != null)?.Player.Core?.Environment;
                if (environment == null) return;
                var ids = environment.GetProcessInfos().Select(p => (uint)p.ProcessId).ToHashSet();
                if (SessionVolume(ids, group.Chosen ? level : null) is float actual)
                {
                    if (!group.Chosen)
                    {
                        group.Syncing = true;
                        try { group.Slider.Value = Math.Round(actual * 100); group.Update(false); }
                        finally { group.Syncing = false; }
                    }
                    group.Notice.Visibility = Visibility.Collapsed;
                    return;
                }
                await Task.Delay(400, change.Token);
            }
            if (group.Chosen) ShowVolumeMessage(group, $"Aguardando áudio da {group.Platform}. Inicie o vídeo e ative o som no player.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException
            or NotImplementedException or UnauthorizedAccessException or ArgumentException)
        {
            ShowVolumeMessage(group, "Volume indisponível. Use o botão de som de cada live.");
        }
        finally { if (group.Pending == change) group.Pending = null; }
    }

    private static void ShowVolumeMessage(GroupAudio group, string message)
    {
        group.Notice.Text = message;
        group.Notice.Visibility = Visibility.Visible;
    }


    internal void RestoreAudio()
    {
        foreach (var group in new[] { _kickAudio, _twitchAudio })
        {
            var players = _tiles.Values.Select(t => t.Player).Where(p => p.Channel.Platform == group.Platform).ToList();
            group.Chosen = false;
            foreach (var player in players) player.SetGroupSilent(false);
            if (players.Select(p => p.Core).FirstOrDefault(core => core != null) is { } core)
            {
                RestoreSession(core);
                ScheduleVolume(group);
            }
        }
    }

    internal static float? RestoreSession(Microsoft.Web.WebView2.Core.CoreWebView2 core) =>
        SessionVolume(core.Environment.GetProcessInfos().Select(p => (uint)p.ProcessId).ToHashSet(), null, true);

    private static float? SessionVolume(HashSet<uint> ids, float? level, bool restore = false)
    {
        // Match only the WebView2 processes from the selected streaming profile.
        using var devices = new MMDeviceEnumerator();
        float? actual = null;
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (device)
            {
                var sessions = device.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    using var session = sessions[i];
                    if (session.State != AudioSessionState.AudioSessionStateActive || !ids.Contains(session.GetProcessID)) continue;
                    var audio = session.SimpleAudioVolume;
                    if (level.HasValue) audio.Volume = level.Value;
                    else if (restore && audio.Volume == 0) audio.Volume = .30f;
                    if ((restore || level.HasValue) && audio.Mute) audio.Mute = false;
                    actual = Math.Min(actual ?? 1f, audio.Mute ? 0f : audio.Volume);
                }
            }
        }
        return actual;
    }
}
