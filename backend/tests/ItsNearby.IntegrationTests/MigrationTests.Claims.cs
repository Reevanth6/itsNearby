using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-116: what migrations 0079 and 0080 make of the rows that are there before them.</summary>
public sealed partial class MigrationTests
{
    [Fact]
    public async Task Claims_closed_before_0079_get_their_closing_time_and_0080_deletes_clear_data_files()
    {
        await WithOwnMigrationsAsync(async (connectionString, directory) =>
        {
            foreach (var path in Directory.GetFiles(PostgresFixture.MigrationsDirectory, "*.sql")
                         .Where(path => string.CompareOrdinal(Path.GetFileName(path), "0079") < 0))
                File.Copy(path, Path.Combine(directory.FullName, Path.GetFileName(path)));
            await using var dataSource = NpgsqlDataSource.Create(connectionString);
            await new SqlMigrator(dataSource, NullLogger<SqlMigrator>.Instance).MigrateAsync(directory.FullName);
            await using var connection = await dataSource.OpenConnectionAsync();
            await connection.ExecuteAsync("""
                INSERT INTO provider.claims (id, third_party_place_id, claimant_user_id, claim_type, relationship,
                  status, decision_reason_code, decided_at, updated_at)
                SELECT gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'CLAIM_EXISTING', 'OWNER', status, name,
                       decided_at::timestamptz, '2026-03-03Z'
                FROM (VALUES ('history', 'REJECTED', '2026-02-02Z'), ('decided', 'APPROVED', '2026-02-02Z'),
                             ('neither', 'WITHDRAWN', NULL), ('open', 'IN_REVIEW', NULL))
                     seeded(name, status, decided_at);
                INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, occurred_at)
                SELECT gen_random_uuid(), id, 'IN_REVIEW', 'REJECTED', moved.at::timestamptz
                FROM provider.claims, (VALUES ('2026-01-01Z'), ('2026-01-05Z')) moved(at)
                WHERE decision_reason_code = 'history';
                INSERT INTO identity.users (id, phone_e164)
                VALUES (gen_random_uuid(), '+919812345601'), (gen_random_uuid(), '+919812345602');
                INSERT INTO identity.deletion_requests (id, user_id, kind, status)
                SELECT gen_random_uuid(), id, 'DATA_EXPORT', 'COMPLETED' FROM identity.users;
                INSERT INTO identity.data_exports (request_id, user_id, content, content_ciphertext, key_version,
                  expires_at)
                SELECT request.id, person.id, CASE WHEN person.isClear THEN '{}'::jsonb END,
                       CASE WHEN NOT person.isClear THEN '\x00'::bytea END, CASE WHEN NOT person.isClear THEN 1 END,
                       now() + interval '7 days'
                FROM (SELECT id, phone_e164 = '+919812345601' AS isClear FROM identity.users) person
                JOIN identity.deletion_requests request ON request.user_id = person.id;
                """);

            await MigrateAsync(dataSource);

            Assert.Equal(
                [("decided", "2026-02-02"), ("history", "2026-01-05"), ("neither", "2026-03-03"), ("open", null)],
                await connection.QueryAsync<(string, string?)>("""
                    SELECT decision_reason_code, to_char(closed_at AT TIME ZONE 'UTC', 'YYYY-MM-DD')
                    FROM provider.claims ORDER BY decision_reason_code
                    """));
            // The backfill is not an edit of anybody's claim.
            Assert.Equal(4, await connection.ExecuteScalarAsync<int>(
                "SELECT count(*) FROM provider.claims WHERE version = 1 AND updated_at = '2026-03-03Z'"));
            Assert.Equal(["+919812345602"], await connection.QueryAsync<string>("""
                SELECT person.phone_e164 FROM identity.data_exports file
                JOIN identity.users person ON person.id = file.user_id
                """));
        });
    }
}
