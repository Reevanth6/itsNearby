using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-082 slice 2 (design §5, §11): each module's instruments, read through a <see cref="MeterListener"/>. Counters an
/// alert takes the <c>increase()</c> of start at 0, and no label holds an id. The paths that add to them are tested
/// where they run (<see cref="CandidateFinderTests"/>, <see cref="BestEffortWriterTests"/>,
/// <see cref="SearchSuggesterTests"/>, and the integration tests of OTP, grievances and the worker).
/// </summary>
public sealed class MetricsTests : IDisposable
{
    private readonly MetricCapture metrics = new();

    public void Dispose() => metrics.Dispose();

    [Fact]
    public void Search_counters_start_at_zero_for_every_work_and_count_each_event()
    {
        var search = new SearchMetrics(metrics.Factory);
        search.RecordSkipped(BestEffortWork.ZeroResultCount);
        search.RecordProbeFallback();
        search.RecordRefused();

        Assert.Equal(BestEffortWork.All, metrics.All(SearchMetrics.BestEffortSkipped)
            .Where(measurement => measurement.Value == 0).Select(measurement => measurement.Tags["work"]));
        Assert.Equal(1, metrics.Sum(SearchMetrics.BestEffortSkipped,
            (SearchMetrics.WorkTag, BestEffortWork.ZeroResultCount)));
        Assert.Equal((1, 1), (metrics.Sum(SearchMetrics.ProbeFallbacks), metrics.Sum(SearchMetrics.Refused)));
        Assert.Equal([0d, 1d], metrics.All(SearchMetrics.Refused).Select(measurement => measurement.Value));
    }

    [Fact]
    public void Otp_counters_are_labelled_by_result_and_lower_case_channel_and_never_by_phone()
    {
        var otp = new OtpMetrics(metrics.Factory);
        otp.RecordSend(OtpMetrics.NotAccepted, OtpChannels.WhatsApp);
        otp.RecordVerify(IdentityErrors.OtpExpired, OtpChannels.Sms);
        otp.RecordVerify(IdentityErrors.OtpInvalid, channel: null);

        // Accepted and failed sends exist at 0 per channel, for the success rate and the spend alert.
        Assert.Equal(4, metrics.All(OtpMetrics.SendsTotal).Count(measurement => measurement.Value == 0));
        Assert.Equal(1, metrics.Sum(OtpMetrics.SendsTotal, (OtpMetrics.ResultTag, OtpMetrics.NotAccepted),
            (OtpMetrics.ChannelTag, "whatsapp")));
        Assert.Equal(1, metrics.Sum(OtpMetrics.VerifiesTotal, (OtpMetrics.ResultTag, IdentityErrors.OtpExpired),
            (OtpMetrics.ChannelTag, "sms")));
        Assert.Equal(1, metrics.Sum(OtpMetrics.VerifiesTotal, (OtpMetrics.ResultTag, IdentityErrors.OtpInvalid),
            (OtpMetrics.ChannelTag, OtpMetrics.UnknownChannel)));
        Assert.All(metrics.All(OtpMetrics.SendsTotal).Concat(metrics.All(OtpMetrics.VerifiesTotal)),
            measurement => Assert.Equal(["result", "channel"], measurement.Tags.Keys));
    }

    [Fact]
    public void Refused_contact_reveals_start_at_zero_and_carry_no_label()
    {
        new GrievanceMetrics(metrics.Factory).RecordRevealRefused();

        var reveals = metrics.All(GrievanceMetrics.ContactRevealsRefused);
        Assert.Equal([0d, 1d], reveals.Select(measurement => measurement.Value));
        Assert.All(reveals, measurement => Assert.Empty(measurement.Tags));
    }

    [Fact]
    public void Readiness_reports_the_checks_still_pending()
    {
        // From ST-084: a replica stuck at "starting" shows above 0 until every check is ready.
        var vocabulary = new Check(isReady: false);
        _ = new ReadinessMetrics(metrics.Factory, [vocabulary, new Check(isReady: true)]);

        var starting = metrics.Observe(ReadinessMetrics.PendingChecks);
        vocabulary.IsReady = true;

        Assert.Equal([1d], starting.Select(measurement => measurement.Value));
        Assert.Equal([0d], metrics.Observe(ReadinessMetrics.PendingChecks).Select(measurement => measurement.Value));
    }

    [Fact]
    public async Task Instruments_registered_for_start_exist_once_the_host_has_started()
    {
        // Lazily made singletons would make their counters at first use, so a refusal alert would miss the first.
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddInstrumentsAtStart<GrievanceMetrics>();
        using var host = builder.Build();
        using var capture = new MetricCapture(host.Services.GetRequiredService<IMeterFactory>());

        Assert.Empty(capture.All(GrievanceMetrics.ContactRevealsRefused));
        await host.StartAsync();
        await host.StopAsync();

        Assert.Equal([0d],
            capture.All(GrievanceMetrics.ContactRevealsRefused).Select(measurement => measurement.Value));
    }

    private sealed class Check(bool isReady) : IReadinessCheck
    {
        public string Name => "test";

        public bool IsReady { get; set; } = isReady;
    }
}
