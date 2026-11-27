using ItsNearby.SharedKernel;
using ItsNearby.Worker;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddSingleton<IIdGenerator, UuidV7Generator>();

// Register IIntegrationEventHandler implementations from modules here (e.g. SearchIndexer, NotificationFanout):
// builder.Services.AddSingleton<IIntegrationEventHandler, SearchIndexer>();

builder.Services.AddHostedService<OutboxDispatcher>();

builder.Build().Run();
