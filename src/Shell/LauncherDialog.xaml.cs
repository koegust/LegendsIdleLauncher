using System.Windows;

namespace LegendsIdleLauncher;

public partial class LauncherDialog : Window
{
    private LauncherDialog(Window owner, string title, string message, string? action)
    {
        InitializeComponent();
        Owner = owner;
        Title = title;
        Message.Text = message;
        Accept.Content = action ?? "OK";
        Loaded += (_, _) => (action == null ? Accept : Cancel).Focus();
        if (action == null)
        {
            Cancel.Visibility = Visibility.Collapsed;
            Accept.IsDefault = true;
            System.Windows.Input.FocusManager.SetFocusedElement(this, Accept);
        }
    }

    public static bool ShowPrompt(Window owner, string title, string message, string? action = null) =>
        new LauncherDialog(owner, title, message, action).ShowDialog() == true;

    internal static bool Restore(Window owner, string title, string message)
    {
        var dialog = new LauncherDialog(owner, title, message, "Restaurar");
        dialog.Cancel.Content = "Descartar";
        return dialog.ShowDialog() == true;
    }

    private void Approve(object sender, RoutedEventArgs e) => DialogResult = true;
}
