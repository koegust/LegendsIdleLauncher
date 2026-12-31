using System.Windows;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private void RepairAudio(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_browser?.CoreWebView2 is { } game)
            {
                game.IsMuted = false;
                MultiviewPanel.RestoreSession(game);
            }
            Multiview.RestoreAudio();
            RepairHint.Text = "Sessões ativas verificadas. Volumes em zero voltam a 30%. Confira também o som no jogo e nos players.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RepairHint.Text = "Confira o dispositivo de saída e o mixer do Windows.";
        }
    }
}
