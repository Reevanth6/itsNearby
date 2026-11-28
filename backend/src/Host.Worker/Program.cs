using ItsNearby.SharedKernel;
using ItsNearby.Worker;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddSingleton<IIdGenerator, UuidV7Generator>();

// TODO(R0, ST-030): register module event handlers (IIntegrationEventHandler) here, starting with the search indexer.
// Before the first handler, add per-consumer job fan-out (ARC-04.5) so one slow consumer cannot hold the batch.

builder.Services.AddHostedService<OutboxDispatcher>();

builder.Build().Run();
