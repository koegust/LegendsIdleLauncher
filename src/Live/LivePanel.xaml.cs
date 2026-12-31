using System.Windows;
using System.Windows.Controls;

namespace LegendsIdleLauncher;

public partial class LivePanel : UserControl
{
    internal event Action<string>? AccountRequested;
    internal event Action? Dismiss;

    public LivePanel() => InitializeComponent();

    private void OpenAccount(object sender, RoutedEventArgs e) =>
        AccountRequested?.Invoke(sender == TwitchAccount ? "Twitch" : "Kick");

    private void ClosePanel(object sender, RoutedEventArgs e) => Dismiss?.Invoke();

    internal void FocusAccount()
    {
        Sections.SelectedIndex = 0;
        TwitchAccount.Focus();
    }
}
