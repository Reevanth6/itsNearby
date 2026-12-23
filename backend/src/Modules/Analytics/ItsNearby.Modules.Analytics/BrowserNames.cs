using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// The browser and system a user agent names, as a family and a major version (ST-088 design §3): enough to find a
/// fault that only one of them has, too little to tell a person by. The user agent itself is never kept.
/// </summary>
public static partial class BrowserNames
{
    // First match wins: most of the others also say Chrome or Safari.
    private static readonly (string Mark, string Name)[] Browsers =
    [
        ("Edg/", "edge"), ("EdgA/", "edge"), ("OPR/", "opera"), ("SamsungBrowser/", "samsung"), ("CriOS/", "chrome"),
        ("FxiOS/", "firefox"), ("Firefox/", "firefox"), ("Chrome/", "chrome"), ("Version/", "safari")
    ];

    private static readonly (string Mark, string Name)[] Systems =
    [
        ("Android", "android"), ("iPhone", "ios"), ("iPad", "ios"), ("Windows", "windows"), ("Mac OS X", "macos"),
        ("Linux", "linux")
    ];

    public static string BrowserOf(string userAgent)
    {
        foreach (var (mark, name) in Browsers)
        {
            var at = userAgent.IndexOf(mark, StringComparison.Ordinal);
            if (at < 0) continue;
            var version = MajorVersion().Match(userAgent, at + mark.Length);
            return version.Success ? $"{name} {version.Value}" : name;
        }
        return ClientErrorRules.Other;
    }

    public static string SystemOf(string userAgent) =>
        Systems.FirstOrDefault(system => userAgent.Contains(system.Mark, StringComparison.Ordinal)).Name
        ?? ClientErrorRules.Other;

    [GeneratedRegex(@"\G[0-9]{1,4}")]
    private static partial Regex MajorVersion();
}
