namespace InsuHub.Infrastructure.Files;

public sealed class FileSecurityOptions
{
    public const string SectionName = "FileSecurity";

    public long MaxBytes { get; set; } = 10 * 1024 * 1024;

    public int MaxFileNameLength { get; set; } = 200;

    /// <summary>Extension (without dot, lower-case) -> expected content type.</summary>
    public Dictionary<string, string> AllowedExtensions { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pdf"] = "application/pdf",
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["png"] = "image/png",
    };

    /// <summary>Extensions that are always rejected even if not in the allow-list.</summary>
    public HashSet<string> BlockedExtensions { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "dll", "bat", "cmd", "com", "scr", "pif", "vbs", "vbe", "js", "jse", "ws", "wsf",
        "wsh", "ps1", "psm1", "sh", "bash", "zsh", "php", "php3", "php4", "php5", "phtml",
        "jsp", "jspx", "asp", "aspx", "cgi", "pl", "py", "rb", "jar", "war", "class", "htaccess",
        "htpasswd", "svg", "html", "htm", "xhtml", "xml", "mht", "lnk", "inf", "reg", "msi",
        "msp", "gadget", "application", "deb", "rpm", "app", "dmg", "pkg", "iso", "img",
    };
}
