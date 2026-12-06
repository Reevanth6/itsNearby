using ItsNearby.Adapters;
using ItsNearby.Adapters.DbIp;
using ItsNearby.Adapters.Fakes;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

public sealed class AdapterTests
{
    [Fact]
    public void Fakes_are_registered_outside_production()
    {
        var services = new ServiceCollection().AddLogging();

        services.AddItsNearbyAdapters(EmptyConfiguration(), new TestHostEnvironment(Environments.Development));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<FakeOtpSender>(provider.GetRequiredService<IOtpSender>());
        Assert.IsType<FakePushSender>(provider.GetRequiredService<IPushSender>());
        Assert.IsType<FakeGeocoder>(provider.GetRequiredService<IGeocoder>());
        Assert.IsType<FakeObjectStorage>(provider.GetRequiredService<IObjectStorage>());
        Assert.IsType<FakeMalwareScanner>(provider.GetRequiredService<IMalwareScanner>());
        Assert.IsType<FakeIpGeolocator>(provider.GetRequiredService<IIpGeolocator>());
        Assert.NotNull(provider.GetRequiredService<DevOtpInbox>());
    }

    [Fact]
    public void Db_ip_is_the_ip_geolocator_when_configured()
    {
        // DEC-013: DB-IP Lite is the one real vendor adapter so far.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Adapters:IpGeolocator:Provider"] = "DbIp",
            ["Adapters:IpGeolocator:DatabaseDirectory"] = Path.GetTempPath()
        }).Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(new SystemClock());

        services.AddItsNearbyAdapters(configuration, new TestHostEnvironment(Environments.Staging));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<DbIpGeolocator>(provider.GetRequiredService<IIpGeolocator>());
        Assert.Equal(Path.GetTempPath(), provider.GetRequiredService<DbIpOptions>().DatabaseDirectory);
    }

    [Fact]
    public void Another_ip_geolocator_vendor_is_rejected()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Adapters:IpGeolocator:Provider"] = "MaxMind" })
            .Build();

        var exception = Assert.Throws<NotSupportedException>(() =>
            new ServiceCollection().AddItsNearbyAdapters(configuration, new TestHostEnvironment(Environments.Staging)));

        Assert.Contains("MaxMind", exception.Message);
    }

    [Fact]
    public void Fake_adapters_refuse_to_start_in_production()
    {
        // ARC-06.3: the API fails fast instead of silently using fakes.
        var services = new ServiceCollection();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            services.AddItsNearbyAdapters(EmptyConfiguration(), new TestHostEnvironment(Environments.Production)));

        Assert.Contains("ARC-06.3", exception.Message);
    }

    [Fact]
    public void Unknown_vendor_provider_is_rejected()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Adapters:Otp:Provider"] = "Msg91" })
            .Build();

        var exception = Assert.Throws<NotSupportedException>(() =>
            new ServiceCollection().AddItsNearbyAdapters(configuration, new TestHostEnvironment(Environments.Staging)));

        Assert.Contains("Msg91", exception.Message);
    }

    [Fact]
    public async Task Fake_otp_sender_delivers_code_to_dev_inbox()
    {
        var inbox = new DevOtpInbox();
        var sender = new FakeOtpSender(inbox, NullLogger<FakeOtpSender>.Instance);

        var result = await sender.SendAsync("+919876543210", "123456", "en", OtpChannel.Sms, CancellationToken.None);

        Assert.True(result.Accepted);
        Assert.StartsWith("fake-", result.ProviderMessageId);
        Assert.Equal("123456", inbox.Snapshot()["+919876543210"]);
    }

    [Fact]
    public async Task Fake_otp_sender_accepts_short_numbers_without_crashing_the_mask()
    {
        var inbox = new DevOtpInbox();
        var sender = new FakeOtpSender(inbox, NullLogger<FakeOtpSender>.Instance);

        var result = await sender.SendAsync("+91", "654321", "kn", OtpChannel.WhatsApp, CancellationToken.None);

        Assert.True(result.Accepted);
        Assert.Equal("654321", inbox.Snapshot()["+91"]);
    }

    [Fact]
    public void Dev_inbox_keeps_only_the_latest_code_per_phone()
    {
        var inbox = new DevOtpInbox();

        inbox.Put("+919876543210", "111111");
        inbox.Put("+919876543210", "222222");

        Assert.Equal("222222", inbox.Snapshot()["+919876543210"]);
    }

    [Fact]
    public async Task Fake_push_sender_accepts_every_message()
    {
        var sender = new FakePushSender(NullLogger<FakePushSender>.Instance);

        var result = await sender.SendAsync("device-token", "android", "Back in stock", "Your item is available",
            new Dictionary<string, string>(), CancellationToken.None);

        Assert.True(result.Accepted);
        Assert.StartsWith("fake-", result.ProviderMessageId);
    }

    [Theory]
    [InlineData("kora", "Koramangala")]
    [InlineData("WHITE", "Whitefield")]
    public async Task Fake_geocoder_matches_known_localities_case_insensitively(string text, string expectedName)
    {
        var results = await new FakeGeocoder().GeocodeAsync(text, "en", CancellationToken.None);

        var match = Assert.Single(results);
        Assert.Equal(expectedName, match.Name);
        Assert.Null(match.LocalityId);
        Assert.Equal(0.9, match.Confidence);
        Assert.InRange(match.Lat, 12.7, 13.25);
        Assert.InRange(match.Lon, 77.3, 77.9);
    }

    [Fact]
    public async Task Fake_geocoder_returns_nothing_for_unknown_places()
    {
        var results = await new FakeGeocoder().GeocodeAsync("Mysuru", "en", CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task Fake_storage_returns_a_signed_upload_that_expires_after_the_ttl()
    {
        var before = DateTimeOffset.UtcNow;

        var upload = await new FakeObjectStorage().CreateSignedUploadAsync(
            "branch/photo.jpg", "image/jpeg", 10_000_000, TimeSpan.FromMinutes(15), CancellationToken.None);

        Assert.Equal("branch/photo.jpg", upload.ObjectKey);
        Assert.Equal(new Uri("http://localhost:9000/uploads/branch/photo.jpg"), upload.UploadUrl);
        Assert.InRange(upload.ExpiresAt, before.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));
    }

    [Theory]
    [InlineData("uploads/EICAR.txt", ScanVerdict.Infected)]
    [InlineData("uploads/fan.jpg", ScanVerdict.Clean)]
    public async Task Fake_scanner_flags_only_the_eicar_test_file(string objectKey, ScanVerdict expectedVerdict) =>
        Assert.Equal(expectedVerdict, await new FakeMalwareScanner().ScanAsync(objectKey, CancellationToken.None));

    private static IConfiguration EmptyConfiguration() => new ConfigurationBuilder().Build();
}
