using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Support;
using ItsNearby.Modules.Trust;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;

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
        search.RecordZeros();
        search.RecordSkipped(BestEffortWork.ZeroResultCount);
        search.RecordProbeFallback();
        search.RecordRefused();
        search.RecordUnreadQuery();

        Assert.Equal(BestEffortWork.All, metrics.All(SearchMetrics.BestEffortSkipped)
            .Where(measurement => measurement.Value == 0).Select(measurement => measurement.Tags["work"]));
        Assert.Equal(1, metrics.Sum(SearchMetrics.BestEffortSkipped,
            (SearchMetrics.WorkTag, BestEffortWork.ZeroResultCount)));
        Assert.Equal((1, 1), (metrics.Sum(SearchMetrics.ProbeFallbacks), metrics.Sum(SearchMetrics.Refused)));
        Assert.Equal([0d, 1d], metrics.All(SearchMetrics.Refused).Select(measurement => measurement.Value));
        Assert.Equal([0d, 1d],
            metrics.All(SearchMetrics.InterpretationFailures).Select(measurement => measurement.Value));
    }

    [Fact]
    public void The_exact_model_counter_starts_at_zero_for_every_outcome_and_key_count()
    {
        // ST-060 design §23.14 item 8 (R2-5): the keys label takes only 1, 2 and 3_or_more, however many keys ran.
        var search = new SearchMetrics(metrics.Factory);
        search.RecordZeros();
        search.RecordExactModel(isHit: true, keyCount: 2);
        search.RecordExactModel(isHit: false, keyCount: 10);

        Assert.Equal(["hit/1", "hit/2", "hit/3_or_more", "miss/1", "miss/2", "miss/3_or_more"],
            metrics.All(SearchMetrics.ExactModels).Where(measurement => measurement.Value == 0)
                .Select(measurement => $"{measurement.Tags["outcome"]}/{measurement.Tags["keys"]}"));
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels,
            (SearchMetrics.OutcomeTag, SearchMetrics.Hit), (SearchMetrics.KeysTag, "2")));
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels,
            (SearchMetrics.OutcomeTag, SearchMetrics.Miss), (SearchMetrics.KeysTag, "3_or_more")));
    }

    [Fact]
    public void The_second_look_counter_starts_at_zero_for_every_outcome() // DEC-110
    {
        var search = new SearchMetrics(metrics.Factory);
        search.RecordZeros();
        search.RecordSecondLook(SearchMetrics.Late);

        Assert.Equal(["hit 0", "miss 0", "late 0", "late 1"], metrics.All(SearchMetrics.SecondLooks)
            .Select(measurement => $"{measurement.Tags["outcome"]} {measurement.Value}"));
    }

    [Fact]
    public void A_search_without_a_key_is_not_an_exact_model_search_to_count()
    {
        var search = new SearchMetrics(metrics.Factory);

        Assert.Throws<ArgumentOutOfRangeException>(() => search.RecordExactModel(isHit: false, keyCount: 0));
    }

    [Fact]
    public void Otp_counters_are_labelled_by_result_and_lower_case_channel_and_never_by_phone()
    {
        var otp = new OtpMetrics(metrics.Factory);
        otp.RecordZeros();
        otp.RecordSend(OtpMetrics.NotAccepted, OtpChannels.WhatsApp);
        otp.RecordVerify(IdentityErrors.OtpExpired, OtpChannels.Sms);
        otp.RecordCapRefusal(OtpChannels.WhatsApp);
        otp.RecordVerify(IdentityErrors.OtpInvalid, channel: null);

        // Every send result exists at 0 per channel, for the success rate and the spend alert.
        Assert.Equal(6, metrics.All(OtpMetrics.SendsTotal).Count(measurement => measurement.Value == 0));
        Assert.Equal(2, metrics.All(OtpMetrics.RefusedTotal).Count(measurement => measurement.Value == 0));
        Assert.Equal(1, metrics.Sum(OtpMetrics.RefusedTotal, (OtpMetrics.ReasonTag, OtpMetrics.DailyCap),
            (OtpMetrics.ChannelTag, "whatsapp")));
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
        var grievances = new GrievanceMetrics(metrics.Factory);
        grievances.RecordZeros();
        grievances.RecordRevealRefused();

        var reveals = metrics.All(GrievanceMetrics.ContactRevealsRefused);
        Assert.Equal([0d, 1d], reveals.Select(measurement => measurement.Value));
        Assert.All(reveals, measurement => Assert.Empty(measurement.Tags));
    }

    [Fact]
    public void Refused_reports_start_at_zero_for_each_limit()
    {
        // ST-071: an increase from nothing is one the alert on "everyone" can see.
        var reports = new ReportMetrics(metrics.Factory);
        reports.RecordZeros();
        reports.RecordRefused("everyone");

        var refused = metrics.All(ReportMetrics.ReportsRefused);
        Assert.Equal(["device 0", "network 0", "everyone 0", "branch 0", "everyone 1"],
            refused.Select(measurement => $"{measurement.Tags["limit"]} {measurement.Value}"));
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

    [Fact]
    public async Task The_zeros_reach_the_exporter_because_they_are_written_after_the_provider_starts()
    {
        // Found in slice 3 against the local Prometheus: zeros written while the hosted services were built came
        // before the OpenTelemetry provider listened, and were lost. Broken check: zeros back in the constructor.
        var exported = new List<Metric>();
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddOpenTelemetry().WithMetrics(meters => meters.AddMeter(GrievanceMetrics.MeterName)
            .AddInMemoryExporter(exported));
        builder.Services.AddInstrumentsAtStart<GrievanceMetrics>();
        using var host = builder.Build();

        await host.StartAsync();
        host.Services.GetRequiredService<MeterProvider>().ForceFlush();
        await host.StopAsync();

        var reveals = Assert.Single(exported, metric => metric.Name == GrievanceMetrics.ContactRevealsRefused);
        var points = new List<long>();
        foreach (ref readonly var point in reveals.GetMetricPoints()) points.Add(point.GetSumLong());
        Assert.Equal([0L], points);
    }

    [Theory]
    [InlineData("succeeded", "succeeded")]
    [InlineData("adapters.ip-database-refresh", "adapters.ip-database-refresh")]
    [InlineData("1d", "1d")]
    [InlineData("9845012345", MetricTags.Refused)]
    [InlineData("0190a0b0-1c2d-7e3f-8a4b-5c6d7e8f9a0b", MetricTags.Refused)]
    [InlineData("12.971234", MetricTags.Refused)]
    [InlineData("Ravi Kumar", MetricTags.Refused)]
    [InlineData("", MetricTags.Refused)]
    public void A_label_holds_a_word_from_code_and_anything_else_is_refused(string value, string label)
    {
        // S-19: a net under the rule that label values come only from constants and fixed sets.
        Assert.Equal(label, MetricTags.Of("type", value).Value);
    }

    [Fact]
    public void A_label_longer_than_a_word_from_code_is_refused() =>
        Assert.Equal(MetricTags.Refused, MetricTags.Of("type", new string('a', 65)).Value);

    private sealed class Check(bool isReady) : IReadinessCheck
    {
        public string Name => "test";

        public bool IsReady { get; set; } = isReady;
    }
}
