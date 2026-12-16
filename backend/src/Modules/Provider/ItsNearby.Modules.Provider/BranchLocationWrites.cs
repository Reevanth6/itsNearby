using Dapper;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A branch write in progress: its transaction, the branch and who is writing.</summary>
public sealed record BranchWrite(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid BranchId,
    Guid Caller);

/// <summary>
/// A checked storefront point to store. <see cref="IsPending"/>: a published branch keeps showing its old point
/// until staff clear <see cref="ReviewReason"/> (security review ST-051 S-1). <see cref="IsChange"/>: a later move,
/// counted toward the monthly limit (the first point isn't a change).
/// </summary>
public sealed record PlacedLocation(GeoPoint Point, PublicLocationPlan Location, string? ReviewReason, bool IsPending,
    bool IsChange, double? MetresMoved);

/// <summary>The writes of a checked storefront point (design §5, §13).</summary>
public static class BranchLocationWrites
{
    public static async Task WriteAsync(BranchWrite write, PlacedLocation placed, BranchDependencies dependencies,
        CancellationToken ct)
    {
        await write.Connection.ExecuteAsync(new CommandDefinition(
            placed.IsPending ? WritePendingSql : WritePublicSql, new
            {
                branchId = write.BranchId,
                lat = placed.Point.Lat,
                lon = placed.Point.Lon,
                addressText = placed.Location.AddressText,
                source = placed.Location.Source,
                accuracy = placed.Location.AccuracyM,
                reason = placed.ReviewReason,
                // 01 §4.4: a GPS fix at the shop confirms the location; an address alone leaves it to confirm.
                confirmedAt = placed.Location.Source == LocationSources.OwnerGps
                    ? dependencies.Clock.UtcNow
                    : (DateTimeOffset?)null
            }, write.Transaction, cancellationToken: ct));
        if (placed.IsChange) await RecordChangeAsync(write, placed, dependencies.Ids, ct);
    }

    // A point found by an address is approximate, so a GPS confirmation is kept only while the source stays GPS.
    private const string WritePublicSql = """
        UPDATE provider.branches
        SET public_point = ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography,
            public_address_text = @addressText, location_source = @source, location_accuracy_m = @accuracy,
            location_confirmed_at = @confirmedAt, location_review_reason = @reason,
            pending_public_point = NULL, pending_public_address_text = NULL, pending_location_source = NULL,
            pending_location_accuracy_m = NULL
        WHERE id = @branchId
        """;

    private const string WritePendingSql = """
        UPDATE provider.branches
        SET pending_public_point = ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography,
            pending_public_address_text = @addressText, pending_location_source = @source,
            pending_location_accuracy_m = @accuracy, location_review_reason = @reason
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
