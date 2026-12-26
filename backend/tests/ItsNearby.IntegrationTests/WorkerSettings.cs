using ItsNearby.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// What the worker can't start without (ST-115): the key it seals a person's file with, the API host's own.
/// </summary>
internal static class WorkerSettings
{
    public static IConfiguration WithFieldKey { get; } = new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Security:FieldEncryption:CurrentKeyVersion"] = "1",
            ["Security:FieldEncryption:Keys:1"] = DatabaseApiFactory.TestFieldKey
        }).Build();

    public static FieldEncryptor Encryptor { get; } = new(FieldEncryptionOptions.From(WithFieldKey));
}
