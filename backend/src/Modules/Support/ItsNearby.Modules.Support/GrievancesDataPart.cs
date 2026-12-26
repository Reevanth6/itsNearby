using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Support;

/// <summary>
/// Support's part of a person's file (ID-05.3; ST-115 design §4): the grievances they raised while signed in, with
/// their words and contacts opened, the outcome, and the answer staff wrote to them. Never who handled one.
/// </summary>
internal sealed class GrievancesDataPart(FieldEncryptor encryptor) : IPersonalDataPart
{
    public string Section => "grievances";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct) =>
        (await reader.ListAsync<GrievanceRow>("grievances", $"""
            SELECT {GrievanceRow.Columns} FROM support.grievances
            WHERE user_id = @UserId ORDER BY created_at DESC, id DESC
            """, new { reader.UserId }, ct)).Select(InFile).ToList();

    private GrievanceInFile InFile(GrievanceRow row)
    {
        var contacts = GrievanceSecrets.ContactsOf(encryptor, row);
        return new GrievanceInFile(row.TicketNumber, row.Category, row.TargetType, row.TargetId,
            GrievanceSecrets.DescriptionOf(encryptor, row), contacts.Email, contacts.Phone, row.Status, row.ReasonCode,
            GrievanceSecrets.NoteOf(encryptor, row), row.CreatedAt, row.AcknowledgedAt, row.DecidedAt);
    }

    private sealed record GrievanceInFile(string TicketNumber, string Category, string? AboutType, Guid? AboutId,
        string? Description, string? ContactEmail, string? ContactPhone, string Status, string? Outcome,
        string? Answer, DateTime RaisedAt, DateTime? AcknowledgedAt, DateTime? DecidedAt);
}
