namespace ItsNearby.IntegrationTests;

/// <summary>
/// Search's time limits for tests that aren't about them: long enough that a slow CI machine never sends a search to
/// the 10 km fallback (07 SR-7), refuses it, or skips what it records (DEC-025 item 2).
/// </summary>
internal static class UnhurriedSearch
{
    /// <summary>The limits, with a test's own settings added or in their place.</summary>
    public static Dictionary<string, string?> Settings(params (string Key, string Value)[] changes)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Search:ConnectionWaitMs"] = "10000",
            ["Search:ProbeTimeoutMs"] = "10000",
            ["Search:ReadTimeoutMs"] = "30000",
            ["Search:RecordTimeoutMs"] = "10000"
        };
        foreach (var (key, value) in changes) settings[key] = value;
        return settings;
    }
}
