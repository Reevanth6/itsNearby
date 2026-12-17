using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Infrastructure;

/// <summary>"ContactGate": how long the check of a caller who may see contacts may take (ST-041, API-21.0).</summary>
public sealed class ContactGateOptions
{
    public const string Section = "ContactGate";

    /// <summary>Past it, the answer is the guest variant (provisional).</summary>
    public int CheckTimeoutMs { get; set; } = 300;

    public void EnsureValid()
    {
        if (CheckTimeoutMs <= 0)
            throw new InvalidOperationException($"{Section}:CheckTimeoutMs must be greater than 0.");
    }
}

/// <summary>
/// Who may see a branch's contacts and Directions (ADR-12, API-21.0, ST-041): a caller who meets the default policy
/// (a live session and the required consents, DEC-006) on an endpoint open to guests. Everyone else gets the guest
/// variant: no token, an expired, invalid or revoked one, missing consents, and a check that fails or is slower than
/// <see cref="ContactGateOptions.CheckTimeoutMs"/>, which is logged. A broken check never fails an answer and never
/// shows a phone.
/// </summary>
public sealed class ContactViewers(ContactGateOptions options, ILogger<ContactViewers> logger)
{
    /// <summary>
    /// The caller's user id when they may see contacts, else null. A guest is answered without a query.
    /// </summary>
    public async Task<Guid?> ViewerOfAsync(HttpContext context)
    {
        if (SignedInUsers.IdOf(context.User) is null) return null;
        using var checkTimeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        checkTimeout.CancelAfter(options.CheckTimeoutMs);
        try
        {
            return await SignedInUsers.ConsentedIdOfAsync(context, checkTimeout.Token);
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning("Checking the caller's consents timed out; the answer shows no contacts");
            return null;
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Checking the caller's consents failed; the answer shows no contacts");
            return null;
        }
    }

    /// <summary>
    /// Security review ST-041 S-3, DEC-034: how many phones an answer showed whom, never the numbers, so a cap can be
    /// added when the counts show harvesting.
    /// </summary>
    public void RecordPhonesShown(Guid? viewer, int phoneCount)
    {
        if (viewer is { } userId && phoneCount > 0)
            logger.LogInformation("Showed {ShownCount} phones to user {UserId}", phoneCount, userId);
    }

    /// <summary>Registers the check once, whichever module asks first (Provider's profiles, Search's cards).</summary>
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(_ =>
        {
            var gate = new ContactGateOptions();
            configuration.GetSection(ContactGateOptions.Section).Bind(gate);
            gate.EnsureValid();
            return gate;
        });
        services.TryAddSingleton<ContactViewers>();
    }
}
