using ItsNearby.Adapters;
using ItsNearby.Adapters.DbIp;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Adapters.Scanning;
using ItsNearby.Adapters.Storage;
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
    public async Task Push_can_be_switched_off_and_then_sends_nothing()
    {
        // ST-094: R0 has no push, and Production refuses a fake.
        var services = new ServiceCollection().AddLogging();

        services.AddItsNearbyAdapters(PushOff(), new TestHostEnvironment(Environments.Staging));
        using var provider = services.BuildServiceProvider();
        var push = provider.GetRequiredService<IPushSender>();
        var result = await push.SendAsync("token", "android", "Title", "Body", new Dictionary<string, string>(),
            CancellationToken.None);

        Assert.IsType<OffPushSender>(push);
        Assert.False(result.Accepted);
    }

    [Fact]
    public void With_push_off_production_still_refuses_the_fake_sign_in_codes()
    {
        // Until slice 2's real sender, neither host starts in Production; push is no longer a reason.
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection()
            .AddItsNearbyAdapters(PushOff(), new TestHostEnvironment(Environments.Production)));

        Assert.Contains("'Otp'", error.Message);
    }

    private static IConfiguration PushOff() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Adapters:AllowFakes"] = "true", ["Adapters:Push:Provider"] = "Off"
        }).Build();

    [Fact]
    public void Db_ip_is_the_ip_geolocator_when_configured()
    {
        // DEC-013: DB-IP Lite is the one real vendor adapter so far.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Adapters:AllowFakes"] = "true",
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
    public void S3_and_clamav_are_used_when_configured()
    {
        // DEC-032: storage over the S3 API, and clamd for the scan.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Adapters:AllowFakes"] = "true",
            ["Adapters:ObjectStorage:Provider"] = "S3",
            ["Adapters:ObjectStorage:ServiceUrl"] = "http://localhost:9000",
            ["Adapters:ObjectStorage:Bucket"] = "evidence",
            ["Adapters:ObjectStorage:AccessKey"] = "key",
            ["Adapters:ObjectStorage:SecretKey"] = "secret",
            ["Adapters:MalwareScanner:Provider"] = "ClamAv",
            ["Adapters:MalwareScanner:Host"] = "localhost"
        }).Build();
        var services = new ServiceCollection().AddLogging();

        services.AddItsNearbyAdapters(configuration, new TestHostEnvironment(Environments.Staging));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<S3ObjectStorage>(provider.GetRequiredService<IObjectStorage>());
        Assert.IsType<ClamAvScanner>(provider.GetRequiredService<IMalwareScanner>());
        Assert.Equal(3310, provider.GetRequiredService<ClamAvOptions>().Port);
    }

    [Theory]
    [InlineData("ServiceUrl", "not a url")]
    [InlineData("Bucket", "")]
    [InlineData("AccessKey", "")]
    [InlineData("SecretKey", "")]
    [InlineData("TimeoutSeconds", "0")]
    [InlineData("PublicServiceUrl", "not a url")]
    [InlineData("PublicServiceUrl", "http://storage.example")]
    [InlineData("PublicServiceUrl", "ftp://localhost")]
    public void S3_settings_must_be_complete(string setting, string value)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Adapters:ObjectStorage:ServiceUrl"] = "http://localhost:9000",
            ["Adapters:ObjectStorage:Bucket"] = "evidence",
            ["Adapters:ObjectStorage:AccessKey"] = "key",
            ["Adapters:ObjectStorage:SecretKey"] = "secret",
            [$"Adapters:ObjectStorage:{setting}"] = value
        };

        Assert.Throws<InvalidOperationException>(() =>
            S3StorageOptions.From(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://localhost:9000")]
    [InlineData("http://127.0.0.1:9000")]
    [InlineData("https://storage.example")]
    public void A_public_storage_url_is_https_or_on_this_machine(string publicServiceUrl)
    {
        // Security ST-053 S-41: evidence never travels to a browser-facing host in clear text, but a local stack.
        var options = S3StorageOptions.From(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Adapters:ObjectStorage:ServiceUrl"] = "http://object-storage:8333",
                ["Adapters:ObjectStorage:PublicServiceUrl"] = publicServiceUrl,
                ["Adapters:ObjectStorage:Bucket"] = "evidence",
                ["Adapters:ObjectStorage:AccessKey"] = "key",
                ["Adapters:ObjectStorage:SecretKey"] = "secret"
            }).Build());

        Assert.Equal(publicServiceUrl, options.PublicServiceUrl);
    }

    [Theory]
    [InlineData("Host", "")]
    [InlineData("Port", "0")]
    [InlineData("Port", "70000")]
    [InlineData("TimeoutSeconds", "0")]
    public void Clamav_settings_must_be_complete(string setting, string value)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Adapters:MalwareScanner:Host"] = "localhost",
            [$"Adapters:MalwareScanner:{setting}"] = value
        };

        Assert.Throws<InvalidOperationException>(() =>
            ClamAvOptions.From(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));
    }

    [Fact]
    public void Another_ip_geolocator_vendor_is_rejected()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Adapters:AllowFakes"] = "true", ["Adapters:IpGeolocator:Provider"] = "MaxMind"
            })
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

    [Theory]
    [InlineData("Staging")]
    [InlineData("Prod")]
    [InlineData("production-blr")]
    public void Fake_adapters_refuse_to_start_outside_development_unless_the_host_allows_them(string environment)
    {
        // ARC-06.3 (security scan 2026-12-26): an environment isn't safe for not being named "Production".
        var refused = Assert.Throws<InvalidOperationException>(() => new ServiceCollection()
            .AddItsNearbyAdapters(EmptyConfiguration(), new TestHostEnvironment(environment)));
        var allowed = new ServiceCollection().AddLogging()
            .AddItsNearbyAdapters(Fakes(isAllowed: "true"), new TestHostEnvironment(environment));

        Assert.Contains($"not allowed in {environment} unless Adapters:AllowFakes is true", refused.Message);
        Assert.Contains(allowed, service => service.ImplementationType == typeof(FakeMalwareScanner));
    }

    [Fact]
    public void A_host_that_says_no_to_fakes_runs_them_only_in_development()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection()
            .AddItsNearbyAdapters(Fakes(isAllowed: "false"), new TestHostEnvironment(Environments.Staging)));

        new ServiceCollection().AddLogging()
            .AddItsNearbyAdapters(Fakes(isAllowed: "false"), new TestHostEnvironment(Environments.Development));
    }

    [Fact]
    public void Production_refuses_fakes_even_where_the_host_allows_them()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection()
            .AddItsNearbyAdapters(Fakes(isAllowed: "true"), new TestHostEnvironment(Environments.Production)));

        Assert.Contains("not allowed in Production (ARC-06.3)", exception.Message);
    }

    private static IConfiguration Fakes(string isAllowed) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Adapters:AllowFakes"] = isAllowed }).Build();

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
            "branch/photo.jpg", "image/jpeg", TimeSpan.FromMinutes(15), CancellationToken.None);

        Assert.Equal("branch/photo.jpg", upload.ObjectKey);
        Assert.Equal(new Uri("http://localhost:9000/uploads/branch/photo.jpg"), upload.UploadUrl);
        Assert.InRange(upload.ExpiresAt, before.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));
    }

    [Theory]
    [InlineData(true, ScanVerdict.Infected)]
    [InlineData(false, ScanVerdict.Clean)]
    public async Task Fake_scanner_flags_only_content_with_the_eicar_string(bool hasEicar, ScanVerdict expectedVerdict)
    {
        var text = hasEicar ? "prefix " + FakeMalwareScanner.EicarTestString : "a plain storefront photo";
        using var content = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(text));

        Assert.Equal(expectedVerdict, await new FakeMalwareScanner().ScanAsync(content, CancellationToken.None));
    }

    [Fact]
    public async Task Fake_storage_has_nothing_to_read_at_a_missing_key()
    {
        var storage = new FakeObjectStorage();

        Assert.Null(await storage.GetInfoAsync("missing", CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            storage.OpenReadAsync("missing", CancellationToken.None));
    }

    private static IConfiguration EmptyConfiguration() => new ConfigurationBuilder().Build();
}
