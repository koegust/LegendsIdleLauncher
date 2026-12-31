using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace LegendsIdleLauncher;

// The source is always read-only. Only newly created staging folders are cleaned here.
internal sealed class ExtensionPackage : IDisposable
{
    private readonly string _stage;
    internal string DirectoryPath { get; private set; }
    private int _count;
    private long _remaining = 256L * 1024 * 1024;

    private ExtensionPackage(string root)
    {
        _stage = DirectoryPath = Directory.CreateDirectory(Path.Combine(root, ".stage-" + Guid.NewGuid().ToString("N"))).FullName;
    }

    internal static ExtensionPackage Stage(string source, string root, byte[]? download = null)
    {
        Directory.CreateDirectory(root);
        var package = new ExtensionPackage(root);
        try
        {
            if (download == null && Directory.Exists(source))
            {
                var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
                if (package._stage.StartsWith(Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Selecione apenas a pasta da extensão.");
                package.CopyFolder(source, "");
            }
            else
            {
                using var archive = download == null ? ZipFile.OpenRead(source) : new ZipArchive(new MemoryStream(download, false));
                foreach (var entry in archive.Entries)
                {
                    if ((entry.ExternalAttributes & 0xF0000000u) == 0xA0000000u)
                        throw new InvalidDataException("O ZIP contém um link.");
                    if (entry.Name.Length == 0) continue;
                    using var input = entry.Open();
                    package.CopyFile(input, entry.FullName, entry.Length);
                }
            }
            if (!File.Exists(Path.Combine(package._stage, "manifest.json")))
            {
                var candidates = Directory.EnumerateDirectories(package._stage)
                    .Where(d => File.Exists(Path.Combine(d, "manifest.json"))).Take(2).ToArray();
                if (candidates.Length != 1)
                    throw new InvalidDataException("Escolha um único pacote com manifest.json na raiz ou em uma subpasta.");
                package.DirectoryPath = candidates[0];
            }
            Validate(package.DirectoryPath);
            return package;
        }
        catch { package.Dispose(); throw; }
    }

    private void CopyFolder(string source, string relative)
    {
        if (File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint) || relative.Length > 1024)
            throw new InvalidDataException("A pasta contém um link ou um caminho muito longo.");
        foreach (var item in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Não são aceitos links na pasta da extensão.");
            var name = Path.Combine(relative, item.Name);
            if (item is DirectoryInfo)
            {
                if (item.Name is ".git" or "_metadata") continue;
                CopyFolder(item.FullName, name);
            }
            else
            {
                using var input = File.OpenRead(item.FullName);
                CopyFile(input, name, input.Length);
            }
        }
    }

    private static string Inside(string root, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || Path.IsPathRooted(name) ||
            name.Split('/', '\\').Any(part => part.Length == 0 || part.EndsWith('.') ||
                part.EndsWith(' ') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new InvalidDataException("Caminho inválido no pacote.");
        var path = Path.GetFullPath(name, root);
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Caminho fora do pacote.");
        return path;
    }

    private void CopyFile(Stream input, string relative, long size)
    {
        if (++_count > 10000 || size > _remaining) throw new InvalidDataException("Pacote muito grande.");
        string path = Inside(_stage, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        byte[] buffer = new byte[32768];
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            if ((_remaining -= read) < 0 || output.Length + read > size)
                throw new InvalidDataException("Tamanho inválido no pacote.");
            output.Write(buffer, 0, read);
        }
        if (output.Length != size) throw new InvalidDataException("Arquivo incompleto no pacote.");
    }

    internal static JsonElement Manifest(string folder)
    {
        var path = Path.Combine(folder, "manifest.json");
        if (new FileInfo(path).Length > 2_000_000) throw new InvalidDataException("Manifesto muito grande.");
        return JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(path),
            new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
    }

    internal static Version VersionNumber(string value)
    {
        var parts = value.Split('.');
        int[] numbers = new int[4];
        if (parts.Length > 4) throw new InvalidDataException("Versão inválida.");
        for (int i = 0; i < parts.Length; ++i)
        {
            if (!ushort.TryParse(parts[i], out var n) || n.ToString() != parts[i])
                throw new InvalidDataException("Versão inválida.");
            numbers[i] = n;
        }
        if (numbers.All(n => n == 0)) throw new InvalidDataException("Versão inválida.");
        return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    private static void Validate(string folder)
    {
        var m = Manifest(folder);
        void Check(JsonElement element)
        {
            var name = element.GetString()!.TrimStart('/');
            if (!File.Exists(Inside(folder, name)))
                throw new InvalidDataException("O pacote está incompleto. Confira os arquivos da extensão.");
        }
        VersionNumber(m.GetProperty("version").GetString() ?? "");
        if (m.TryGetProperty("background", out var bg))
        {
            if (bg.TryGetProperty("service_worker", out var worker)) Check(worker);
            if (bg.TryGetProperty("scripts", out var scripts)) foreach (var file in scripts.EnumerateArray()) Check(file);
        }
        if (m.TryGetProperty("content_scripts", out var content))
            foreach (var script in content.EnumerateArray())
                foreach (var key in new[] { "js", "css" })
                    if (script.TryGetProperty(key, out var assets)) foreach (var file in assets.EnumerateArray()) Check(file);
        if (m.TryGetProperty("icons", out var icons))
            foreach (var icon in icons.EnumerateObject()) Check(icon.Value);
        if (m.TryGetProperty("action", out var action) && action.TryGetProperty("default_popup", out var popup)
            && !string.IsNullOrEmpty(popup.GetString())) Check(popup);
        var index = Path.Combine(folder, "versao.json");
        if (m.GetProperty("name").GetString() == "PINKWARD · Legends Idle" && File.Exists(index))
        {
            using var versions = JsonDocument.Parse(File.ReadAllBytes(index));
            var root = versions.RootElement;
            if (root.GetProperty("v").GetString() != m.GetProperty("version").GetString())
                throw new InvalidDataException("A versão da PINKWARD não confere com versao.json.");
            foreach (var asset in root.GetProperty("f").EnumerateObject())
            {
                using var file = File.OpenRead(Inside(folder, asset.Name));
                if (!Convert.ToHexString(SHA256.HashData(file)).Equals(asset.Value.GetString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("O conteúdo da PINKWARD não confere com versao.json.");
            }
        }
    }

    internal static void Discard(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose() => Discard(_stage);
}
