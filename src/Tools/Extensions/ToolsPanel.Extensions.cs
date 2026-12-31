using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LegendsIdleLauncher;

public partial class ToolsPanel
{
    private sealed record ExtensionInfo(string Name, string Version, BitmapSource? Icon, Brush Accent, string? Popup);

    private static string LocalFile(string folder, string relative)
    {
        if (!Path.IsPathFullyQualified(folder) || new Uri(folder).IsUnc || relative.Contains(':'))
            throw new InvalidDataException();
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string path = root;
        foreach (var part in relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part.TrimEnd().EndsWith("..", StringComparison.Ordinal)) throw new InvalidDataException();
            path = Path.Combine(path, part);
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        }
        if (new FileInfo(path).Length > 2_000_000) throw new InvalidDataException();
        return path;
    }

    private static ExtensionInfo? ReadExtension(string folder)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(LocalFile(folder, "manifest.json")),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var m = doc.RootElement;
            if (m.GetProperty("manifest_version").GetInt32() is not (2 or 3)) return null;
            var name = m.GetProperty("name").GetString()?.Trim();
            var version = m.GetProperty("version").GetString()?.Trim();
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(version)) return null;
            if (name.StartsWith("__MSG_") && name.EndsWith("__") && name.Length > 8)
            {
                using var messages = JsonDocument.Parse(File.ReadAllText(LocalFile(folder,
                    $"_locales/{m.GetProperty("default_locale").GetString()}/messages.json")));
                name = messages.RootElement.GetProperty(name[6..^2]).GetProperty("message").GetString() ?? name;
            }
            BitmapSource? icon = null;
            if (m.TryGetProperty("icons", out var icons) && icons.ValueKind == JsonValueKind.Object)
                foreach (var item in icons.EnumerateObject().OrderByDescending(i => int.TryParse(i.Name, out var size) ? size : 0))
                {
                    if (item.Value.ValueKind != JsonValueKind.String) continue;
                    try
                    {
                        using var stream = File.OpenRead(LocalFile(folder, item.Value.GetString()!));
                        var image = new BitmapImage();
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.DecodePixelWidth = 80;
                        image.DecodePixelHeight = 80;
                        image.StreamSource = stream;
                        image.EndInit();
                        image.Freeze();
                        icon = image;
                        break;
                    }
                    catch (Exception e) when (e is not OutOfMemoryException) { /* Try the next declared size. */ }
                }
            string? popup = null;
            if ((m.TryGetProperty("action", out var action) || m.TryGetProperty("browser_action", out action))
                && action.TryGetProperty("default_popup", out var page)) popup = page.GetString();
            return new(name, version, icon, IconAccent(icon), popup);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException or FormatException or NotSupportedException)
        {
            return null;
        }
    }

    private static Brush IconAccent(BitmapSource? icon)
    {
        if (icon == null) return Brushes.WhiteSmoke;
        var bitmap = new FormatConvertedBitmap(icon, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        var colors = Enumerable.Range(0, pixels.Length / 4).Select(i => i * 4)
            .Where(i => pixels[i+3] > 180)
            .Select(i => Color.FromRgb(pixels[i+2], pixels[i+1], pixels[i]))
            .Where(c => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) > 45)
            .GroupBy(c => (c.R / 32, c.G / 32, c.B / 32)).MaxBy(g => g.Count());
        if (colors == null) return Brushes.WhiteSmoke;
        var color = colors.First();
        byte Lighten(byte value) => (byte)(100 + value * 155 / 255);
        return new SolidColorBrush(Color.FromRgb(Lighten(color.R), Lighten(color.G), Lighten(color.B)));
    }
}
