using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// What an API-40.12 caller sent as its precondition: nothing (last tap wins, architect F3), or the tag it read.
/// </summary>
public sealed record LiveStatusPrecondition(string? ExpectedTag)
{
    public static readonly LiveStatusPrecondition None = new((string?)null);
}

/// <summary>
/// The live-status tag (ST-054 design §9.2 item 2, architect Q5): an opaque, strong tag of a branch's current
/// live-status row, hashed from the branch and its <c>set_at</c>, or <see cref="NoStatus"/> when the branch has none.
/// A set writes a new <c>set_at</c> from the database's clock, and only the branch's set and clear write the row,
/// each under the branch lock, so two rows of one branch never share a <c>set_at</c>, and 96 bits of hash keep their
/// tags apart. It reads the raw row, not the profile's view of it: a listing
/// nobody manages shows no status (D037) but still has its row. Set and cleared back to none passes (ABA): the state
/// is what the caller read (architect Q5).
/// </summary>
public static class LiveStatusTags
{
    public const string NoStatus = "none";

    private const string SetPrefix = "s";

    /// <summary>12 bytes of the hash: 16 base64url characters, 96 bits, so two rows can't share one.</summary>
    private const int HashBytes = 12;

    private const int HashCharacters = HashBytes / 3 * 4;

    private const int GuidBytes = 16;

    /// <summary>
    /// The tag of a row whose <c>set_at</c> Npgsql read as a UTC <see cref="DateTime"/>: Postgres keeps microseconds,
    /// which are whole ticks, so every such read of one row gives one tag. Never derive it from another form of the
    /// time (a <c>to_char</c>, a <see cref="DateTimeOffset"/> with an offset, a rounded JSON value).
    /// The tag is the first bytes of SHA-256 over the branch id and those ticks (security S-11): a CATALOG_EDITOR and
    /// a listing D037 hides get the tag, and it must not show them when the status was last set. It hides the time
    /// from being read, not from someone who hashes every microsecond of a guessed window; a key would close that,
    /// and the review found the hash enough (S-11 LOW).
    /// </summary>
    public static string Of(Guid branchId, DateTime? setAt)
    {
        if (setAt is not { } moment) return NoStatus;
        Span<byte> hashed = stackalloc byte[GuidBytes + sizeof(long)];
        branchId.TryWriteBytes(hashed);
        BinaryPrimitives.WriteInt64BigEndian(hashed[GuidBytes..], moment.Ticks);
        var hash = SHA256.HashData(hashed);
        return SetPrefix + Base64Url.EncodeToString(hash.AsSpan(0, HashBytes));
    }

    /// <summary>
    /// API-40.12's optional <c>If-Match</c>: absent is no precondition; one strong tag in quotes is the tag; anything
    /// else (a weak tag, <c>*</c>, a list, no quotes) is refused, never read as "no precondition".
    /// </summary>
    public static Result<LiveStatusPrecondition> Parse(string? ifMatch)
    {
        if (string.IsNullOrEmpty(ifMatch)) return Result<LiveStatusPrecondition>.Ok(LiveStatusPrecondition.None);
        var isQuoted = ifMatch.Length > 2 && ifMatch[0] == '"' && ifMatch[^1] == '"';
        var tag = isQuoted ? ifMatch[1..^1] : null;
        return tag is not null && IsTag(tag)
            ? Result<LiveStatusPrecondition>.Ok(new LiveStatusPrecondition(tag))
            : Result<LiveStatusPrecondition>.Fail(InvalidPrecondition);
    }

    /// <summary>412: the branch's live status changed since the caller read it (API-01.3).</summary>
    public static readonly Error Changed = new(ErrorCodes.VersionConflict,
        "This branch's status was changed since you read it.", StatusCodes.Status412PreconditionFailed);

    public static readonly Error InvalidPrecondition = new(ErrorCodes.ValidationFailed,
        "If-Match must be one live-status tag in quotes, as the branch read gave it.", StatusCodes.Status400BadRequest);

    private static readonly SearchValues<char> Base64UrlCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

    private static bool IsTag(string tag) =>
        tag == NoStatus
        || (tag.Length == SetPrefix.Length + HashCharacters && tag.StartsWith(SetPrefix, StringComparison.Ordinal)
            && tag.AsSpan(SetPrefix.Length).IndexOfAnyExcept(Base64UrlCharacters) < 0);
}
