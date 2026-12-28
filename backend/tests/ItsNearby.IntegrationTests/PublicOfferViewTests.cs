using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 2, migration 0059: <c>catalog.v_public_offers</c>, the one allowlist every public reader of offers
/// uses (03 §3.15; design §3, §18; S-1, S-9, S-13), and <c>management_changed_at</c> in <c>v_public_branches</c>.
/// Each excluded row has the state the filter reads, with one value failing (developer lesson "a filter's test gives
/// the rows it must drop the state the filter reads").
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PublicOfferViewTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task The_view_lists_its_allowlist_and_nothing_provider_only()
    {
        var columns = await ColumnsAsync("catalog", "v_public_offers");

        Assert.Equal(
        [
            "offer_id", "branch_id", "business_id", "catalog_item_id", "category_id", "kind", "brand", "model",
            "identity_key", "title", "title_kn", "attributes", "description", "description_kn", "price_type",
            "price_amount", "price_max_amount", "currency", "price_unit", "price_unit_kn", "price_min_hours",
            "mrp_amount", "price_confirmed_at", "stock_status", "stock_confirmed_at", "service_details_confirmed_at",
            "valid_until", "batches", "published_at", "updated_at", "version", "branch_version", "business_version",
            "management_status", "management_changed_at", "rental_status", "rental_available_from",
            "rental_confirmed_at"
        ], columns);
        // The branch view's own allowlist is ProviderSchemaTests'.
        Assert.Contains("management_changed_at", await ColumnsAsync("provider", "v_public_branches"));
    }

    [Fact]
    public async Task Only_a_published_current_offer_of_a_public_branch_and_its_own_business_is_public()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var hidden = await ManagedBranchAsync(host);
        var shown = await PublishedFanAsync(host, branch, "Havells");
        var draft = await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: "Bajaj fan", brand: "Bajaj", model: "Maxima"));
        var ended = await PublishedFanAsync(host, branch, "Usha");
        var inactiveItem = await PublishedFanAsync(host, branch, "Orient");
        var otherBusiness = await PublishedFanAsync(host, branch, "Crompton");
        var onHiddenBranch = await PublishedFanAsync(host, hidden, "Polar");
        await ExecuteAsync("""
            UPDATE catalog.offers SET valid_until = now() - interval '1 second' WHERE id = @ended;
            UPDATE catalog.catalog_items SET is_active = false
            WHERE id = (SELECT catalog_item_id FROM catalog.offers WHERE id = @inactiveItem);
            UPDATE catalog.offers SET business_id = @stranger WHERE id = @otherBusiness;
            """, new
        {
            ended = Id(ended), inactiveItem = Id(inactiveItem), otherBusiness = Id(otherBusiness),
            stranger = hidden.BusinessId
        });

        var listed = await PublicIdsAsync(branch.BranchId, hidden.BranchId);

        Assert.Equal([Id(shown)], listed);
        Assert.DoesNotContain(Id(draft), listed);
        Assert.DoesNotContain(Id(onHiddenBranch), listed);
    }

    [Fact]
    public async Task An_offer_leaves_the_view_when_its_branch_or_business_stops_being_public()
    {
        // S-13: an archived draft (a claim link, an account deletion) never shows its offers.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offer = await PublishedFanAsync(host, branch, "Havells");
        var before = await PublicIdsAsync(branch.BranchId);

        await ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now() WHERE id = @id
            """, new { id = branch.BusinessId });

        Assert.Equal([Id(offer)], before);
        Assert.Empty(await PublicIdsAsync(branch.BranchId));
    }

    private async Task<JsonElement> PublishedFanAsync(ProviderApiTestHost host, OfferBranch branch, string brand)
    {
        var body = await FanAsync(branch.BranchId, name: $"{brand} fan", brand: brand, model: "Breeze");
        body["publish"] = true;
        return await CreatedOfferAsync(host, branch.Owner.Token, body);
    }

    private async Task<List<Guid>> PublicIdsAsync(params Guid[] branchIds)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await Dapper.SqlMapper.QueryAsync<Guid>(connection,
            "SELECT offer_id FROM catalog.v_public_offers WHERE branch_id = ANY(@branchIds) ORDER BY offer_id",
            new { branchIds })).ToList();
    }

    private async Task<List<string>> ColumnsAsync(string schema, string view)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await Dapper.SqlMapper.QueryAsync<string>(connection, """
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = @schema AND table_name = @view ORDER BY ordinal_position
            """, new { schema, view })).ToList();
    }

    private static Guid Id(JsonElement offer) => offer.GetProperty("id").GetGuid();
}
