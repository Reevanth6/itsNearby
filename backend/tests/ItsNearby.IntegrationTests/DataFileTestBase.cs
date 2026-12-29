using System.Text.Json;
using ItsNearby.Infrastructure;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-115 slice 1b: a person's file, built as the worker's job builds it.</summary>
public abstract class DataFileTestBase(PostgresFixture database) : OfferApiTestBase(database)
{
    protected const string OwnersNumber = "+919812345601";
    protected const string EarlierNumber = "+919812345602";

    /// <summary>The file as text, for what it must not hold anywhere.</summary>
    private protected async Task<string> FileTextAsync(ProviderApiTestHost host, Guid userId)
    {
        await using var jobs = new IdentityJobs(host.Auth);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        return await jobs.Files.BuildAsync(new PersonalDataReader(connection, transaction, userId),
            DateTimeOffset.UtcNow, CancellationToken.None);
    }

    private protected async Task<JsonElement> FileAsync(ProviderApiTestHost host, Guid userId) =>
        JsonDocument.Parse(await FileTextAsync(host, userId)).RootElement;

    /// <summary>
    /// What a business may hold of a person: a legal name, an earlier and a waiting name, numbers now and before, a
    /// note on a day off and on a live status.
    /// </summary>
    private protected Task FillAsync(Guid businessId, Guid branchId, Guid setBy) => ExecuteAsync("""
        UPDATE provider.businesses
        SET legal_name = 'Ravi Kumar Traders', previous_display_name = 'Ravi and Sons',
            previous_name_replaced_at = now(), pending_display_name = 'Ravi Home Repairs',
            name_review_since = now(), name_review_requested_by = @setBy,
            website_url = 'https://new.example.in', website_asked_at = now(), website_asked_by = @setBy,
            approved_website_url = 'https://ravi.example.in', previous_website_url = 'https://old.example.in',
            previous_website_ended_at = now()
        WHERE id = @businessId;
        INSERT INTO provider.branch_contacts (id, branch_id, kind, value, is_public, source)
        VALUES (gen_random_uuid(), @branchId, 'PHONE', @OwnersNumber, false, 'PROVIDER');
        INSERT INTO provider.branch_contact_changes (id, branch_id, previous_phones, actor_user_id)
        VALUES (gen_random_uuid(), @branchId, ARRAY[@EarlierNumber], @setBy);
        INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind, note)
        VALUES (gen_random_uuid(), @branchId, '2026-12-30', '2026-12-31', 'CLOSED',
          'Closed for my daughter''s wedding');
        INSERT INTO provider.branch_live_status (branch_id, status, set_by, expires_at, note)
        VALUES (@branchId, 'BUSY', @setBy, now() + interval '2 hours', 'At a customer in Jayanagar');
        """, new { businessId, branchId, setBy, OwnersNumber, EarlierNumber });

    protected static JsonElement Only(JsonElement list) => Assert.Single(list.EnumerateArray());

    protected static string? Text(JsonElement of, string name) => of.GetProperty(name).GetString();
}
