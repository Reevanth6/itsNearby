using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Infrastructure;

/// <summary>
/// Keys for sensitive columns ("Security:FieldEncryption", DB-00.9): 256-bit keys by version, base64, from the secret
/// store (ARC-08.2), and the version new values use. Old versions stay listed so older rows can still be read.
/// </summary>
public sealed class FieldEncryptionOptions
{
    public const string Section = "Security:FieldEncryption";
    private const int KeyBytes = 32;

    public short CurrentKeyVersion { get; init; }
    public IReadOnlyDictionary<short, byte[]> Keys { get; init; } = new Dictionary<short, byte[]>();

    public static FieldEncryptionOptions From(IConfiguration configuration)
    {
        var section = configuration.GetSection(Section);
        var keys = new Dictionary<short, byte[]>();
        foreach (var key in section.GetSection("Keys").GetChildren())
        {
            if (!short.TryParse(key.Key, out var version) || version <= 0 || !TryDecode(key.Value, out var bytes))
                throw new InvalidOperationException(
                    $"{Section}:Keys:{key.Key} must be a positive version with a base64 {KeyBytes}-byte key.");
            keys[version] = bytes;
        }
        var current = section.GetValue<short>("CurrentKeyVersion");
        if (!keys.ContainsKey(current))
            throw new InvalidOperationException($"{Section}:CurrentKeyVersion must name one of {Section}:Keys.");
        return new FieldEncryptionOptions { CurrentKeyVersion = current, Keys = keys };
    }

    /// <summary>
    /// Local dev keys never run anywhere else (ARC-08.2; security scan 2026-12-26). A key is bytes, not text, so
    /// <see cref="SecretRules.EnsureNotLocalDevelopment"/> can't read it: the marker is looked for in the bytes, of
    /// every version, since an old version still opens old rows.
    /// </summary>
    public void EnsureNotLocalDevelopment(IHostEnvironment environment)
    {
        if (environment.IsDevelopment()) return;
        var marker = Encoding.UTF8.GetBytes(SecretRules.LocalDevelopmentMarker);
        if (Keys.Values.Any(key => key.AsSpan().StartsWith(marker)))
            throw new InvalidOperationException(
                $"Local development secrets are not allowed in {environment.EnvironmentName} (ARC-08.2).");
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

/// <summary>A value encrypted for a column: nonce, ciphertext and tag together, and the key version used.</summary>
public sealed record EncryptedValue(byte[] Ciphertext, short KeyVersion);

/// <summary>
/// AES-256-GCM for sensitive columns (DB-00.9). The associated data binds a value to its row and column, so a
/// ciphertext copied to another row or column fails to decrypt. Each value has a fresh random 96-bit nonce.
/// </summary>
public sealed class FieldEncryptor(FieldEncryptionOptions options)
{
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    public EncryptedValue Encrypt(string plaintext, string associatedData)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var sealedValue = new byte[NonceBytes + plain.Length + TagBytes];
        var nonce = sealedValue.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(options.Keys[options.CurrentKeyVersion], TagBytes);
        aes.Encrypt(nonce, plain, sealedValue.AsSpan(NonceBytes, plain.Length),
            sealedValue.AsSpan(NonceBytes + plain.Length), Encoding.UTF8.GetBytes(associatedData));
        return new EncryptedValue(sealedValue, options.CurrentKeyVersion);
    }

    /// <summary>
    /// The plaintext; throws CryptographicException when the value or its associated data was changed.
    /// </summary>
    public string Decrypt(EncryptedValue value, string associatedData)
    {
        var sealedValue = value.Ciphertext.AsSpan();
        if (sealedValue.Length < NonceBytes + TagBytes)
            throw new CryptographicException("The value is too short to be an encrypted value.");
        if (!options.Keys.TryGetValue(value.KeyVersion, out var key))
            throw new CryptographicException($"Key version {value.KeyVersion} is not configured.");
        var plain = new byte[sealedValue.Length - NonceBytes - TagBytes];
        using var aes = new AesGcm(key, TagBytes);
        aes.Decrypt(sealedValue[..NonceBytes], sealedValue.Slice(NonceBytes, plain.Length),
            sealedValue[^TagBytes..], plain, Encoding.UTF8.GetBytes(associatedData));
        return Encoding.UTF8.GetString(plain);
    }
}

/// <summary>
/// The one <see cref="FieldEncryptor"/> of a host (architect review ST-091 §9): every module that encrypts a column
/// calls this, and the first call registers it. Checked at startup like the other secrets (ARC-08.2).
/// </summary>
public static class FieldEncryptionRegistration
{
    public static IServiceCollection AddFieldEncryptor(this IServiceCollection services, IConfiguration configuration)
    {
        var options = FieldEncryptionOptions.From(configuration);
        services.TryAddSingleton(options);
        services.TryAddSingleton(new FieldEncryptor(options));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, FieldEncryptionGuard>());
        return services;
    }
}

/// <summary>Stops startup when a local development key reaches any other environment (ARC-08.2).</summary>
public sealed class FieldEncryptionGuard(IHostEnvironment environment, FieldEncryptionOptions options)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        options.EnsureNotLocalDevelopment(environment);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
