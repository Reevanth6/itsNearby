using Microsoft.Extensions.Configuration;

namespace ItsNearby.Infrastructure;

/// <summary>
/// 256-bit keys by version, base64, as the secret store gives them (ARC-08.2): a section whose children are versions.
/// A bad one stops the host instead of being skipped, with its name and never its value.
/// </summary>
public static class VersionedKeys
{
    private const int KeyBytes = 32;

    public static IReadOnlyDictionary<short, byte[]> Read(IConfigurationSection section)
    {
        var keys = new Dictionary<short, byte[]>();
        foreach (var key in section.GetChildren())
        {
            if (!short.TryParse(key.Key, out var version) || version <= 0 || !TryDecode(key.Value, out var bytes))
                throw new InvalidOperationException(
                    $"{key.Path} must be a positive version with a base64 {KeyBytes}-byte key.");
            keys[version] = bytes;
        }
        return keys;
    }

    private static bool TryDecode(string? value, out byte[] bytes)
    {
        bytes = [];
        var buffer = new byte[KeyBytes + 3];
        if (value is null || !Convert.TryFromBase64String(value, buffer, out var written) || written != KeyBytes)
            return false;
        bytes = buffer[..KeyBytes];
        return true;
    }
}
