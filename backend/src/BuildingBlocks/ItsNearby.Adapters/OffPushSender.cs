namespace ItsNearby.Adapters;

/// <summary>
/// Push switched off (<c>Adapters:Push:Provider = "Off"</c>, ST-094): nothing is sent and nothing is accepted. R0 has
/// no push (ST-302), and Production refuses a fake (ARC-06.3).
/// </summary>
public sealed class OffPushSender : IPushSender
{
    public const string ProviderName = "Off";

    private static readonly SendResult NotSent = new("", Accepted: false);

    public Task<SendResult> SendAsync(string deviceToken, string platform, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct) => Task.FromResult(NotSent);
}
