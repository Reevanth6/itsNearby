using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Provider;

/// <summary>The contact kinds a branch has (03 §2 <c>branch_contacts.kind</c>, API-40.9).</summary>
public static class BranchContactKinds
{
    public const string Phone = "PHONE";
    public const string WhatsApp = "WHATSAPP";
    public const string Email = "EMAIL";
}

/// <summary>
/// One contact of an API-40.9 request. <paramref name="IsPublic"/> (security review ST-053 S-3, ST-041 S-5): an email
/// is private unless sent as public; a phone or WhatsApp number is always public (PROV-05), so false is refused.
/// </summary>
public sealed record ContactInput(string? Kind, string? Value, bool IsPrimary, bool? IsPublic = null);

/// <summary>API-40.9: the branch's whole set of contacts, replacing the one it has.</summary>
public sealed record SetContactsRequest(IReadOnlyList<ContactInput?>? Contacts);

/// <summary>A contact as its owner reads it back, with whether customers see it (security review ST-053 S-3).</summary>
public sealed record BranchContactDto(string Kind, string Value, bool IsPrimary, bool IsPublic);

/// <summary>API-40.9's answer, with the branch's new version (also the ETag).</summary>
public sealed record BranchContactsDto(IReadOnlyList<BranchContactDto> Contacts, int Version);

/// <summary>01 §4.5's phone-change limit ("BranchContacts"), provisional; DEC-050.</summary>
public sealed class BranchContactOptions
{
    public const string Section = "BranchContacts";

    /// <summary>01 §4.5: more phone changes than this in the window flag the branch for staff.</summary>
    public int PhoneChangesPer30Days { get; set; } = 3;

    /// <summary>The window the changes are counted in.</summary>
    public int ChangeWindowDays { get; set; } = 30;

    /// <summary>
    /// How long the numbers before a change are kept (05 §4, provisional: OD-11), read by the worker's
    /// <see cref="ContactHistoryRetentionJob"/>.
    /// </summary>
    public int PreviousPhonesKeptDays { get; set; } = 90;

    /// <summary>The guard of migration 0082 refuses to blank a number sooner.</summary>
    private const int ShortestPreviousPhonesKeptDays = 30;

    /// <summary>A year: 05 §4 says 90 days, so more is a mistyped value that nobody would notice.</summary>
    private const int LongestPreviousPhonesKeptDays = 365;

    public static BranchContactOptions From(IConfiguration configuration)
    {
        var options = new BranchContactOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    /// <summary>Fails at startup, not on an owner's request, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (PhoneChangesPer30Days <= 0 || ChangeWindowDays <= 0)
            throw new InvalidOperationException(
                $"{Section}: PhoneChangesPer30Days and ChangeWindowDays must be positive.");
        if (PreviousPhonesKeptDays is < ShortestPreviousPhonesKeptDays or > LongestPreviousPhonesKeptDays)
            throw new InvalidOperationException(
                $"{Section}: PreviousPhonesKeptDays must be from {ShortestPreviousPhonesKeptDays} to " +
                $"{LongestPreviousPhonesKeptDays}.");
    }
}

/// <summary>
/// API-40.9's request checks (01 §4.4, design §15.3): 1–3 phones, at most one WhatsApp number and one email; each kind
/// sent has exactly one primary; values as the table's checks, distinct within a kind; a WhatsApp number is one of
/// the phones, since it is a flag on a phone that 01 shows as a link.
/// </summary>
public static partial class BranchContactRules
{
    private const int MaxPhones = 3;
    private const int MaxEmailLength = 254;

    private static readonly Dictionary<string, int> MaxPerKind = new(StringComparer.Ordinal)
    {
        [BranchContactKinds.Phone] = MaxPhones, [BranchContactKinds.WhatsApp] = 1, [BranchContactKinds.Email] = 1
    };

    public static Result<IReadOnlyList<BranchContactDto>> Check(SetContactsRequest request)
    {
        if (request.Contacts is not { } sent || sent.Any(contact => contact is null))
            return Fail("contacts must be a list of contacts.");
        var contacts = sent.Select(contact => contact!).ToList();
        if (contacts.Any(contact => contact.Kind is null || !MaxPerKind.ContainsKey(contact.Kind)))
            return Fail("kind must be PHONE, WHATSAPP or EMAIL.");
        if (contacts.Any(contact => contact.Kind != BranchContactKinds.Email && contact.IsPublic == false))
            return Fail("Phones and the WhatsApp number are always public: send isPublic only for the email.");
        if (contacts.FirstOrDefault(contact => !IsValueOfKind(contact.Kind!, contact.Value)) is { } invalid)
            return Fail(invalid.Kind == BranchContactKinds.Email
                ? "That email address isn't valid."
                : $"That {invalid.Kind} number isn't valid: send it as +91 and ten digits, as +919876543210.");
        foreach (var kind in contacts.GroupBy(contact => contact.Kind!))
        {
            var error = KindError(kind.Key, kind.ToList());
            if (error is not null) return Fail(error);
        }
        if (!contacts.Any(contact => contact.Kind == BranchContactKinds.Phone))
            return Fail("contacts must hold at least one phone.");
        var phones = contacts.Where(contact => contact.Kind == BranchContactKinds.Phone)
            .Select(contact => contact.Value).ToHashSet(StringComparer.Ordinal);
        if (contacts.Any(contact => contact.Kind == BranchContactKinds.WhatsApp && !phones.Contains(contact.Value)))
            return Fail("The WhatsApp number must be one of the branch's phones.");
        return Result<IReadOnlyList<BranchContactDto>>.Ok(contacts
            .Select(contact => new BranchContactDto(contact.Kind!, contact.Value!, contact.IsPrimary,
                contact.IsPublic ?? contact.Kind != BranchContactKinds.Email)).ToList());
    }

    /// <summary>The public numbers customers call or message: phones and the WhatsApp number (DEC-050).</summary>
    public static IReadOnlySet<string> PhoneNumbersOf(IEnumerable<BranchContactDto> contacts) =>
        contacts.Where(contact => contact.Kind != BranchContactKinds.Email).Select(contact => contact.Value)
            .ToHashSet(StringComparer.Ordinal);

    private static string? KindError(string kind, IReadOnlyList<ContactInput> ofKind)
    {
        if (ofKind.Count > MaxPerKind[kind]) return $"contacts may hold at most {MaxPerKind[kind]} {kind}.";
        if (ofKind.Count(contact => contact.IsPrimary) != 1) return $"Mark exactly one {kind} as primary.";
        return ofKind.Select(contact => contact.Value).Distinct(StringComparer.Ordinal).Count() == ofKind.Count
            ? null
            : $"contacts names a {kind} twice.";
    }

    private static bool IsValueOfKind(string kind, string? value) =>
        value is not null && (kind == BranchContactKinds.Email
            ? value.Length <= MaxEmailLength && EmailPattern().IsMatch(value)
            : PhonePattern().IsMatch(value));

    // The table's CHECK ck_contact_value (03 §2): a mobile, or a Bengaluru landline (080). \z, not $: .NET's $ also
    // matches before a final newline, which the database's check refuses.
    [GeneratedRegex(@"^(\+91[6-9][0-9]{9}|\+9180[0-9]{8})\z", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    private static Result<IReadOnlyList<BranchContactDto>> Fail(string message) =>
        Result<IReadOnlyList<BranchContactDto>>.Fail(ProviderErrors.Validation(message));
}
