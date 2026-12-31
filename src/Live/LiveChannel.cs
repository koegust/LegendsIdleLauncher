using System.Text.RegularExpressions;

namespace LegendsIdleLauncher;

internal sealed record LiveChannel(string Platform, string Name)
{
    public Uri Address => new($"https://{(Platform == "Twitch" ? "www.twitch.tv" : "kick.com")}/{Name}");

    internal static LiveChannel? FromGameLink(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            !Regex.IsMatch(uri.AbsolutePath, @"\A/[A-Za-z0-9_-]{1,50}/?\z"))
            return null;

        // Only pass the channel identity to Multiview, never the original query or fragment.
        var platform = uri.Host switch
        {
            "www.twitch.tv" or "twitch.tv" => "Twitch",
            "www.kick.com" or "kick.com" => "Kick",
            _ => ""
        };
        var name = uri.AbsolutePath.Trim('/').ToLowerInvariant();
        if (platform == "" || (platform == "Twitch" && (name.Length > 25 || name.Contains('-'))))
            return null;
        return name switch
        {
            "login" or "logout" or "signup" or "register" or "settings" or "account" or "oauth" or
            "activate" or "directory" or "downloads" or "search" or "videos" or "clips" or "subscriptions" or
            "inventory" or "drops" or "wallet" or "dashboard" or "browse" or "categories" or "following" or
            "popout" or "embed" or "partners" or "privacy" or "terms" or "support" or "help" => null,
            _ => new(platform, name)
        };
    }
}
