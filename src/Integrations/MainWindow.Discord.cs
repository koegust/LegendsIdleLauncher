using DiscordRPC;
using System.Windows;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private static readonly string DefaultAppId = Program.Setting("DiscordAppId");
    private DiscordRpcClient? _discord;
    private string? _connectedId;
    private DateTime? _sessionStart;

    private static bool ValidId(string id) => id.Length is >= 17 and <= 20 &&
        id.All(char.IsAsciiDigit) && ulong.TryParse(id, out var number) && number > 0;

    private void StopPresence()
    {
        var client = _discord;
        _discord = null;
        _connectedId = null;
        if (client == null) return;
        try { client.ClearPresence(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        client.Dispose();
    }

    private void UpdatePresence()
    {
        if (!_inGame) _sessionStart = null;
        else _sessionStart ??= DateTime.UtcNow;
        string id = DiscordId.Text.Trim();
        if (DiscordSwitch.IsChecked != true || !_inGame || !ValidId(id))
        {
            StopPresence();
            DiscordHint.Text = DiscordSwitch.IsChecked != true ? "" :
                !ValidId(id) ? "Informe o Application ID do Discord." : "Aguardando o início do jogo.";
            return;
        }
        if (_connectedId == id) return;
        StopPresence();
        try
        {
            var client = new DiscordRpcClient(id);
            _discord = client;
            _connectedId = id;
            DiscordHint.Text = "Aguardando o Discord no computador.";
            void StatusChanged(string message) => Dispatcher.InvokeAsync(() =>
            {
                if (_discord == client) DiscordHint.Text = message;
            });
            client.OnReady += (_, _) => StatusChanged("Conectado ao Discord.");
            client.OnConnectionFailed += (_, _) => StatusChanged("Aguardando o Discord no computador.");
            client.OnError += (_, _) => StatusChanged("O Discord não aceitou a presença. Confira o ID.");
            client.Initialize();
            client.SetPresence(new RichPresence
            {
                Details = "Jogando Legends Idle",
                Timestamps = new Timestamps { Start = _sessionStart ?? DateTime.UtcNow }
            });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            StopPresence();
            DiscordHint.Text = "Não foi possível conectar ao Discord.";
        }
    }
}
