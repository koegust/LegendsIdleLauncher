using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

internal sealed class Setup
{
    const string Product = "Legends Idle Launcher";
    const string Id = "LegendsIdleLauncherApp";
    const string Profile = "LegendsIdleLauncher";
    const string Executable = "LegendsIdleLauncher.exe";
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Id;
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    readonly Window window;
    readonly string existing;
    int page;
    string installed;
    bool busy;

    [STAThread]
    static void Main()
    {
        bool first;
        using (var gate = new Mutex(true, @"Local\LegendsIdleLauncher.Install", out first))
        {
            if (!first) { MessageBox.Show("O instalador já está aberto.", Product); return; }
            try { new Setup(FindInstalled()).window.ShowDialog(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, Product, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    static Stream Resource(string key) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(key); }
    T Get<T>(string name) where T : class { return (T)window.FindName(name); }
    void Text(string name, string value) { Get<TextBlock>(name).Text = value; }
    void Show(string name, bool show) { Get<UIElement>(name).Visibility = show ? Visibility.Visible : Visibility.Collapsed; }
    bool Checked(string name) { return Get<CheckBox>(name).IsChecked == true; }
    TextBox Destination { get { return Get<TextBox>("PathBox"); } }
    static string App(string dir) { return Path.Combine(dir, "current", Executable); }
    static string FindInstalled()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(Uninstall))
        {
            var dir = key == null ? null : key.GetValue("InstallLocation") as string;
            if (!String.IsNullOrEmpty(dir) && File.Exists(App(dir)) && File.Exists(Path.Combine(dir, "Update.exe"))) return dir;
        }
        return null;
    }

    internal Setup(string location)
    {
        existing = location;
        using (var layout = Resource("Layout")) window = (Window)XamlReader.Load(layout);
        foreach (var name in new[] { "Logo", "Landscape" })
        using (var stream = Resource(name))
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = name == "Logo" ? 420 : 1650;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            Get<Image>(name).Source = bitmap;
        }
        Text("Version", "Windows x64    •    v" + Build.Version);
        window.Closing += (s,e) => e.Cancel = busy;
        Get<Border>("Drag").MouseLeftButtonDown += (s,e) => window.DragMove();
        Get<Button>("Close").Click += (s,e) => window.Close();
        Get<Button>("Cancel").Click += (s,e) => window.Close();
        Get<Button>("Back").Click += (s,e) => Page(0);
        Get<Button>("Next").Click += async (s,e) => await Next();
        Get<Button>("Browse").Click += (s,e) => Browse();
        Destination.TextChanged += (s,e) => UpdateSpace();
        Destination.LostFocus += (s,e) => Destination.ScrollToEnd();
        Destination.Text = Path.Combine(Local, Id);
        Page(0);
    }

    void Page(int next)
    {
        page = next;
        busy = page == 2;
        Text("Message", "");
        Text("Step", "INSTALAÇÃO     /     0" + (page+1) + "  DE  04");
        Text("Title", new[] {"Boas-vindas, invocador", "Onde deseja instalar?", "Instalando o launcher", "Tudo pronto para jogar"}[page]);
        string[] panels = {"Intro", "Options", "Progress", "Done"};
        for (int i=0; i<panels.Length; i++) Show(panels[i], i == page);
        Text("Description", "Jogue Legends Idle, consulte a Wiki e acompanhe suas lives favoritas na mesma janela.");
        Text("Details", "Escolha uma pasta e os atalhos que deseja criar. O instalador verifica o Microsoft Edge WebView2 e inclui o .NET.");
        Get<Button>("Next").Content = new[] {"Avançar", "Instalar", "", "Finalizar"}[page];
        Show("Next", !busy);
        Show("Close", !busy);
        Show("Back", page == 1);
        Show("Cancel", page < 2);
        if (existing != null && page == 0)
        {
            Text("Step", "INSTALAÇÃO ENCONTRADA");
            Text("Title", "O launcher já está instalado");
            Text("Description", existing);
            Text("Details", "Abra o launcher para receber atualizações. Para mudar de pasta, desinstale a cópia atual pelo Windows e execute este instalador novamente.");
            Get<Button>("Next").Content = "Abrir launcher";
        }
    }

    void Browse()
    {
        using (var dialog = new Forms.FolderBrowserDialog())
        {
            dialog.Description = "Escolha uma pasta. O instalador criará uma subpasta para o launcher.";
            dialog.SelectedPath = Directory.Exists(Destination.Text) ? Destination.Text : Local;
            if (dialog.ShowDialog(new Owner(window)) != Forms.DialogResult.OK) return;
            string path = dialog.SelectedPath;
            Destination.Text = String.Equals(Path.GetFileName(path), Id, StringComparison.OrdinalIgnoreCase)
                ? path : Path.Combine(path, Id);
        }
    }

    sealed class Owner : Forms.IWin32Window
    {
        public IntPtr Handle { get; private set; }
        public Owner(Window w) { Handle = new System.Windows.Interop.WindowInteropHelper(w).Handle; }
    }

    static string Size(long n) { if (n >= 1073741824L) return (n / 1073741824d).ToString("N1") + " GB"; return Math.Ceiling(n / 1048576d).ToString("N0") + " MB"; }
    static long Required(string root)
    {
        return Build.Space + (String.Equals(root, Path.GetPathRoot(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ? Build.TempSpace : 0);
    }

    void UpdateSpace()
    {
        Text("Message", "");
        try
        {
            var root = Path.GetPathRoot(Destination.Text);
            var drive = new DriveInfo(root);
            if (drive.DriveType != DriveType.Fixed) throw new IOException();
            Text("Space", Size(Required(root)) + " necessários    •    " + Size(drive.AvailableFreeSpace) + " livres em " + root);
        }
        catch (Exception) { Text("Space", "Escolha uma pasta em um disco local."); }
    }

    internal static string Validate(string input)
    {
        string raw = input.Trim().TrimEnd('\\');
        if (raw.Length < 4 || raw.IndexOf(':', 2) >= 0 || raw[1] != ':' || raw[2] != '\\' || raw.IndexOfAny(new[]{'"','/','*','?'}) >= 0 ||
            raw.Split('\\').Any(x => x.EndsWith(".") || x.EndsWith(" ")))
            throw new IOException(@"Use um caminho completo, como D:\Jogos\LegendsIdleLauncherApp.");
        string path = Path.GetFullPath(raw);
        string root = Path.GetPathRoot(path);
        if (path.Length > 150 || path.Length <= root.Length)
            throw new IOException("Escolha uma subpasta com um caminho de até 150 caracteres.");
        string profile = Path.Combine(Local, Profile);
        if ((path + "\\").StartsWith(profile + "\\", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Esta pasta é reservada para os dados do jogador.");
        var drive = new DriveInfo(root);
        if (drive.DriveType != DriveType.Fixed || drive.AvailableFreeSpace < Required(root) ||
            new DriveInfo(Path.GetPathRoot(Path.GetTempPath())).AvailableFreeSpace < Build.TempSpace)
            throw new IOException("Verifique o espaço livre no disco local e na unidade de arquivos temporários.");
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Escolha uma pasta local sem links ou redirecionamentos.");
        if (File.Exists(path) || (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any()))
            throw new IOException("Essa pasta já contém arquivos. Escolha uma pasta vazia ou uma nova subpasta.");
        return path;
    }

    async Task Next()
    {
        if (busy) return;
        try
        {
            if (existing != null || page == 3)
            {
                if (existing != null || Checked("Launch"))
                {
                    string exe = App(existing ?? installed);
                    Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false });
                }
                window.Close();
                return;
            }
            if (page == 0) { Page(1); return; }
            string target = Validate(Destination.Text);
            Page(2);
            Text("Stage", "Preparando os arquivos…");
            var bar = Get<ProgressBar>("Bar");
            bar.Value = 0;
            bar.IsIndeterminate = false;
            var progress = new Progress<int>(value => { if (busy && !bar.IsIndeterminate) bar.Value = value; });
            await Install(target, progress);
            installed = target;
            bar.IsIndeterminate = false;
            bar.Value = 100;
            Text("Stage", "Configurando atalhos…");
            string warning = Preferences(target);
            await Task.Delay(350);
            Page(3);
            Text("Result", "Legends Idle Launcher foi instalado em\n" + target);
            Text("Message", warning);
        }
        catch (Exception ex)
        {
            if (busy) Page(1);
            Text("Message", ex.Message);
        }
    }

    async Task Install(string target, IProgress<int> progress)
    {
        string temp = Path.Combine(Path.GetTempPath(), "LegendsIdle-" + Guid.NewGuid().ToString("N") + ".exe");
        bool created = false;
        try
        {
            using (var input = Resource("Engine"))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                created = true;
                await Task.Run(() => {
                    var buffer = new byte[524288];
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, count);
                        progress.Report((int)(input.Position * 100L / input.Length));
                    }
                });
            }
            if (FindInstalled() != null) throw new IOException("Foi detectada outra instalação. Feche o assistente e abra o launcher.");
            Validate(target);
            Text("Stage", "Verificando o WebView2 e instalando o launcher…");
            Get<ProgressBar>("Bar").IsIndeterminate = true;
            var start = new ProcessStartInfo(temp, "--silent --installto \"" + target + "\"") { UseShellExecute = false };
            int code = await Task.Run(() => {
                using (var process = Process.Start(start)) { process.WaitForExit(); return process.ExitCode; }
            });
            if (code != 0 || !File.Exists(App(target)) || !File.Exists(Path.Combine(target, "Update.exe")))
                throw new IOException("Instalação incompleta. Confira a internet e a permissão da pasta. Código " + code + ".");
        }
        finally
        {
            if (created) try { File.Delete(temp); } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
    }

    string Preferences(string target)
    {
        string warning = "";
        string exe = App(target);
        foreach (var option in new[] { "Desktop", "Menu", "Startup" })
        {
            if (!Checked(option)) continue;
            try
            {
                if (option == "Startup")
                {
                    using (var key = Registry.CurrentUser.CreateSubKey(Run))
                        key.SetValue(Profile, "\"" + exe + "\"");
                    continue;
                }
                var folder = option == "Desktop" ? Environment.SpecialFolder.DesktopDirectory : Environment.SpecialFolder.Programs;
                string location = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);
                if (String.IsNullOrEmpty(location)) throw new IOException();
                string file = Path.Combine(location, Product + ".lnk");
                if (File.Exists(file)) throw new IOException();
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic link = shell.CreateShortcut(file);
                link.TargetPath = exe;
                link.WorkingDirectory = Path.GetDirectoryName(exe);
                link.IconLocation = exe + ",0";
                link.Save();
            }
            catch (Exception)
            {
                warning += option == "Startup" ? "Não foi possível configurar a inicialização. " :
                    option == "Desktop" ? "Confira o atalho da área de trabalho. " : "Confira o atalho no menu Iniciar. ";
            }
        }
        return warning;
    }
}
