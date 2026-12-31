using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private static string GuideFile => Path.Combine(Path.GetDirectoryName(SettingsFile)!, "guia-v2.ok");
    private readonly DispatcherTimer _tourTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private int _tourStep = -1;
    private bool _tourDone;
    private Point? _tourPosition;

    private void OfferGuide()
    {
        if (!_inGame || _closing || _tourDone || _tourStep >= 0 || !IsActive || File.Exists(GuideFile)) return;
        StartTour(0);
    }

    private void ReplayGuide(object sender, RoutedEventArgs e)
    {
        if (!_inGame)
        {
            _tourDone = false;
            StartTour(0);
            ReplayButton.Content = "Guia agendado para o jogo";
            return;
        }
        SetGameSettings(false);
        StartTour(1);
    }

    private void StartTour(int step)
    {
        _tourTimer.Tick -= PositionTour;
        _tourTimer.Tick += PositionTour;
        _tourTimer.Start();
        SetTourStep(step);
    }

    private void SetTourStep(int step)
    {
        (FrameworkElement Target, string Title, string Text)[] steps =
        [
            (ToolsButton, "Conheça o launcher", "Depois de entrar na sua conta, clique em Começar. Você pode testar cada função no seu ritmo."),
            (ToolsButton, "Ferramentas e Wiki", "Abra Ferramentas e escolha Wiki. Ela abre em uma aba. Clique em Jogo para voltar e continuar o guia."),
            (LivesButton, "Central de lives", "Abra Lives para conferir suas contas. Feche o painel para continuar. No jogo, escolha um parceiro e clique em Twitch ou Kick para abrir o Multiview."),
            (ZoomCenter, "Zoom do jogo", "Teste os botões − e +. Clique na porcentagem para voltar a 100%."),
            (Bell, "Notificações", "Clique no sino para consultar avisos de atualização do launcher e das extensões. Feche os avisos para continuar."),
            (MetricsButton, "Desempenho", "Clique no indicador para conferir as métricas disponíveis. Feche o painel para seguir."),
            (Expand, "Tela cheia", "Teste F11 para entrar e sair da tela cheia. A seta recolhe a barra. Mova o mouse até o topo para revelá-la."),
            (GameOptions, "Configurações", $"Abra a engrenagem ou use {_optionsKey} para ajustar o launcher. Em Suporte, você pode rever este guia.")
        ];
        if (step >= steps.Length) { FinishTour(this, new RoutedEventArgs()); return; }
        _tourStep = step;
        var item = steps[step];
        Tour.IsOpen = false;
        Tour.PlacementTarget = item.Target;
        TourCount.Text = step == 0 ? "PRIMEIROS PASSOS" : $"GUIA   •   {step} DE {steps.Length - 1}";
        TourTitle.Text = item.Title;
        TourText.Text = item.Text;
        TourNext.Content = step == 0 ? "Começar" : step == steps.Length - 1 ? "Concluir" : "Próximo";
        TourPrevious.Visibility = step > 1 ? Visibility.Visible : Visibility.Collapsed;
        PositionTour(null, EventArgs.Empty);
    }

    private void PositionTour(object? sender, EventArgs e)
    {
        if (_closing) { _tourTimer.Stop(); Tour.IsOpen = false; return; }
        if (!_inGame || !IsActive || WindowState == WindowState.Minimized || _settingsInGame ||
            _activeSite != null || Multiview.IsVisible || Tools.IsVisible || Lives.IsVisible ||
            Account.IsVisible || Inbox.IsOpen || MetricsPopup.IsOpen || _discordAuthorization ||
            Tour.PlacementTarget is not FrameworkElement { IsVisible: true, ActualWidth: > 0 } target)
        {
            Tour.IsOpen = false;
            return;
        }
        var position = target.PointToScreen(new Point(0, target.ActualHeight));
        if (Tour.IsOpen && _tourPosition == position) return;
        _tourPosition = position;
        Tour.IsOpen = false;
        Tour.HorizontalOffset = Math.Max(-260, Math.Min(0, ActualWidth - target.TranslatePoint(new Point(), this).X - 306));
        Tour.IsOpen = true;
    }

    private void NextTour(object sender, RoutedEventArgs e) => SetTourStep(_tourStep + 1);
    private void BackTour(object sender, RoutedEventArgs e) => SetTourStep(Math.Max(1, _tourStep - 1));

    private void FinishTour(object sender, RoutedEventArgs e)
    {
        Tour.IsOpen = false;
        _tourTimer.Stop();
        _tourStep = -1;
        _tourDone = true;
        ReplayButton.Content = "Rever guia";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(GuideFile)!);
            File.WriteAllText(GuideFile, "1");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { RecordProblem("Falha ao salvar o estado do guia"); }
    }
}
