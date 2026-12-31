using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LegendsIdleLauncher;

public partial class MainWindow
{
    private readonly Dictionary<Button,string> _bindings = [];
    private readonly Dictionary<Button,string> _defaults = [];

    private void LoadKeys(Dictionary<string,string>? stored)
    {
        _bindings.Clear();
        _defaults.Clear();
        _defaults[OptionsKey] = "F10";
        _defaults[ToolsKey] = "Ctrl+T";
        _defaults[LiveKey] = "Ctrl+L";
        _defaults[WikiKey] = "Ctrl+W";
        _defaults[MultiKey] = "Ctrl+M";
        _defaults[CycleKey] = "Ctrl+Tab";
        foreach (var (button, fallback) in _defaults)
        {
            var key = button == OptionsKey ? _optionsKey
                : stored?.GetValueOrDefault(button.Name) ?? fallback;
            if (_bindings.ContainsValue(key) || key is "F5" or "F11" or "Escape")
                key = _defaults.Values.First(k => !_bindings.ContainsValue(k));
            BindShortcut(button, key);
        }
    }

    private void BindShortcut(Button button, string value)
    {
        if (_bindings.Any(x => x.Key != button && x.Value == value))
        {
            if (_capturing != null) _capturing.Content = "Já usado";
            else LauncherDialog.ShowPrompt(this, "Atalho em uso", $"Libere {value} antes de restaurar esse comando.");
            return;
        }
        _bindings[button] = value;
        button.Content = value;
        if (button == OptionsKey) _optionsKey = value;
        EndCapture();
    }

    private void ResetKey(object sender, RoutedEventArgs e)
    {
        EndCapture();
        if (FindName((string)((Button)sender).Tag) is Button target)
            BindShortcut(target, _defaults[target]);
    }

    private static string? Shortcut(Key key)
    {
        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.None && key is >= Key.F1 and <= Key.F12 && key is not (Key.F5 or Key.F11))
            return key.ToString();
        if (modifiers == ModifierKeys.Control && key == Key.Tab) return "Ctrl+Tab";
        if (key is < Key.A or > Key.Z) return null;
        return modifiers switch
        {
            ModifierKeys.Control => "Ctrl+" + key,
            ModifierKeys.Control | ModifierKeys.Shift => "Ctrl+Shift+" + key,
            _ => null
        };
    }

    private void AssignKey(object sender, KeyEventArgs e)
    {
        if (_capturing == null) return;
        e.Handled = true;
        if (e.Key == Key.Escape) EndCapture();
        else if (e.Key is Key.F5 or Key.F11) _capturing.Content = "Reservado";
        else if (Shortcut(e.Key) is string value) BindShortcut(_capturing, value);
    }

    private bool RunWorkspaceKey(string? key, KeyEventArgs e)
    {
        if (key == null || !_inGame || _settingsInGame) return false;
        var action = _bindings.FirstOrDefault(x => x.Value == key).Key;
        if (action == null || action == OptionsKey) return false;
        if (e.IsRepeat) return true;
        if (action == CycleKey)
        {
            if (_activeSite == null && !Multiview.IsVisible && Multiview.HasChannels) SwitchWorkspace(true);
            else
            {
                int next = _activeSite == null ? 0 : _sites.IndexOf(_activeSite) + 1;
                SwitchWorkspace(false, _sites.ElementAtOrDefault(next));
            }
        }
        else if (action == MultiKey)
        {
            if (Multiview.HasChannels) SwitchWorkspace(!Multiview.IsVisible);
            else ToggleLives(this, e);
        }
        else
        {
            if (_activeSite != null || Multiview.IsVisible) SwitchWorkspace(false);
            if (action == WikiKey) OpenWiki();
            if (action == ToolsKey) ToggleTools(this, e);
            if (action == LiveKey) ToggleLives(this, e);
        }
        return true;
    }
}
