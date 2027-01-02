using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §4; security review S-5, architect review A-5): each column that names a person, or holds a contact,
/// an address or their own words, is in a part of the file they download, or has its reason here. A new column fails
/// until someone decides, so the file can't fall behind the database in silence.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PersonalDataCoverageTests(PostgresFixture database)
{
    private static readonly string[] Sections =
        ["account", "searches", "claims", "businesses", "offers", "uploads", "grievances", "activity"];

    private const string StaffsOwn = "who of our staff did something, or their private note (DEC-092 item 2)";
    private const string WhoOfTheBusiness =
        "who of a business changed something: the file has what the business holds, not who did it";
    private const string Secret = "a hash or a secret, of no use to the person and a risk in a file";
    private const string ShortLived =
        "a record against misuse or a passing copy of an answer; it says nothing more about the person";
    private const string KeptWithoutThePerson =
        "a report of wrong information: kept without the account, under a key that matches nothing else (DEC-093)";
    private const string NotAPerson = "names a thing, a time or a check of ours, not a person";
    private const string TheFileItself = "it is the file itself, and whose it is";

    private static readonly Dictionary<string, string> InFileOrWhyNot =
        new (string Table, string Columns, string Where)[]
    {
        ("admin.audit_events", "actor_id user_agent", "activity"),
        ("catalog.offers", "description description_kn", "offers"),
        ("engagement.search_history", "query_text user_id", "searches"),
        ("engagement.search_history_settings", "user_id", "searches"),
        ("identity.consents", "user_id", "account"),
        ("identity.deletion_requests", "user_id", "account"),
        ("identity.role_assignments", "user_id", "account"),
        ("identity.sessions", "device_id user_agent user_id", "account"),
        ("identity.users", "display_name phone_e164 phone_verified_at", "account"),
        ("media.media_assets", "owner_user_id size_bytes", "uploads"),
        ("provider.branch_contact_changes", "previous_phones", "businesses"),
        ("provider.branch_contacts", "value", "businesses"),
        ("provider.branch_live_status", "note", "businesses"),
        ("provider.branch_private_addresses", "address_ciphertext point_ciphertext", "businesses"),
        ("provider.branch_special_hours", "note", "businesses"),
        ("provider.branches",
            "pending_public_address_text pending_public_point"
            + " private_address_id public_address_text public_point", "businesses"),
        ("provider.businesses",
            "created_by description display_name display_name_kn"
            + " legal_name pending_display_name pending_display_name_kn previous_display_name previous_display_name_kn",
            "businesses"),
        ("provider.claim_appeals", "appellant_user_id decision_note reason", "claims"),
        ("provider.claim_evidence", "reference_ciphertext", "claims"),
        ("provider.claim_listing_drafts", "description display_name", "claims"),
        ("provider.claim_responses", "note responder_user_id", "claims"),
        ("provider.claims", "claimant_user_id decision_note note", "claims"),
        ("support.grievances", "contact_email_enc contact_phone_enc description_enc outcome_note_enc user_id",
            "grievances"),
        ("admin.audit_events", "reason_text", StaffsOwn),
        ("identity.role_assignments", "granted_by revoked_by", StaffsOwn),
        ("identity.staff_user_lookups", "found_user_id staff_user_id", StaffsOwn),
        ("provider.claim_appeals", "decided_by", StaffsOwn),
        ("provider.claim_evidence", "reviewed_by", StaffsOwn),
        ("provider.claims", "decided_by", StaffsOwn),
        ("provider.evidence_views", "staff_user_id", StaffsOwn),
        ("provider.verification_case_notes", "author_user_id note", StaffsOwn),
        ("provider.verification_cases", "assigned_to escalated_by linked_by", StaffsOwn),
        ("support.grievance_contact_reveals", "staff_user_id", StaffsOwn),
        ("support.grievance_history", "actor_user_id", StaffsOwn),
        ("support.grievances", "assigned_to", StaffsOwn),
        ("platform.dead_letters", "replayed_by", StaffsOwn),
        ("catalog.offer_price_history", "actor_user_id", WhoOfTheBusiness),
        ("catalog.offer_service_confirmations", "actor_user_id", WhoOfTheBusiness),
        ("catalog.offer_stock_confirmations", "actor_user_id", WhoOfTheBusiness),
        ("catalog.offers", "created_by removed_by updated_by", WhoOfTheBusiness),
        ("provider.branch_contact_changes", "actor_user_id", WhoOfTheBusiness),
        ("provider.branch_live_status", "set_by", WhoOfTheBusiness),
        ("provider.branch_location_changes", "actor_user_id", WhoOfTheBusiness),
        ("provider.business_status_history", "actor_user_id", WhoOfTheBusiness),
        ("provider.businesses", "name_review_requested_by website_asked_by", WhoOfTheBusiness),
        ("provider.claim_status_history", "actor_user_id", WhoOfTheBusiness),
        ("provider.live_status_history", "set_by", WhoOfTheBusiness),
        ("platform.outbox_events", "actor_user_id", WhoOfTheBusiness),
        ("media.media_assets", "rights_attested_by", WhoOfTheBusiness),
        ("admin.audit_events", "ip_hash", Secret),
        ("identity.sessions", "access_token_hash ip_hash refresh_token_hash", Secret),
        ("identity.staff_enrolment_codes", "code_hash user_id", Secret),
        ("identity.staff_factors", "secret_ciphertext user_id", Secret),
        ("identity.step_up_grants", "token_hash", Secret),
        ("support.grievances", "contact_email_hash contact_phone_hash device_key ip_key", Secret),
        ("identity.otp_challenges", "code_hash device_id ip_hash phone_e164", ShortLived),
        ("platform.idempotency_keys", "request_hash scope", ShortLived),
        ("platform.rate_limit_buckets", "bucket_key", ShortLived),
        ("provider.geocode_request_counts", "user_id", ShortLived),
        ("support.grievance_lookup_failures", "contact_hash ip_key", ShortLived),
        ("trust.report_attempts", "device_key network_key", KeptWithoutThePerson),
        ("trust.report_case_events", "note_enc", StaffsOwn),
        ("trust.report_cases", "is_asked_by_staff reason", NotAPerson),
        ("provider.starter_removals", "map_id_hash name_place_hashes", NotAPerson),
        ("trust.reports", "details_enc network_key reporter_key", KeptWithoutThePerson),
        ("catalog.catalog_items", "identity_key", NotAPerson),
        ("search.search_documents", "identity_key public_point", NotAPerson),
        ("media.media_assets", "original_object_key", NotAPerson),
        ("platform.jobs", "dedup_key locked_by", NotAPerson),
        ("platform.privacy_canary_session", "refresh_token_enc", NotAPerson),
        ("provider.branches", "contact_review_reason contact_review_since", NotAPerson),
        ("support.grievances", "acknowledge_by outcome_note_key_version resolve_by", NotAPerson),
        ("identity.data_exports", "content_ciphertext user_id", TheFileItself),
    }.SelectMany(entry => entry.Columns.Split(' ').Select(column => ($"{entry.Table}.{column}", entry.Where)))
        .ToDictionary(entry => entry.Item1, entry => entry.Item2);

    [Fact]
    public async Task Every_column_about_a_person_is_in_the_file_or_says_why_not()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var columns = (await connection.QueryAsync<string>("""
            SELECT concat_ws('.', schema.nspname, tab.relname, col.attname)
            FROM pg_attribute col
            JOIN pg_class tab ON tab.oid = col.attrelid
            JOIN pg_namespace schema ON schema.oid = tab.relnamespace
            WHERE tab.relkind IN ('r', 'p') AND NOT tab.relispartition AND col.attnum > 0 AND NOT col.attisdropped
              AND schema.nspname NOT IN ('pg_catalog', 'information_schema', 'public', 'taxonomy',
                                         'tiger', 'topology')
              AND col.attname ~ ('(user_id|_by|actor_id|assigned_to|phone|email|contact|address|_enc|ciphertext|_hash'
                || '|^ip_|_key$|^scope$|device|user_agent|display_name|legal_name|note|query_text|description'
                || '|reason_text|^reason$|^value$|_point$)')
            ORDER BY 1
            """)).ToList();

        Assert.Empty(columns.Except(InFileOrWhyNot.Keys));
        Assert.Empty(InFileOrWhyNot.Keys.Except(columns)); // a dropped column leaves this list too
        // A section's name, or a reason in words.
        Assert.All(InFileOrWhyNot.Values, value => Assert.True(Sections.Contains(value) || value.Contains(' '), value));
    }
}
