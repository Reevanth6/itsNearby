using System.Text;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Infrastructure;

/// <summary>
/// Secrets must be long, never the .env.example placeholder, and dev values only in Development (ARC-08.2). Shared by
/// every module with a secret: Identity's OTP pepper and token signing key, Search's state signing key (ST-032).
/// </summary>
public static class SecretRules
{
    public const int MinimumBytes = 32;

    /// <summary>appsettings.Development.json values start with this, so they can be refused elsewhere.</summary>
    public const string LocalDevelopmentMarker = "local-dev-";

    private const string PlaceholderMarker = "change-me";

    public static void EnsureStrong(string name, string value)
    {
        if (Encoding.UTF8.GetByteCount(value) < MinimumBytes)
            throw new InvalidOperationException(
                $"{name} must be at least {MinimumBytes} bytes (set it from the secret store).");
        if (value.StartsWith(PlaceholderMarker, StringComparison.Ordinal))
            throw new InvalidOperationException($"{name} is still the .env.example placeholder.");
    }

    /// <summary>Checked once the environment is known: local dev secrets never run anywhere else (ARC-08.2).</summary>
    public static void EnsureNotLocalDevelopment(IHostEnvironment environment, params string[] values)
    {
        if (environment.IsDevelopment()) return;
        if (values.Any(value => value.StartsWith(LocalDevelopmentMarker, StringComparison.Ordinal)))
            throw new InvalidOperationException(
                $"Local development secrets are not allowed in {environment.EnvironmentName} (ARC-08.2).");
    }
}
