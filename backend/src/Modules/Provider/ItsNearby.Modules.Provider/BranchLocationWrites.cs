using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A branch write in progress: its transaction, the branch and who is writing.</summary>
public sealed record BranchWrite(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid BranchId,
    Guid Caller);

/// <summary>
/// A checked storefront point to store. <see cref="IsPending"/>: a branch past DRAFT keeps showing its old point
/// until staff clear <see cref="ReviewReason"/> (security review ST-051 S-1; design §31, architect F1).
/// <see cref="IsChange"/>: a later move, counted toward the monthly limit (the first point isn't a change).
/// </summary>
public sealed record PlacedLocation(GeoPoint Point, PublicLocationPlan Location, string? ReviewReason, bool IsPending,
    bool IsChange, double? MetresMoved);

/// <summary>The fields a write stores besides the point: the names, and the locality and pincode they sit in.</summary>
public sealed record BranchFields(string Name, string? NameKn, Guid? LocalityId, string? Pincode);

/// <summary>
/// A write of a branch's fields and, when one is given, its checked point; for the business's events.
/// </summary>
public sealed record BranchFieldsWrite(Guid BusinessId, BranchFields Fields, PlacedLocation? Placed);

/// <summary>
/// The writes of a branch's fields and its checked storefront point (design §5, §13, §31). One UPDATE per write, so a
/// patch moves the branch's version once (architect F11). A point that waits for staff takes its locality and pincode
/// with it into the pending columns, and the public ones stay (security S-13); a point stored as public ends any
/// flag and drops whatever waited.
/// </summary>
public static class BranchLocationWrites
{
    public static async Task WriteAsync(BranchWrite write, BranchFieldsWrite change, BranchDependencies dependencies,
        CancellationToken ct)
    {
        var placed = change.Placed;
        await write.Connection.ExecuteAsync(new CommandDefinition(SqlOf(placed), new
        {
            branchId = write.BranchId,
            name = change.Fields.Name,
            nameKn = change.Fields.NameKn,
            localityId = change.Fields.LocalityId,
            pincode = change.Fields.Pincode,
            lat = placed?.Point.Lat,
            lon = placed?.Point.Lon,
            addressText = placed?.Location.AddressText,
            source = placed?.Location.Source,
            accuracy = placed?.Location.AccuracyM,
            reason = placed?.ReviewReason,
            // 01 §4.4: a GPS fix at the shop confirms the location; an address alone leaves it to confirm.
            confirmedAt = placed?.Location.Source == LocationSources.OwnerGps
                ? dependencies.Clock.UtcNow
                : (DateTimeOffset?)null
        }, write.Transaction, cancellationToken: ct));
        if (placed is null) return;
        if (placed.IsChange) await RecordChangeAsync(write, placed, dependencies.Ids, ct);
        // DEC-053 item 5: the business's owners hear of every location that waits for staff (security S-15).
        if (placed.ReviewReason is { } reason)
            await dependencies.Writers.Events.WriteAsync(write, ProviderEvents.BranchLocationFlagged,
                new BranchLocationFlaggedPayload(write.BranchId, change.BusinessId, reason), ct);
    }

    private static string SqlOf(PlacedLocation? placed) => placed switch
    {
        null => WriteFieldsSql,
        { IsPending: true } => WritePendingSql,
        _ => WritePublicSql
    };

    private const string WriteFieldsSql = """
        UPDATE provider.branches
        SET name = @name, name_kn = @nameKn, locality_id = @localityId, pincode = @pincode
        WHERE id = @branchId
        """;

    // A point found by an address is approximate, so a GPS confirmation is kept only while the source stays GPS. A
    // draft's flag keeps the time it first went up (its place in the staff list); no flag clears it.
    private const string WritePublicSql = """
        UPDATE provider.branches
        SET name = @name, name_kn = @nameKn, locality_id = @localityId, pincode = @pincode,
            public_point = ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography,
            public_address_text = @addressText, location_source = @source, location_accuracy_m = @accuracy,
            location_confirmed_at = @confirmedAt, location_review_reason = @reason,
            location_review_since = CASE WHEN @reason::text IS NULL THEN NULL
                                         ELSE coalesce(location_review_since, now()) END,
            pending_public_point = NULL, pending_public_address_text = NULL, pending_location_source = NULL,
            pending_location_accuracy_m = NULL, pending_locality_id = NULL, pending_pincode = NULL
        WHERE id = @branchId
        """;

    // The public locality and pincode stay with the public point; a later proposal replaces every pending column.
    private const string WritePendingSql = """
        UPDATE provider.branches
        SET name = @name, name_kn = @nameKn,
            pending_public_point = ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography,
            pending_public_address_text = @addressText, pending_location_source = @source,
            pending_location_accuracy_m = @accuracy, pending_locality_id = @localityId, pending_pincode = @pincode,
            location_review_reason = @reason, location_review_since = coalesce(location_review_since, now())
        WHERE id = @branchId
        """;

    private static Task RecordChangeAsync(BranchWrite write, PlacedLocation placed, IIdGenerator ids,
        CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.branch_location_changes (id, branch_id, location_source, moved_m, review_reason,
              actor_user_id)
            VALUES (@id, @branchId, @source, @movedMetres, @reason, @caller)
            """, new
        {
            id = ids.NewId(),
            branchId = write.BranchId,
            source = placed.Location.Source,
            movedMetres = placed.MetresMoved is { } metres ? (int?)Math.Round(metres) : null,
            reason = placed.ReviewReason,
            caller = write.Caller
        }, write.Transaction, cancellationToken: ct));
}
