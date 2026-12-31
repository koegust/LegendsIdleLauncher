using System.Reflection;
using Velopack;

namespace LegendsIdleLauncher;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
#if LOCAL_BUILDS
        try { if (LocalBuild.Bootstrap()) return; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Windows.MessageBox.Show("Falha ao abrir a compilação local. " + ex.Message, "Legends Idle");
            return;
        }
#endif
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    internal static string Setting(string name) =>
        typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == name)?.Value?.Trim() ?? "";
}
