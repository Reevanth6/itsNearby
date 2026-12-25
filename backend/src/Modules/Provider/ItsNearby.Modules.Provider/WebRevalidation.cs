using System.Globalization;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Adapters.WebRevalidation;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The web profile refresh (DEC-041, DEC-046; ST-051 design §22, §25), registered in the worker only: the API
/// publishes the events and calls nothing.
/// </summary>
public static class WebRevalidation
{
    public const string ProviderSetting = "Adapters:WebRevalidator:Provider";
    public const string FakeProvider = "Fake";

    /// <summary>
    /// The refresh jobs' own queue (design §25): while the web is down a job can take 3 attempts of 5 s, which on the
    /// default queue's single runner would hold up every other default job and event delivery.
    /// </summary>
    public const string QueueName = "web-revalidate";

    /// <summary>The worker's <c>Jobs:Queues</c> section (JobQueues), which must run <see cref="QueueName"/>.</summary>
    private const string QueuesSection = "Jobs:Queues";

    /// <summary>
    /// The consumer, its job and the adapter, together, so the consumer never queues jobs that nothing runs. The
    /// options and the secret are checked here, at startup (S-8, S-10; ARC-06.3: no fake in Production).
    /// </summary>
    public static IServiceCollection Register(IServiceCollection services, IConfiguration configuration,
        IHostEnvironment environment)
    {
        EnsureQueueRuns(configuration);
        var provider = configuration[ProviderSetting] ?? FakeProvider;
        if (provider == FakeProvider)
        {
            if (environment.IsProduction())
                throw new InvalidOperationException(
                    "Fake adapter 'WebRevalidator' is not allowed in Production (ARC-06.3).");
            services.AddSingleton<IWebRevalidator, FakeWebRevalidator>();
        }
        else if (provider == WebRevalidationOptions.ProviderName)
        {
            AddHttpRevalidator(services, configuration, environment);
        }
        else
        {
            throw new NotSupportedException($"Adapter 'WebRevalidator' provider '{provider}' is not implemented.");
        }
        return services.AddEventConsumer<WebRevalidationConsumer>().AddSingleton<IJobHandler, WebRevalidationJob>();
    }

    /// <summary>
    /// Jobs on a queue no runner serves are never leased (design §25). The worker's JobQueues reads the same section;
    /// Provider can't reference the host, so the check is here, at least one runner as JobQueues requires.
    /// </summary>
    private static void EnsureQueueRuns(IConfiguration configuration)
    {
        var concurrency = configuration[$"{QueuesSection}:{QueueName}"];
        if (!int.TryParse(concurrency, NumberStyles.Integer, CultureInfo.InvariantCulture, out var runners)
            || runners < 1)
            throw new InvalidOperationException(
                $"{QueuesSection} must run the '{QueueName}' queue with at least one runner, or the web refresh " +
                "jobs are never run.");
    }

    private static void AddHttpRevalidator(IServiceCollection services, IConfiguration configuration,
        IHostEnvironment environment)
    {
        var options = WebRevalidationOptions.From(configuration, environment.IsProduction());
        var secretName = $"{WebRevalidationOptions.Section}:{nameof(WebRevalidationOptions.Secret)}";
        SecretRules.EnsureStrong(secretName, options.Secret);
        SecretRules.EnsureNotLocalDevelopment(environment, options.Secret);
        services.AddSingleton(options).AddSingleton<IWebRevalidator, HttpWebRevalidator>();
        // The answer is empty (204); anything long is refused unread (CS-42).
        services.AddHttpClient(WebRevalidationOptions.HttpClientName,
            client => client.MaxResponseContentBufferSize = MaximumAnswerBytes);
    }

    private const int MaximumAnswerBytes = 16 * 1024;
}

/// <summary>The job's payload: the branch whose profile the web refreshes.</summary>
public sealed record WebRevalidationPayload(Guid BranchId);

/// <summary>
/// Queues one refresh job per branch in the delivery's transaction and calls nothing itself, so a slow web never holds
/// a delivery (architect §11, CS-45). No dedup key: an edit that commits while an earlier job for the branch runs gets
/// its own refresh (architect §23). <c>BranchUpdated</c>'s aggregate is the branch; <c>ProviderVerified</c>'s is the
/// business, whose badge shows on each public branch (at most <c>MaxBranchesPerBusiness</c>). ST-053 slice a2: a live
/// status (EVT-11) refreshes its branch when public, and a business's operational status (EVT-13), like a
/// verification, its public branches.
/// </summary>
public sealed class WebRevalidationConsumer(JobScheduler jobs) : IEventConsumer
{
    public const string Name = "provider-web-revalidate";

    private const string PublicBranchesOfBusinessSql = """
        SELECT id FROM provider.branches
        WHERE business_id = @businessId AND status = 'PUBLISHED' AND archived_at IS NULL
        ORDER BY id
        """;

    private const string PublicBranchSql = """
        SELECT id FROM provider.branches WHERE id = @branchId AND status = 'PUBLISHED' AND archived_at IS NULL
        """;

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } = new HashSet<string>
    {
        ProviderEvents.BranchUpdated, ProviderEvents.ProviderVerified, ProviderEvents.LiveStatusChanged,
        ProviderEvents.BusinessOperationalStatusChanged, ProviderEvents.BusinessManagementChanged
    };

    public string Queue => Jobs.DefaultQueue;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        foreach (var branchId in await BranchesToRefreshAsync(delivery, ct))
            await jobs.EnqueueAsync(delivery.Connection, delivery.Transaction,
                new NewJob(WebRevalidationJob.JobTypeName, new WebRevalidationPayload(branchId),
                    Queue: WebRevalidation.QueueName), ct);
    }

    private static async Task<IReadOnlyCollection<Guid>> BranchesToRefreshAsync(EventDelivery delivery,
        CancellationToken ct)
    {
        var changeEvent = delivery.Event;
        if (changeEvent.Type == ProviderEvents.BranchUpdated) return [changeEvent.AggregateId];
        // EVT-11 is written for a draft branch too, whose profile the web never shows.
        var query = changeEvent.Type == ProviderEvents.LiveStatusChanged
            ? new CommandDefinition(PublicBranchSql, new { branchId = changeEvent.AggregateId }, delivery.Transaction,
                cancellationToken: ct)
            : new CommandDefinition(PublicBranchesOfBusinessSql, new { businessId = changeEvent.AggregateId },
                delivery.Transaction, cancellationToken: ct);
        var branchIds = await delivery.Connection.QueryAsync<Guid>(query);
        return branchIds.AsList();
    }
}

/// <summary>
/// Calls the web for one branch. It writes nothing, so the job runner's open transaction holds no lock during the
/// call, only a pooled connection and the job's lease (design §22.3). When the web call fails (its retries spent, a
/// 401, or the circuit open) the job completes: a retry later would land after the web's 300 s cache had caught up,
/// and <c>external_calls_total</c> has counted the failure. The log names the branch and the failure's type, never
/// the secret or the URL. Any other exception is a defect, not the web's failure, and fails the job (architect
/// review of 651ff107).
/// </summary>
public sealed class WebRevalidationJob(IWebRevalidator revalidator, ILogger<WebRevalidationJob> logger) : IJobHandler
{
    public const string JobTypeName = "provider.web-revalidate";

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var branchId = job.PayloadAs<WebRevalidationPayload>().BranchId;
        try
        {
            await revalidator.RevalidateBranchAsync(branchId, ct);
        }
        catch (Exception exception) when (IsWebFailure(exception) && !ct.IsCancellationRequested)
        {
            logger.LogWarning(
                "The web did not refresh branch {BranchId}'s profile ({Failure}); its cache catches up within 300 s",
                branchId, VendorFailures.Describe(exception));
        }
    }

    /// <summary>What <see cref="ExternalCall"/> lets through when the web refuses, fails or is slow, or the
    /// circuit is open.</summary>
    private static bool IsWebFailure(Exception exception) =>
        exception is HttpRequestException or TimeoutException or ExternalCallRejectedException;
}
