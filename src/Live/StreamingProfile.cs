using System.IO;

namespace LegendsIdleLauncher;

internal static class StreamingProfile
{
    public static string Folder(string platform) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LegendsIdleLauncher", "Streaming", platform);

    public static Uri Home(string platform) => platform switch
    {
        "Twitch" => new("https://www.twitch.tv/"),
        "Kick" => new("https://kick.com/"),
        _ => throw new ArgumentOutOfRangeException(nameof(platform))
    };

    public static bool Allowed(string platform, string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        platform switch
        {
            "Twitch" => uri.Host is "www.twitch.tv" or "twitch.tv" or "id.twitch.tv",
            "Kick" => uri.Host is "kick.com" or "www.kick.com",
            _ => false
        };
}
