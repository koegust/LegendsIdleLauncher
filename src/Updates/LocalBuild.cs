#if LOCAL_BUILDS
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace LegendsIdleLauncher;

// The Debug build directory remains writable, even while a game is running.
internal static class LocalBuild
{
    private const string Exe = "LegendsIdleLauncher.exe";
    private const string IndexFile = "build.list";
    private static readonly DirectoryInfo Here = new(AppContext.BaseDirectory);
    internal static readonly bool IsSession = Here.Parent?.Name == "Local" && ValidId(Here.Name);
    private static readonly string Root = IsSession ? Here.Parent!.Parent!.FullName : Here.FullName;
    private static readonly string Store = Path.Combine(Root, "Local");
    private static readonly string State = Path.Combine(Store, "active.txt");
    private static bool _rollback;
    internal static string? Skipped { get; private set; }
    internal static string StartupPath => Path.Combine(Root, Exe);
    internal static string Current => Here.Name;

    private static bool ValidId(string id) => id.Length == 64 && id.All(char.IsAsciiHexDigitUpper);
    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    internal static string Latest() => Digest(File.ReadAllBytes(Path.Combine(Root, IndexFile)));

    private static string[] Active() => File.Exists(State)
        ? File.ReadAllLines(State).Where(ValidId).Take(2).ToArray() : [];

    private static string Executable(string id) => Path.Combine(Store, id, Exe);

    // The new process loads before we close the old window. Only then may it acquire the app mutex.
    internal static bool Bootstrap()
    {
        string[] args = Environment.GetCommandLineArgs()[1..];
        if (IsSession)
        {
            _rollback = args.Contains("--rollback");
            if (args is ["--local-replace", var pid, var signal] && int.TryParse(pid, out int parent))
            {
                using var previous = Process.GetProcessById(parent);
                using var ready = EventWaitHandle.OpenExisting(signal);
                ready.Set();
                return !previous.WaitForExit(30000);
            }
            return false;
        }
        if (!File.Exists(Path.Combine(Root, IndexFile))) return false;
        string[] active = Active();
        bool revert = args.Contains("--rollback");
        var id = active.ElementAtOrDefault(revert ? 1 : 0);
        if (id == null || !File.Exists(Executable(id)))
        {
            if (revert) throw new IOException("Não há compilação anterior disponível.");
            id = Latest();
            Prepare(id);
        }
        var start = new ProcessStartInfo(Executable(id)) { UseShellExecute = false };
        if (revert) start.ArgumentList.Add("--rollback");
        if (args.Contains("--tray")) start.ArgumentList.Add("--tray");
        using var child = Process.Start(start) ?? throw new IOException("Falha ao iniciar a cópia local.");
        return true;
    }

    private static void Prepare(string id)
    {
        byte[] manifest = File.ReadAllBytes(Path.Combine(Root, IndexFile));
        if (Digest(manifest) != id) throw new IOException("A compilação mudou. Tente novamente.");
        Directory.CreateDirectory(Store);
        using var gate = File.Open(Path.Combine(Store, "prepare.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        string staging = Path.Combine(Store, id);
        string marker = Path.Combine(staging, IndexFile);
        bool reuse = File.Exists(marker);
        if (reuse && Digest(File.ReadAllBytes(marker)) != id) throw new InvalidDataException();
        if (Directory.Exists(staging) && File.GetAttributes(staging).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException();
        bool created = !Directory.Exists(staging);
        try
        {
            using var reader = new StreamReader(new MemoryStream(manifest));
            while (reader.ReadLine() is string line)
            {
                if (line.Length < 66 || line[64] != '|') throw new InvalidDataException();
                string relative = line[65..];
                if (Path.IsPathRooted(relative) || relative.Contains(':') || relative.Split('/','\\').Contains(".."))
                    throw new InvalidDataException();
                string file = Path.Combine(staging, relative);
                if (!reuse)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    if (created || !File.Exists(file)) File.Copy(Path.Combine(Root, relative), file);
                }
                using var input = File.OpenRead(file);
                if (Convert.ToHexString(SHA256.HashData(input)) != line[..64])
                    throw new IOException("Arquivo incompleto. Compile novamente.");
            }
            foreach (string required in new[] { Exe, "LegendsIdleLauncher.dll", "teste.html" })
                if (!File.Exists(Path.Combine(staging, required))) throw new InvalidDataException();
            if (reuse) return;
            // Publish only the validated index. Windows can lock directories containing new executables.
            File.WriteAllBytes(marker + ".tmp", manifest);
            File.Move(marker + ".tmp", marker);
        }
        finally
        {
            if (created && !File.Exists(marker) && Directory.Exists(staging))
                RetryFileOperation(() => Directory.Delete(staging, true));
        }
    }

    // A short-lived file handle may prevent cleanup on Windows.
    private static void RetryFileOperation(Action operation)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { operation(); return; }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100 * (attempt + 1));
            }
        }
    }

    internal static void PrepareRestart(string id)
    {
        Prepare(id);
        string name = @"Local\LegendsIdle.Dev." + Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        using var next = Process.Start(new ProcessStartInfo(Executable(id))
        {
            UseShellExecute = false, WorkingDirectory = Root,
            ArgumentList = { "--local-replace", Environment.ProcessId.ToString(), name }
        });
        if (next == null || !ready.WaitOne(10000) || next.HasExited)
            throw new IOException("A nova compilação não iniciou. A sessão atual foi mantida.");
    }

    // Commit only after the local page loads. A failed start leaves the previous selection intact.
    internal static void Commit()
    {
        string[] active = Active();
        string[] keep = active.Prepend(Current).Distinct().Take(2).ToArray();
        if (_rollback) Skipped = active.FirstOrDefault();
        else if (active.FirstOrDefault() == Current)
            Skipped = File.ReadLines(State).ElementAtOrDefault(2);
        File.WriteAllLines(State + ".tmp", Skipped == null ? keep : [.. keep, Skipped]);
        File.Move(State + ".tmp", State, true);
        _ = Task.Run(() => Prune(keep));
    }

    private static void Prune(string[] keep)
    {
        try
        {
            foreach (var folder in new DirectoryInfo(Store).GetDirectories())
            {
                if (!ValidId(folder.Name) || keep.Contains(folder.Name) || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                string manifest = Path.Combine(folder.FullName, IndexFile);
                if (File.Exists(manifest) && Digest(File.ReadAllBytes(manifest)) == folder.Name)
                    RetryFileOperation(() => Directory.Delete(folder.FullName, true));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Debug.WriteLine(ex.Message); }
    }
}
#endif
