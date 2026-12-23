using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// OTP sends and code checks (ST-082 design §5, §6: the OTP gateway alert, success under 80 %, and the spend alert,
/// sends over 3× the hourly baseline). The vendor bills each accepted message, so the spend is
/// <c>otp_sends_total{result="accepted"}</c> times the per-message price, which lives with the vendor contract, not
/// here. Labels are the result and the channel, never the phone.
/// </summary>
public sealed class OtpMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.Identity";
    public const string SendsTotal = "otp_sends_total";
    public const string VerifiesTotal = "otp_verifies_total";
    public const string RefusedTotal = "otp_sends_refused_total";
    public const string ReasonTag = "reason";

    /// <summary>Not sent: the day's codes are used up (ADR-07, ST-094).</summary>
    public const string DailyCap = "daily_cap";

    public const string ResultTag = "result";
    public const string ChannelTag = "channel";

    /// <summary>The provider took the message.</summary>
    public const string Accepted = "accepted";

    /// <summary>The provider answered and did not take it.</summary>
    public const string NotAccepted = "not_accepted";

    /// <summary>No answer: the provider failed or the send timed out.</summary>
    public const string Failed = "failed";

    public const string Verified = "verified";

    /// <summary>The channel of a check whose challenge wasn't found.</summary>
    public const string UnknownChannel = "unknown";

    private readonly Counter<long> _sends;
    private readonly Counter<long> _verifies;
    private readonly Counter<long> _refused;

    public OtpMetrics(IMeterFactory meters)
    {
        var meter = meters.Create(MeterName);
        _sends = meter.CreateCounter<long>(SendsTotal, "{message}", "OTP sends, by result and channel.");
        _verifies = meter.CreateCounter<long>(VerifiesTotal, "{check}",
            "OTP code checks (sign-in and step-up), by result and channel.");
        _refused = meter.CreateCounter<long>(RefusedTotal, "{message}",
            "OTP sends refused before the provider was asked, by reason and channel.");
    }

    /// <summary>
    /// Every send result starts at 0 per channel, so a rule on the first increase of any of them sees it.
    /// </summary>
    public void RecordZeros()
    {
        foreach (var channel in OtpChannels.All)
        {
            foreach (var result in (string[])[Accepted, NotAccepted, Failed])
                _sends.Add(0, TagsOf(result, channel));
            _refused.Add(0, CapTagsOf(channel));
        }
    }

    /// <summary>
    /// Kept apart from <see cref="SendsTotal"/>, whose accepted share is the gateway's health: the cap says nothing
    /// about it.
    /// </summary>
    public void RecordCapRefusal(string channel) => _refused.Add(1, CapTagsOf(channel));

    public void RecordSend(string result, string channel) => _sends.Add(1, TagsOf(result, channel));

    /// <summary>A check's result is <see cref="Verified"/> or the error code it answered with.</summary>
    public void RecordVerify(string result, string? channel) =>
        _verifies.Add(1, TagsOf(result, channel ?? UnknownChannel));

    private static ReadOnlySpan<KeyValuePair<string, object?>> TagsOf(string result, string channel) =>
        new[] { MetricTags.Of(ResultTag, result), MetricTags.Of(ChannelTag, channel.ToLowerInvariant()) };

    private static ReadOnlySpan<KeyValuePair<string, object?>> CapTagsOf(string channel) =>
        new[] { MetricTags.Of(ReasonTag, DailyCap), MetricTags.Of(ChannelTag, channel.ToLowerInvariant()) };
}
