using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Identity;

public sealed record OtpMessage(Guid ChallengeId, string Phone, string Code, string Locale, string Channel);

/// <summary>
/// Sends the code through the OTP adapter and records the outcome on the challenge (ARC-06, 01 §1.2).
/// No database connection is held during the provider call, so a slow provider can't exhaust the pool.
/// A send that fails or times out marks the challenge SEND_FAILED; a later successful resend makes it
/// PENDING again (SEND_FAILED → resend → SENT).
/// </summary>
public sealed class OtpDispatch(IOtpSender sender, IDbConnectionFactory database, OtpOptions options,
    OtpMetrics metrics, ILogger<OtpDispatch> logger)
{
    /// <summary>The <c>external_calls_total</c> adapter label of the OTP sender (ARC-06.1).</summary>
    public const string AdapterName = "otp";

    // TODO(R0, ST-010 follow-up with the real vendor, ARC-06.1): retry and a circuit breaker belong in a resilience
    // decorator in ItsNearby.Adapters; external_calls_total is counted here until then (ST-082).

    public async Task<bool> SendAsync(OtpMessage message, CancellationToken ct)
    {
        var result = await TrySendAsync(message, ct);
        var isSent = result is { Accepted: true };
        metrics.RecordSend(result is null ? OtpMetrics.Failed : isSent ? OtpMetrics.Accepted : OtpMetrics.NotAccepted,
            message.Channel);
        await using var connection = await database.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.otp_challenges
            SET status = CASE WHEN @isSent THEN @pending ELSE @sendFailed END,
                provider_message_id = coalesce(@providerMessageId, provider_message_id)
            WHERE id = @challengeId AND status IN (@pending, @sendFailed)
            """, new
        {
            isSent,
            providerMessageId = result?.ProviderMessageId,
            challengeId = message.ChallengeId,
            pending = OtpStatus.Pending,
            sendFailed = OtpStatus.SendFailed
        }, cancellationToken: ct));
        return isSent;
    }

    /// <summary>The provider's answer, or null when it failed or timed out.</summary>
    private async Task<SendResult?> TrySendAsync(OtpMessage message, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.SendTimeoutSeconds));
        try
        {
            var answer = await sender.SendAsync(message.Phone, message.Code, message.Locale,
                Enum.Parse<OtpChannel>(message.Channel, ignoreCase: true), timeout.Token);
            ExternalCallMetrics.Record(AdapterName, ExternalCallOutcomes.Success);
            return answer;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            ExternalCallMetrics.Record(AdapterName, exception is OperationCanceledException
                ? ExternalCallOutcomes.Timeout
                : ExternalCallOutcomes.Failure);
            // Provider error or our timeout; a cancelled request is not swallowed. Never log the code, and
            // only the masked phone (ARC-06.4, ARC-09.1); the vendor's error by its status only, as its text can
            // quote the number or the message (ST-082, security review S-3).
            logger.LogWarning("OTP send failed for {MaskedPhone}: {Failure}", PhoneNumbers.Mask(message.Phone),
                VendorFailures.Describe(exception));
            return null;
        }
    }
}
