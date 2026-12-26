using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Admin;

/// <summary>
/// Admin's part of a person's file (ID-05.3; ST-115 design §4): what the security log says they did, and when. Not what
/// or whom it was done to: a staff member's own actions name other people's accounts.
/// </summary>
public sealed class ActivityDataPart : IPersonalDataPart
{
    public string Section => "activity";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct) =>
        await reader.ListAsync<ActionInFile>("activity", """
            SELECT action, occurred_at AS at, user_agent AS browser
            FROM admin.audit_events WHERE actor_id = @UserId ORDER BY occurred_at DESC, id DESC
            """, new { reader.UserId }, ct);

    private sealed record ActionInFile(string Action, DateTime At, string? Browser);
}
