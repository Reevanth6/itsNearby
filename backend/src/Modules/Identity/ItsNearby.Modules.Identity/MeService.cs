using System.Globalization;
using System.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.7 and API-10.8: the signed-in user's own profile (ID-05: display name, preferred language). PATCH has no
/// If-Match: the user is the only writer of their profile, so the last write wins (listed for ST-086).
/// </summary>
public sealed class MeService(IDbConnectionFactory database)
{
    public const int MaxDisplayNameLength = 60;
    private static readonly string[] Locales = ["en", "kn"];
    private const int ZeroWidthNonJoiner = 0x200C;
    private const int ZeroWidthJoiner = 0x200D;

    /// <summary>
    /// Unicode Default_Ignorable_Code_Point characters outside the Format category, plus blank-looking characters.
    /// Renderers draw them as nothing (even unassigned ones), so they can hide data after a letter, or make a name
    /// look empty (Trim() doesn't remove them). U+FE0E/U+FE0F stay allowed for emoji presentation.
    /// </summary>
    private static readonly (int First, int Last)[] InvisibleOrBlank =
    [
        (0x034F, 0x034F), // combining grapheme joiner
        (0x115F, 0x1160), // Hangul choseong and jungseong fillers
        (0x17B4, 0x17B5), // Khmer inherent vowels
        (0x180B, 0x180F), // Mongolian free variation selectors
        (0x2065, 0x2065), // reserved, default ignorable
        (0x2800, 0x2800), // braille pattern blank
        (0x3164, 0x3164), // Hangul filler
        (0xFE00, 0xFE0D), // variation selectors 1–14
        (0xFFA0, 0xFFA0), // halfwidth Hangul filler
        (0xFFF0, 0xFFF8), // reserved, default ignorable
        (0x16FE4, 0x16FE4), // Khitan filler
        (0xE0000, 0xE0FFF) // plane 14: tags, variation selectors supplement, reserved
    ];

    // Both statements need a live session (not logged out) and an active user, like every account endpoint.
    private const string LiveCaller = """
        u.id = @userId AND u.status = @active AND s.id = @sessionId AND s.user_id = u.id AND s.revoked_at IS NULL
        """;
    private const string UserColumns = """
        u.id, u.phone_e164 AS phone, u.display_name AS displayName, u.preferred_locale AS preferredLocale, u.status
        """;

    public async Task<Outcome<MeDto>> GetAsync(SignedInSession caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var user = await connection.QuerySingleOrDefaultAsync<UserRow>(new CommandDefinition(
            $"SELECT {UserColumns} FROM identity.users u JOIN identity.sessions s ON {LiveCaller}",
            new { userId = caller.UserId, sessionId = caller.SessionId, active = UserStatus.Active },
            cancellationToken: ct));
        return await ToOutcomeAsync(connection, user, ct);
    }

    /// <summary>Changes only the fields sent (API-10.8).</summary>
    public async Task<Outcome<MeDto>> UpdateAsync(SignedInSession caller, UpdateMeRequest request, CancellationToken ct)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess) return validation.As<MeDto>();
        await using var connection = await database.OpenAsync(ct);
        var user = await connection.QuerySingleOrDefaultAsync<UserRow>(new CommandDefinition($"""
            UPDATE identity.users u
            SET display_name = coalesce(@displayName, u.display_name),
                preferred_locale = coalesce(@preferredLocale, u.preferred_locale)
            FROM identity.sessions s
            WHERE {LiveCaller}
            RETURNING {UserColumns}
            """, new
        {
            userId = caller.UserId, sessionId = caller.SessionId, validation.Value.DisplayName,
            validation.Value.PreferredLocale, active = UserStatus.Active
        }, cancellationToken: ct));
        return await ToOutcomeAsync(connection, user, ct);
    }

    private static async Task<Outcome<MeDto>> ToOutcomeAsync(NpgsqlConnection connection, UserRow? user,
        CancellationToken ct)
    {
        if (user is null) return Outcome<MeDto>.Fail(IdentityErrors.SessionInvalid);
        var roles = await UserAccounts.RolesAsync(connection, transaction: null, user.Id, ct);
        return Outcome<MeDto>.Ok(UserAccounts.ToMe(user, roles));
    }

    /// <summary>Trims the name (<see cref="IsValidDisplayName"/>); the locale is en or kn (D013).</summary>
    private static Outcome<UpdateMeRequest> Validate(UpdateMeRequest request)
    {
        var displayName = request.DisplayName?.Trim();
        if (displayName is not null && !IsValidDisplayName(displayName))
            return Outcome<UpdateMeRequest>.Fail(IdentityErrors.Validation(
                $"displayName must be 1–{MaxDisplayNameLength} characters, "
                + "with no control, line-break or invisible characters."));
        if (request.PreferredLocale is not null && !Locales.Contains(request.PreferredLocale))
            return Outcome<UpdateMeRequest>.Fail(IdentityErrors.Validation("preferredLocale must be en or kn."));
        return Outcome<UpdateMeRequest>.Ok(new UpdateMeRequest(displayName, request.PreferredLocale));
    }

    /// <summary>
    /// 1–60 code points (like char_length in the identity.users CHECK, 03 §3.1), each allowed by
    /// <see cref="IsAllowedInName"/>. The scan stops at the first refused or the 61st character instead of listing
    /// every character of the name.
    /// </summary>
    private static bool IsValidDisplayName(string displayName)
    {
        var count = 0;
        foreach (var rune in displayName.EnumerateRunes())
        {
            count++;
            if (count > MaxDisplayNameLength || !IsAllowedInName(rune)) return false;
        }
        return count > 0;
    }

    /// <summary>
    /// Security review S-3 (Docs/security/reviews/ST-011-ST-012.md): a name shown to others (reviews) must read as
    /// what it is. Refused: control characters, line and paragraph separators (U+2028, U+2029), invisible formatting
    /// characters such as a right-to-left override (U+202E) or a zero-width space (U+200B), and the characters in
    /// <see cref="InvisibleOrBlank"/>. Checked per Unicode scalar (Rune), so characters outside the BMP can't slip
    /// through as surrogate pairs. The zero-width non-joiner and joiner (U+200C, U+200D) stay allowed: Kannada
    /// spelling needs them (D013).
    /// </summary>
    public static bool IsAllowedInName(Rune rune) => Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => false,
        UnicodeCategory.Format => rune.Value is ZeroWidthNonJoiner or ZeroWidthJoiner,
        _ => !InvisibleOrBlank.Any(range => rune.Value >= range.First && rune.Value <= range.Last)
    };
}
