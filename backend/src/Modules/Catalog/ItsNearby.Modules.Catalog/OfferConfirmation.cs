using System.Globalization;
using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>The facts API-50.6 confirms (design §7).</summary>
public static class ConfirmFields
{
    public const string Price = "PRICE";
    public const string Stock = "STOCK";
    public const string ServiceDetails = "SERVICE_DETAILS";

    /// <summary>A rental's availability (ST-111), which the confirmation always carries.</summary>
    public const string Availability = "AVAILABILITY";

    public static readonly string[] All = [Price, Stock, ServiceDetails, Availability];
}

/// <summary>An API-50.6 body as read: the facts named, and the stock a STOCK confirmation may carry.</summary>
public sealed record ConfirmRequest(bool IsPrice, bool IsStock, bool IsServiceDetails, Field<string?> StockStatus,
    Field<int?> StockQuantity)
{
    /// <summary>An AVAILABILITY confirmation's new availability; null when it isn't confirmed.</summary>
    public RentalChange? Rental { get; init; }
}

/// <summary>
/// An API-50.6 call: who, which offer and the branch the endpoint's permission check found it in (S-1), the If-Match
/// sent (an optional check: one-tap clients send it so nobody confirms values they didn't see), and the body, read by
/// the endpoint after that check.
/// </summary>
public sealed record OfferConfirm(Guid Caller, Guid OfferId, Guid BranchId, IfMatch IfMatch, JsonElement Body);

/// <summary>An optional If-Match: not sent, or sent with the version it names (null when it names none).</summary>
public sealed record IfMatch(bool IsSent, int? Version)
{
    public static readonly IfMatch None = new(false, null);

    /// <summary>Whether a stored version passes: anything when none was sent, only the same one when one was.</summary>
    public bool Allows(int version) => !IsSent || Version == version;
}

/// <summary>
/// API-50.6 (ST-060 design §7): confirm the price, the stock, a service's details or a rental's availability. It sets
/// the named confirmation times to now and nothing else, except the stock status and quantity a STOCK confirmation may
/// carry and the availability an AVAILABILITY one does (ST-111, which keeps no history of its own), appends each other
/// fact's history (PRICE a RECONFIRMED row, QUOTE too), and for a published offer sends <c>OfferingChanged</c>, in one
/// transaction under §14's locks. Allowed in DRAFT, PUBLISHED, PAUSED and EXPIRED; SUSPENDED is moderation's (422); a
/// role holder confirms only for a VERIFIED, MANAGED business (S-14, API-50.6). Idempotent by key (the endpoint).
/// </summary>
public sealed class OfferConfirmation(IDbConnectionFactory database, OfferAccess access,
    OfferDependencies dependencies)
{
    public async Task<Result<ProviderOfferDto>> ConfirmAsync(OfferConfirm confirm, CancellationToken ct)
    {
        var request = ConfirmReader.Read(confirm.Body);
        if (!request.IsSuccess) return Result<ProviderOfferDto>.Fail(request.Error);
        var book = await dependencies.Rules.GetAsync(ct);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new OfferWrite(connection, transaction, confirm.Caller, dependencies.Clock.UtcNow);
        var branch = await access.LockAsync(write, confirm.BranchId, ProviderPermissions.CatalogStockConfirm,
            ManagementRule.RequiresManaged, ct);
        if (!branch.IsSuccess) return Result<ProviderOfferDto>.Fail(branch.Error);
        // Removed (or gone) since the endpoint's check: the same 404.
        var current = await OfferRows.ReadAsync(connection, transaction, confirm.OfferId, confirm.BranchId, ct);
        if (current is null) return Result<ProviderOfferDto>.Fail(CatalogErrors.NotFound);
        if (!confirm.IfMatch.Allows(current.Version))
            return Result<ProviderOfferDto>.Fail(CatalogErrors.VersionConflict);
        if (current.Status == OfferStatuses.Suspended) return Result<ProviderOfferDto>.Fail(CatalogErrors.Suspended);
        var rules = book.Find(current.Item.CategoryId);
        IReadOnlyList<FieldError> errors =
        [
            .. ConfirmReader.CheckAgainst(request.Value, current, rules),
            .. request.Value.Rental is { } rental
                ? RentalAvailability.Check(rental, rules, write.Now, dependencies.Options)
                : []
        ];
        if (errors.Count > 0) return Result<ProviderOfferDto>.Fail(CatalogErrors.Invalid(errors));

        await OfferWrites.ConfirmAsync(write, current.Id, request.Value, ct);
        var stated = new Confirmations(request.Value.IsPrice ? OfferWrites.PriceReconfirmed : null,
            request.Value.IsStock, request.Value.IsServiceDetails)
        {
            StatesAvailability = request.Value.Rental is not null
        };
        var ids = new OfferIds(current.Id, branch.Value.BranchId, branch.Value.BusinessId, dependencies.Ids.NewId);
        var confirmed = await dependencies.Recorder.FinishAsync(write, ids, current, stated, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderOfferDto>.Ok(OfferDtos.From(confirmed,
            FreshnessContext.Of(book, dependencies.Clock.UtcNow, branch.Value)));
    }
}

/// <summary>
/// Reads an API-50.6 body: <c>fields</c>, a non-empty list of PRICE, STOCK, SERVICE_DETAILS and AVAILABILITY (a repeat
/// counts once), <c>stockStatus</c> and <c>stockQuantity</c>, which only a STOCK confirmation may carry, and
/// <c>availability</c> and <c>availableFrom</c>, only an AVAILABILITY one. Errors name the field
/// and the code only (S-11).
/// </summary>
public static class ConfirmReader
{
    private const string FieldsName = "fields";

    public static Result<ConfirmRequest> Read(JsonElement body)
    {
        var errors = new List<FieldError>();
        if (body.ValueKind != JsonValueKind.Object)
            return Result<ConfirmRequest>.Fail(CatalogErrors.Invalid([Error("", FieldCodes.Invalid)]));
        var named = FieldsOf(body, errors);
        var status = Optional<string?>(body, "stockStatus", JsonValueKind.String, value => value.GetString(), errors);
        var quantity = Optional<int?>(body, "stockQuantity", JsonValueKind.Number,
            value => value.TryGetInt32(out var number) ? number : null, errors);
        if (status is { IsSet: true, Value: { } sentStatus } && !StockStatuses.All.Contains(sentStatus))
            errors.Add(Error("stockStatus", FieldCodes.Invalid));
        if (quantity is { IsSet: true, Value: { } sentQuantity }
            && sentQuantity is < 0 or > OfferFieldRules.MaxStockQuantity)
            errors.Add(Error("stockQuantity", FieldCodes.OutOfRange));
        var isStock = named.Contains(ConfirmFields.Stock);
        if (!isStock && status.IsSet) errors.Add(Error("stockStatus", FieldCodes.Invalid));
        if (!isStock && quantity.IsSet) errors.Add(Error("stockQuantity", FieldCodes.Invalid));
        var rental = RentalOf(body, named.Contains(ConfirmFields.Availability), errors);
        return errors.Count > 0
            ? Result<ConfirmRequest>.Fail(CatalogErrors.Invalid(errors))
            : Result<ConfirmRequest>.Ok(new ConfirmRequest(named.Contains(ConfirmFields.Price), isStock,
                named.Contains(ConfirmFields.ServiceDetails), status, quantity)
            {
                Rental = rental
            });
    }

    /// <summary>The availability sent; one sent without the AVAILABILITY field is an error, as a stock is.</summary>
    private static RentalChange? RentalOf(JsonElement body, bool isNamed, List<FieldError> errors)
    {
        var status = Optional<string?>(body, "availability", JsonValueKind.String,
            value => RentalStatuses.All.Contains(value.GetString()) ? value.GetString() : null, errors);
        var from = Optional<DateOnly?>(body, "availableFrom", JsonValueKind.String,
            value => DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date)
                ? date
                : null, errors);
        if (isNamed) return new RentalChange(status.Value, from.Value);
        if (status.IsSet) errors.Add(Error("availability", FieldCodes.Invalid));
        if (from.IsSet) errors.Add(Error("availableFrom", FieldCodes.Invalid));
        return null;
    }

    /// <summary>
    /// The rules that read the offer (§7): STOCK only on a product whose category tracks stock, with a status sent or
    /// already stored; SERVICE_DETAILS only on a service.
    /// </summary>
    public static IReadOnlyList<FieldError> CheckAgainst(ConfirmRequest request, OfferRow offer,
        Taxonomy.Contracts.CategoryRules? rules)
    {
        var errors = new List<FieldError>();
        var isService = offer.Item.Kind == ItemKinds.Service;
        if (request.IsStock && isService) errors.Add(Error(FieldsName, FieldCodes.StockNotApplicableToService));
        else if (request.IsStock && rules?.IsStockTracked != true)
            errors.Add(Error(FieldsName, FieldCodes.StockNotTracked));
        // A null status keeps the stored one (ConfirmAsync's coalesce), so only "none at all" is missing.
        else if (request.IsStock && (request.StockStatus.Value ?? offer.StockStatus) is null)
            errors.Add(Error("stockStatus", FieldCodes.Required));
        if (request.IsServiceDetails && !isService) errors.Add(Error(FieldsName, FieldCodes.KindNotAllowed));
        return errors;
    }

    private static HashSet<string> FieldsOf(JsonElement body, List<FieldError> errors)
    {
        var named = new HashSet<string>(StringComparer.Ordinal);
        if (!body.TryGetProperty(FieldsName, out var fields) || fields.ValueKind != JsonValueKind.Array
            || fields.GetArrayLength() == 0)
        {
            errors.Add(Error(FieldsName, FieldCodes.Required));
            return named;
        }
        foreach (var field in fields.EnumerateArray())
            if (field.ValueKind == JsonValueKind.String && ConfirmFields.All.Contains(field.GetString()))
                named.Add(field.GetString()!);
            else
                errors.Add(Error(FieldsName, FieldCodes.Invalid));
        return named;
    }

    /// <summary>Absent, <c>null</c> (sent as nothing), or a value of the kind; another kind is an error.</summary>
    private static Field<T> Optional<T>(JsonElement body, string name, JsonValueKind kind,
        Func<JsonElement, T> read, List<FieldError> errors)
    {
        if (!body.TryGetProperty(name, out var value)) return default;
        if (value.ValueKind == JsonValueKind.Null) return Field<T>.Sent(default!);
        if (value.ValueKind == kind && read(value) is { } parsed) return Field<T>.Sent(parsed);
        errors.Add(Error(name, FieldCodes.Invalid));
        return default;
    }

    private static FieldError Error(string field, string code) =>
        new(field, code, "This value is not valid here.");
}
