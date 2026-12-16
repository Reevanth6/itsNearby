using System.Text;
using ItsNearby.Modules.Media;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>ST-050 slice 2: the rules of evidence uploads (design §6, NFR-08).</summary>
public sealed class MediaRulesTests
{
    [Theory]
    [InlineData("application/pdf", "%PDF-1.7", true)]
    [InlineData("image/png", "\u0089PNG\r\n\u001a\n", true)]
    [InlineData("image/jpeg", "ÿØÿà", true)]
    [InlineData("image/png", "%PDF-1.7", false)]
    [InlineData("image/gif", "GIF89a", false)]
    public void A_file_must_start_with_the_bytes_of_its_type(string mimeType, string start, bool expected) =>
        Assert.Equal(expected, FileSignatures.Matches(mimeType, Encoding.Latin1.GetBytes(start)));

    [Fact]
    public void The_defaults_are_the_provisional_limits()
    {
        var options = MediaOptions.From(new ConfigurationBuilder().Build());

        Assert.Equal(10 * 1024 * 1024, options.EvidenceMaxBytes);
        Assert.Equal(20, options.DailyUploadsPerUser);
        Assert.Equal(10, options.UploadUrlMinutes);
        Assert.Equal(24, options.UnfinishedUploadHours);
    }

    [Theory]
    [InlineData("EvidenceMaxBytes")]
    [InlineData("DailyUploadsPerUser")]
    [InlineData("UploadUrlMinutes")]
    [InlineData("UnfinishedUploadHours")]
    [InlineData("UnheldEvidenceDays")]
    [InlineData("GeotagNearMetres")]
    public void Every_media_setting_must_be_positive(string setting)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"Media:{setting}"] = "0" }).Build();

        Assert.Throws<InvalidOperationException>(() => MediaOptions.From(configuration));
    }

    [Fact]
    public void The_far_geotag_edge_must_lie_beyond_the_near_one()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Media:GeotagNearMetres"] = "1000", ["Media:GeotagFarMetres"] = "1000"
        }).Build();

        var error = Assert.Throws<InvalidOperationException>(() => MediaOptions.From(configuration));
        Assert.Contains("GeotagFarMetres", error.Message);
    }
}

/// <summary>The worker's media jobs (ST-050): the scan and the hourly purge of uploads never completed.</summary>
public sealed class MediaJobRegistrationTests
{
    [Fact]
    public void The_worker_runs_the_scan_and_the_hourly_purge()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();

        MediaModule.RegisterJobs(services, new ConfigurationBuilder().Build());

        var jobTypes = services.Where(service => service.ServiceType == typeof(ItsNearby.Infrastructure.IJobHandler))
            .Select(service => service.ImplementationType).ToList();
        Assert.Contains(typeof(MediaScanJob), jobTypes);
        Assert.Contains(typeof(UnfinishedUploadCleanup), jobTypes);
        Assert.Equal(TimeSpan.FromHours(1), UnfinishedUploadCleanup.Schedule.Interval);
    }
}
