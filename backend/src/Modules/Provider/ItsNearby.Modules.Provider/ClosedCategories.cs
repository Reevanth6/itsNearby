using Dapper;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The categories no business can enter yet (ST-064 slice 0, DEC-078, 08 §5): one check for every way in, so that a
/// closed category can't be reached by the one path that forgot it: a new draft, a category added to a business, a
/// claim opened or sent in, and a claim approved. A category closed after a business entered it puts nobody out.
/// </summary>
public sealed class ClosedCategories(ICategoryRuleSource rules)
{
    public const string Code = "category_closed";

    /// <summary>
    /// The rules as they are now, up to <c>Taxonomy:CacheSeconds</c> old. Read them before opening a transaction: a
    /// reload takes a connection of its own, which nobody should wait for while holding a business (CS-45).
    /// </summary>
    public async Task<ClosedCategoryCheck> ReadAsync(CancellationToken ct) => new(await rules.GetAsync(ct));
}

/// <summary>The check itself, over one reading of the rules.</summary>
public sealed class ClosedCategoryCheck(CategoryRuleBook rules)
{
    /// <summary>
    /// The refusal (422) when one of these categories is closed, naming it, else null. A category that isn't visible
    /// any more has no rules to read, so it is refused too, by its id, so that staff can find it. The text is English in
    /// every language: a client shows its own words for <see cref="ClosedCategories.Code"/>.
    /// </summary>
    public Error? RefusalOf(IEnumerable<Guid> categoryIds)
    {
        foreach (var categoryId in categoryIds)
        {
            var category = rules.Find(categoryId);
            if (category is null) return Refusal($"Category {categoryId}, no longer shown");
            if (category.IsClosedToBusinesses) return Refusal(category.Name);
        }
        return null;
    }

    /// <summary>
    /// The same for the categories a business has now, in the caller's transaction: its owner can change them while a
    /// claim waits.
    /// </summary>
    public async Task<Error?> RefusalOfBusinessAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid businessId, CancellationToken ct) =>
        RefusalOf(await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT category_id FROM provider.business_categories WHERE business_id = @businessId
            ORDER BY is_primary DESC, category_id
            """, new { businessId }, transaction, cancellationToken: ct)));

    private static Error Refusal(string category)
    {
        var message = $"{category}: we can't list this kind of business yet.";
        return new Error(ClosedCategories.Code, message, StatusCodes.Status422UnprocessableEntity)
        {
            Errors = [new FieldError("categoryIds", ClosedCategories.Code, message)]
        };
    }
}
