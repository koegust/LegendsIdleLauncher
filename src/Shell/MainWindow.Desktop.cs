using System.IO;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Color = System.Drawing.Color;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private bool _exitFromTray;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "LegendsIdleLauncher";
    private Forms.NotifyIcon? _tray;
    private WindowState _restoreState;

    private void DesktopStateChanged()
    {
        UpdateFrame();
        if (WindowState != WindowState.Minimized)
            _restoreState = WindowState;
        else if (ToTray.IsChecked == true)
            HideToTray();
        ApplyMemoryMode();
    }

    private void HideToTray()
    {
        if (_tray == null)
        {
            var menu = new Forms.ContextMenuStrip
            {
                ShowImageMargin = false,
                Renderer = new TrayRenderer(),
                ForeColor = Color.FromArgb(255, 242, 217),
                Padding = new Forms.Padding(5)
            };
            menu.MinimumSize = new System.Drawing.Size(menu.LogicalToDeviceUnits(172), 0);
            menu.Items.Add("Restaurar", null, (_, _) => RestoreLauncher());
            menu.Items.Add("Sair", null, (_, _) => { RestoreLauncher(); _exitFromTray = true; try { Close(); } finally { _exitFromTray = false; } });
            foreach (Forms.ToolStripItem item in menu.Items)
            {
                item.AutoSize = false;
                item.Size = new System.Drawing.Size(menu.LogicalToDeviceUnits(162), menu.LogicalToDeviceUnits(38));
            }
            _tray = new Forms.NotifyIcon
            {
                Text = "Legends Idle · Launcher não oficial",
                Icon = System.Drawing.Icon.ExtractIcon(Environment.ProcessPath!, 0, Forms.SystemInformation.SmallIconSize.Width)
                    ?? (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone(),
                ContextMenuStrip = menu
            };
            _tray.DoubleClick += (_, _) => RestoreLauncher();
        }
        _tray.Visible = true;
        Hide();
    }

    private sealed class TrayRenderer : Forms.ToolStripProfessionalRenderer
    {
        public TrayRenderer() : base(new TrayColors()) => RoundedEdges = false;

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            var g = e.Graphics;
            var state = g.Save();
            var scale = g.DpiX / 96f;
            var gold = Color.FromArgb(231, 194, 130);
            g.TranslateTransform(12 * scale, (e.Item.Height - 16 * scale) / 2);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new System.Drawing.Pen(gold, 1.5f);
            if (e.Item == e.ToolStrip?.Items[0])
            {
                g.DrawRectangle(pen, 1, 2, 14, 12);
                g.DrawLine(pen, 1, 5, 15, 5);
            }
            else
            {
                g.DrawArc(pen, 1, 2, 14, 13, -55, 290);
                g.DrawLine(pen, 8, 0, 8, 8);
            }
            g.Restore(state);
            using var font = new System.Drawing.Font("Segoe UI", 10);
            Forms.TextRenderer.DrawText(g, e.Text, font,
                new System.Drawing.Rectangle((int)(40 * scale), 0, e.Item.Width - (int)(44 * scale), e.Item.Height),
                e.Item.Selected ? gold : Color.FromArgb(226, 235, 243),
                Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.Left | Forms.TextFormatFlags.SingleLine);
        }
    }

    private sealed class TrayColors : Forms.ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.FromArgb(11, 20, 33);
        public override Color MenuBorder => Color.FromArgb(121, 99, 67);
        public override Color MenuItemBorder => Color.FromArgb(231, 194, 130);
        public override Color MenuItemSelected => Color.FromArgb(27, 43, 59);
    }

    internal void RestoreLauncher()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = _restoreState;
        if (_tray != null) _tray.Visible = false;
        Activate();
        if (_directPending) RefreshAvailability();
        ApplyMemoryMode();
    }

    private void DisposeDesktop()
    {
        if (_tray == null) return;
        _tray.Visible = false;
        _tray.ContextMenuStrip?.Dispose();
        _tray.Icon?.Dispose();
        _tray.Dispose();
    }

    private static bool IsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(StartupName) is string;
    }

    private void ChangeStartup(object sender, RoutedEventArgs e)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (StartWindows.IsChecked == true)
            {
                if (!string.Equals(Path.GetFileName(Environment.ProcessPath), "LegendsIdleLauncher.exe",
                    StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Abra LegendsIdleLauncher.exe para ativar esta opção.");
                var executable = Environment.ProcessPath;
#if LOCAL_BUILDS
                if (LocalBuild.IsSession) executable = LocalBuild.StartupPath;
#endif
                key.SetValue(StartupName, $"\"{executable}\"" + (StartHidden.IsChecked == true ? " --tray" : ""));
            }
            else key.DeleteValue(StartupName, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (sender == StartHidden) StartHidden.IsChecked = StartHidden.IsChecked != true;
            else StartWindows.IsChecked = StartWindows.IsChecked != true;
            LauncherDialog.ShowPrompt(this, "Inicialização com o Windows", ex.Message);
        }
    }
}
