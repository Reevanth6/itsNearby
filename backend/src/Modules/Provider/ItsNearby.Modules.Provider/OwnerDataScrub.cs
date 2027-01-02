using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// AC-ID-05.a (BUG-032 design §4): what a business still holds of an owner whose account is gone. Used for a business
/// that lost its last owner and for the drafts an account leaves behind, on every branch, archived ones too. Nothing
/// says whether a number is the person's own or the shop's, so every contact goes (V2-LIF-02.2), and so does the
/// website, which may be their own page on another site (ST-121 design §6). A rename or a location that waits for staff
/// goes too: a reclaim would bring it back to the staff lists.
/// The caller holds the business rows, and has made them UNMANAGED or archived first: only then may the numbers in
/// the change history be emptied (migration 0072).
/// </summary>
public static class OwnerDataScrub
{
    private const string ScrubSql = """
        UPDATE provider.businesses
        SET legal_name = NULL,
            previous_display_name = NULL, previous_display_name_kn = NULL, previous_name_replaced_at = NULL,
            pending_display_name = NULL, pending_display_name_kn = NULL, name_review_since = NULL,
            name_review_requested_by = NULL,
            website_url = NULL, approved_website_url = NULL, website_asked_at = NULL, website_asked_by = NULL,
            previous_website_url = NULL, previous_website_ended_at = NULL
        WHERE id = ANY(@ids);

        UPDATE provider.branches
        SET location_review_reason = NULL, location_review_since = NULL,
            contact_review_reason = NULL, contact_review_since = NULL,
            pending_public_point = NULL, pending_public_address_text = NULL, pending_location_source = NULL,
            pending_location_accuracy_m = NULL, pending_locality_id = NULL, pending_pincode = NULL,
            -- The place of a branch that was never public (ck_point_by_type lets these two states have none).
            public_point =
              CASE WHEN published_at IS NULL AND status IN ('DRAFT', 'ARCHIVED') THEN NULL ELSE public_point END,
            public_address_text =
              CASE WHEN published_at IS NULL AND status IN ('DRAFT', 'ARCHIVED') THEN NULL
                   ELSE public_address_text END
        WHERE business_id = ANY(@ids);

        UPDATE provider.branch_special_hours SET note = NULL
        WHERE note IS NOT NULL AND branch_id IN (SELECT id FROM provider.branches WHERE business_id = ANY(@ids));

        -- BUG-100: the words found are parts of the owner's texts; the codes of the record stay.
        UPDATE provider.text_holds SET words_found = '{}'
        WHERE business_id = ANY(@ids) AND words_found <> '{}';

        WITH removed AS (
          DELETE FROM provider.branch_contacts
          WHERE branch_id IN (SELECT id FROM provider.branches WHERE business_id = ANY(@ids)) RETURNING 1)
        SELECT count(*)::int FROM removed;

        WITH removed AS (
          DELETE FROM provider.branch_private_addresses
          WHERE branch_id IN (SELECT id FROM provider.branches WHERE business_id = ANY(@ids)) RETURNING 1)
        SELECT count(*)::int FROM removed;

        WITH emptied AS (
          UPDATE provider.branch_contact_changes SET previous_phones = '{}'
          WHERE cardinality(previous_phones) > 0
            AND branch_id IN (SELECT id FROM provider.branches WHERE business_id = ANY(@ids)) RETURNING 1)
        SELECT count(*)::int FROM emptied;
        """;

    public static async Task<ScrubbedCounts> ApplyAsync(EventDelivery delivery, IReadOnlyCollection<Guid> businessIds,
        CancellationToken ct)
    {
        if (businessIds.Count == 0) return new ScrubbedCounts(0, 0, 0);
        using var results = await delivery.Connection.QueryMultipleAsync(new CommandDefinition(ScrubSql,
            new { ids = businessIds.ToArray() }, delivery.Transaction, cancellationToken: ct));
        return new ScrubbedCounts(await results.ReadSingleAsync<int>(), await results.ReadSingleAsync<int>(),
            await results.ReadSingleAsync<int>());
    }
}

/// <summary>How many rows the scrub took, for the audit row; never a value (OPS-01.1).</summary>
public sealed record ScrubbedCounts(int Contacts, int PrivateAddresses, int PhoneHistories);
