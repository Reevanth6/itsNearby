using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Support;

/// <summary>
/// A <c>support.grievances</c> row as staff code reads it. Npgsql reads timestamptz as a UTC DateTime.
/// </summary>
internal sealed record GrievanceRow(
    Guid Id, string TicketNumber, string Category, string? TargetType, Guid? TargetId, byte[]? DescriptionEnc,
    byte[]? ContactEmailEnc, byte[]? ContactPhoneEnc, short? KeyVersion, Guid? UserId, string Status,
    DateTime AcknowledgeBy, DateTime ResolveBy, DateTime? AcknowledgedAt, DateTime? DecidedAt, Guid? AssignedTo,
    byte[]? OutcomeNoteEnc, short? OutcomeNoteKeyVersion, string? ReasonCode, Guid? LinkedModerationCaseId,
    DateTime? PersonalDataRemovedAt, DateTime CreatedAt, int Version)
{
    public const string Columns = """
        id, ticket_number AS TicketNumber, category, target_type AS TargetType, target_id AS TargetId,
        description_enc AS DescriptionEnc, contact_email_enc AS ContactEmailEnc, contact_phone_enc AS ContactPhoneEnc,
        key_version AS KeyVersion, user_id AS UserId, status, acknowledge_by AS AcknowledgeBy,
        resolve_by AS ResolveBy, acknowledged_at AS AcknowledgedAt, decided_at AS DecidedAt,
        assigned_to AS AssignedTo, outcome_note_enc AS OutcomeNoteEnc,
        outcome_note_key_version AS OutcomeNoteKeyVersion, reason_code AS ReasonCode,
        linked_moderation_case_id AS LinkedModerationCaseId, personal_data_removed_at AS PersonalDataRemovedAt,
        created_at AS CreatedAt, version
        """;

    public GrievanceParties Parties => new(UserId, Category, TargetType, TargetId);

    public bool IsOpen => DecidedAt is null;

    public GrievanceSummaryDto ToSummary(DateTimeOffset now) =>
        new(Id, TicketNumber, Category, Status, Utc(CreatedAt), Utc(AcknowledgeBy), Utc(ResolveBy),
            GrievanceSla.AcknowledgeOf(Utc(AcknowledgeBy), UtcOrNull(AcknowledgedAt), now),
            GrievanceSla.ResolveOf(Utc(ResolveBy), UtcOrNull(DecidedAt), now), AssignedTo, Version);

    private static DateTimeOffset Utc(DateTime value) => new(value, TimeSpan.Zero);

    private static DateTimeOffset? UtcOrNull(DateTime? value) => value is { } set ? Utc(set) : null;
}

/// <summary>
/// Decrypts a ticket's text, contacts and note, each bound to its row and column
/// (<see cref="GrievanceIntake.AssociatedData"/>). Null when the value was never given or has been removed.
/// </summary>
internal static class GrievanceSecrets
{
    public static string? DescriptionOf(FieldEncryptor encryptor, GrievanceRow row) =>
        Decrypt(encryptor, row.DescriptionEnc, row.KeyVersion, row.Id, "description");

    public static string? NoteOf(FieldEncryptor encryptor, GrievanceRow row) =>
        Decrypt(encryptor, row.OutcomeNoteEnc, row.OutcomeNoteKeyVersion, row.Id, "outcome_note");

    public static GrievanceContactDto ContactsOf(FieldEncryptor encryptor, GrievanceRow row) =>
        new(Decrypt(encryptor, row.ContactEmailEnc, row.KeyVersion, row.Id, "contact_email"),
            Decrypt(encryptor, row.ContactPhoneEnc, row.KeyVersion, row.Id, "contact_phone"));

    private static string? Decrypt(FieldEncryptor encryptor, byte[]? ciphertext, short? keyVersion, Guid id,
        string column) =>
        ciphertext is not null && keyVersion is { } version
            ? encryptor.Decrypt(new EncryptedValue(ciphertext, version), GrievanceIntake.AssociatedData(id, column))
            : null;
}

/// <summary>Contacts as staff see them before a reveal (S-8, ARC-09.1).</summary>
internal static class ContactMasks
{
    /// <summary>
    /// The first character and the domain: <c>m***@example.com</c>; a value with no <c>@</c> (intake never stores
    /// one) is masked whole rather than failing the read.
    /// </summary>
    public static string? Email(string? email)
    {
        if (email is null) return null;
        var at = email.IndexOf('@');
        return at > 0 ? $"{email[0]}***{email[at..]}" : "***";
    }

    private const int ShownDigits = 4;
    private const string IndianPrefix = "+91";

    /// <summary>
    /// The last 4 digits, as Identity masks phones (C-9): <c>+91XXXXXX1234</c>. Intake stores only Indian mobiles
    /// today; any other number keeps only its <c>+</c>, since a country code's length can't be told without a phone
    /// library, and a value too short to hide anything is masked whole rather than failing the read.
    /// </summary>
    public static string? Phone(string? phoneE164)
    {
        if (phoneE164 is null) return null;
        var prefix = phoneE164.StartsWith(IndianPrefix, StringComparison.Ordinal) ? IndianPrefix : "+";
        var hidden = phoneE164.Length - prefix.Length - ShownDigits;
        return hidden <= 0 ? "***" : $"{prefix}{new string('X', hidden)}{phoneE164[^ShownDigits..]}";
    }
}
