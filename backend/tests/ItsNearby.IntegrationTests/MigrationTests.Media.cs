using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>BUG-078: what migration 0089 makes of the files that are there before it.</summary>
public sealed partial class MigrationTests
{
    [Fact]
    public async Task Files_deleted_before_0089_are_swept_once_more_and_kept_ones_are_not()
    {
        await WithOwnMigrationsAsync(async (connectionString, directory) =>
        {
            foreach (var path in Directory.GetFiles(PostgresFixture.MigrationsDirectory, "*.sql")
                         .Where(path => string.CompareOrdinal(Path.GetFileName(path), "0089") < 0))
                File.Copy(path, Path.Combine(directory.FullName, Path.GetFileName(path)));
            await using var dataSource = NpgsqlDataSource.Create(connectionString);
            await new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(directory.FullName);
            await using var connection = await dataSource.OpenConnectionAsync();
            await connection.ExecuteAsync("""
                INSERT INTO media.media_assets (id, owner_type, purpose, original_object_key, bucket, mime_type,
                  size_bytes, rights, processing_status, deleted_at, upload_key_swept_at)
                SELECT gen_random_uuid(), 'USER', 'CLAIM_EVIDENCE', name, 'EVIDENCE', 'image/jpeg', 1, 'OWNER_ATTESTED',
                       'READY', deleted_at::timestamptz, '2026-02-02Z'
                FROM (VALUES ('deleted', '2026-03-03Z'), ('kept', NULL)) seeded(name, deleted_at)
                """);

            await MigrateAsync(dataSource);

            Assert.Equal(["deleted"], await connection.QueryAsync<string>(
                "SELECT original_object_key FROM media.media_assets WHERE upload_key_swept_at IS NULL"));
        });
    }
}
