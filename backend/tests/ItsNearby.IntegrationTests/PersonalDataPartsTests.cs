using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §4; architect review A-1, A-5): the worker puts every module's part in a person's file, and doesn't
/// start without the key that seals it.
/// </summary>
public sealed class PersonalDataPartsTests
{
    [Fact]
    public void The_worker_s_file_has_every_module_s_part_in_this_order()
    {
        var services = new ServiceCollection();
        // What the worker's other registrations give the parts.
        IdentityModule.RegisterJobs(services, WorkerSettings.WithFieldKey);
        services.AddSingleton<ItsNearby.SharedKernel.IIdGenerator, ItsNearby.SharedKernel.UuidV7Generator>();

        PersonalDataParts.Register(services, WorkerSettings.WithFieldKey);
        using var worker = services.BuildServiceProvider();

        // A part that is forgotten would leave the file in silence, so the whole list is here.
        Assert.Equal(["account", "searches", "claims", "businesses", "offers", "uploads", "grievances", "activity"],
            worker.GetServices<IPersonalDataPart>().Select(part => part.Section));
    }

    [Fact]
    public void The_worker_refuses_to_start_without_the_key()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() =>
            IdentityModule.RegisterJobs(new ServiceCollection(), new ConfigurationBuilder().Build()));

        Assert.Contains("Security:FieldEncryption", refusal.Message);
    }

    [Fact]
    public void In_development_the_worker_and_the_api_have_the_same_key()
    {
        // The worker seals the file and the API opens it: with two keys every download would fail.
        Assert.Equal(DevelopmentKeyOf("Host.Api"), DevelopmentKeyOf("Host.Worker"));
    }

    private static (short Version, string Key) DevelopmentKeyOf(string host)
    {
        var options = FieldEncryptionOptions.From(new ConfigurationBuilder().AddJsonFile(Path.GetFullPath(Path.Combine(
            PostgresFixture.MigrationsDirectory, "..", "..", "..", "backend", "src", host,
            "appsettings.Development.json"))).Build());
        return (options.CurrentKeyVersion, Convert.ToBase64String(options.Keys[options.CurrentKeyVersion]));
    }
}
