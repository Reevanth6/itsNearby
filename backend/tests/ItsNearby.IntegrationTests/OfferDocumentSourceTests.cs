using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 3 (design §13, §23.4.2, §23.4.4; A-2, A-6, B-5, S-9, S-16, security C-9, C-12): the OFFER search
/// documents, read from Catalog's <c>v_public_offers</c> and their branch's public place by the indexer as the worker
/// runs it, with the branch's own source beside it. Offers are made and published through the API; branch and
/// business changes are written to their rows and their events delivered as Provider sends them.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferDocumentSourceTests(PostgresFixture database) : OfferIndexingTestBase(database)
{
    [Fact]
    public async Task A_published_class_has_its_branchs_area_its_own_price_details_and_no_point()
    {
        // §13.2: the item's category, the offer's title and price columns with the range, unit and minimum hours
        // (§3's 0060 columns); the branch's place (a service-area branch: no point, LOC-05.1); the version is the
        // offer's, the branch's and the business's together.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var body = await DanceClassAsync(branch.BranchId);
        body["priceType"] = "STARTING_AT";
        body["priceMaxAmount"] = 2500;
        body["description"] = "Weekend batches for beginners";
        body["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);

        await DeliverOfferEventAsync(OfferId(offer));

        var document = await DocumentAsync(OfferId(offer));
        Assert.Equal((DocKinds.Offer, branch.BranchId, branch.BusinessId, "SERVICE_AREA_ONLY", (double?)null),
            (document.DocKind, document.BranchId, document.BusinessId, document.LocationType, document.Latitude));
        Assert.Equal([await CategoryAsync("dance-classes")], document.CategoryIds);
        Assert.Equal(("Bharatanatyam", "STARTING_AT", 1500m, 2500m, "month", "ತಿಂಗಳು"),
            (document.Title, document.PriceType, document.PriceAmount, document.PriceMaxAmount, document.PriceUnit,
                document.PriceUnitKn));
        Assert.Equal(((string?)null, true, true), (document.IdentityKey, document.IsSearchable,
            document.TsvText.Contains("'beginners'", StringComparison.Ordinal)));
        Assert.Equal(await VersionSumAsync(OfferId(offer)), document.SourceVersion);
    }

    [Fact]
    public async Task An_items_quality_score_grows_with_its_description_its_details_and_its_price()
    {
        // 01 §3.6 f_quality, ST-119: a third each. A quote names no price; a brand, a model or an attribute is a
        // detail.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var onQuote = await DanceClassAsync(branch.BranchId, name: "Kathak");
        foreach (var priceField in new[] { "priceAmount", "priceUnit", "priceUnitKn" }) onQuote[priceField] = null;
        onQuote["priceType"] = "QUOTE";
        var priced = await DanceClassAsync(branch.BranchId);
        var withAttributes = await DanceClassAsync(branch.BranchId, name: "Odissi");
        withAttributes["attributes"] = new { age_group = "AGE_5_TO_12", mode = "GROUP" };
        var withModel = await FanAsync(branch.BranchId, name: "Festiva fan", brand: null);
        var described = await FanAsync(branch.BranchId, model: null);
        described["description"] = "Two years of guarantee";

        Assert.Equal(0f, await QualityScoreOfAsync(host, branch.Owner.Token, onQuote));
        Assert.Equal(1 / 3f, await QualityScoreOfAsync(host, branch.Owner.Token, priced));
        Assert.Equal(2 / 3f, await QualityScoreOfAsync(host, branch.Owner.Token, withAttributes));
        Assert.Equal(2 / 3f, await QualityScoreOfAsync(host, branch.Owner.Token, withModel));
        Assert.Equal(1f, await QualityScoreOfAsync(host, branch.Owner.Token, described));
    }

    [Fact]
    public async Task Attributes_without_a_value_are_no_detail()
    {
        // Two empty values are joined with a space between them, and a space tells nobody anything.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offerId = await PublishedAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));

        await ExecuteAsync(
            "UPDATE catalog.offers SET attributes = '{\"age_group\": \"\", \"mode\": \"\"}' WHERE id = @offerId",
            new { offerId });

        Assert.Equal(1 / 3f, await IndexedQualityScoreAsync(offerId));
    }

    /// <summary>The score of this item's document, once it is published and indexed.</summary>
    private async Task<float> QualityScoreOfAsync(ProviderApiTestHost host, string token,
        Dictionary<string, object?> body) =>
        await IndexedQualityScoreAsync(await PublishedAsync(host, token, body));

    private async Task<Guid> PublishedAsync(ProviderApiTestHost host, string token, Dictionary<string, object?> body)
    {
        body["publish"] = true;
        return OfferId(await CreatedOfferAsync(host, token, body));
    }

    private async Task<float> IndexedQualityScoreAsync(Guid offerId)
    {
        await DeliverOfferEventAsync(offerId);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<float>(
            "SELECT quality_score FROM search.search_documents WHERE id = @offerId", new { offerId });
    }

    [Fact]
    public async Task A_rentals_terms_are_not_searched()
    {
        // ST-110: every rental says "DAY" and "true", so its terms would match each search for a day.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var scooter = await DanceClassAsync(branch.BranchId, name: "Honda Activa");
        ((Dictionary<string, object?>)scooter["newItem"]!)["categoryId"] = await CategoryAsync("self-drive-rentals");
        scooter["priceUnit"] = "day";
        scooter["priceUnitKn"] = "ದಿನ";
        scooter["attributes"] = new { rental_min = 1, rental_min_period = "DAY", rental_deposit = "Refundable" };
        scooter["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, scooter);

        await DeliverOfferEventAsync(OfferId(offer));

        var document = await DocumentAsync(OfferId(offer));
        Assert.Contains("'activa'", document.TsvText, StringComparison.Ordinal);
        Assert.DoesNotContain("'refundable'", document.TsvText, StringComparison.Ordinal);
        Assert.Equal("day", document.PriceUnit);
    }

    [Fact]
    public async Task An_hourly_offer_keeps_its_minimum_hours_and_a_product_with_brand_and_model_its_identity_key()
    {
        // A-12: minimum hours on the document. A-2/§13.2: the identity key only with both brand and model.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await FanAsync(branch.BranchId);
        fan["publish"] = true;
        var withModel = await CreatedOfferAsync(host, branch.Owner.Token, fan);
        var unbranded = await FanAsync(branch.BranchId, name: "Table fan", brand: "Usha", model: null);
        unbranded["publish"] = true;
        var withoutModel = await CreatedOfferAsync(host, branch.Owner.Token, unbranded);
        var tutoring = await DanceClassAsync(branch.BranchId, name: "Kathak");
        tutoring["priceType"] = "HOURLY";
        tutoring["priceUnit"] = null;
        tutoring["priceUnitKn"] = null;
        tutoring["priceMinHours"] = 2;
        tutoring["publish"] = true;
        var hourly = await CreatedOfferAsync(host, branch.Owner.Token, tutoring);

        foreach (var offer in new[] { withModel, withoutModel, hourly }) await DeliverOfferEventAsync(OfferId(offer));

        Assert.StartsWith("havells|festiva1200|", (await DocumentAsync(OfferId(withModel))).IdentityKey);
        Assert.Null((await DocumentAsync(OfferId(withoutModel))).IdentityKey);
        Assert.Equal(("HOURLY", (short?)2), ((await DocumentAsync(OfferId(hourly))).PriceType,
            (await DocumentAsync(OfferId(hourly))).PriceMinHours));
    }

    [Fact]
    public async Task A_confirmation_made_before_the_last_management_change_is_left_out()
    {
        // S-9 (security C-9): after a reclaim the previous owner's confirmations aren't the new owner's word.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await FanAsync(branch.BranchId);
        fan["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, fan);
        await DeliverOfferEventAsync(OfferId(offer));
        var confirmedBefore = await DocumentAsync(OfferId(offer));

        // The test host's clock stands still, so the cut-off is a second after the offer's own confirmations.
        await ExecuteAsync("""
            UPDATE provider.businesses SET management_changed_at = (
              SELECT greatest(price_confirmed_at, stock_confirmed_at) + interval '1 second' FROM catalog.offers
              WHERE id = @offerId)
            WHERE id = @businessId
            """, new { businessId = branch.BusinessId, offerId = OfferId(offer) });
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @BusinessId",
            new { branch.BusinessId });
        await DeliverAsync(ProviderEvents.BusinessManagementChanged, branch.BusinessId);
        await RunReindexJobsAsync();
        var whileUnmanaged = await DocumentAsync(OfferId(offer));
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'MANAGED' WHERE id = @BusinessId",
            new { branch.BusinessId });
        await DeliverAsync(ProviderEvents.ProviderVerified, branch.BusinessId);
        await RunReindexJobsAsync();

        var after = await DocumentAsync(OfferId(offer));
        // DEC-073 item 4: until someone manages it, the card says when the price was last confirmed (BUG-032).
        Assert.Equal(confirmedBefore.PriceConfirmedAt, whileUnmanaged.PriceConfirmedAt);
        Assert.NotNull(confirmedBefore.PriceConfirmedAt);
        Assert.NotNull(confirmedBefore.StockConfirmedAt);
        Assert.Equal(((DateTime?)null, (DateTime?)null, "IN_STOCK"),
            (after.PriceConfirmedAt, after.StockConfirmedAt, after.StockStatus));
    }

    [Fact]
    public async Task A_paused_offer_loses_its_document_and_its_index_state()
    {
        // §13.1, §13.4: the view no longer lists it, so the writer deletes both rows; nothing is left in search.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await FanAsync(branch.BranchId);
        fan["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, fan);
        await DeliverOfferEventAsync(OfferId(offer));

        await TransitionedAsync(host, branch.Owner.Token, await OfferAsync(host, branch.Owner.Token, OfferId(offer)),
            "pause");
        await DeliverOfferEventAsync(OfferId(offer));

        Assert.Null(await TryReadDocumentAsync(OfferId(offer)));
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT count(*)::int FROM search.search_index_state WHERE aggregate_type = 'OFFER' AND aggregate_id = @id
            """, new { id = OfferId(offer) }));
    }

    [Fact]
    public async Task A_branch_change_that_no_offer_document_carries_queues_nothing_and_hides_nothing()
    {
        // A-6, B-5: a contacts or name change rewrites the branch's own document only.
        await using var host = Host();
        var (branch, offerId) = await IndexedFanAsync(host);

        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Contacts, BranchChangedFields.Name));

        Assert.True((await DocumentAsync(offerId)).IsSearchable);
        Assert.Empty(await ReindexJobsAsync(branch.BranchId));
    }

    [Fact]
    public async Task A_branch_that_became_service_area_only_hides_its_offers_until_the_reindex_rewrites_them()
    {
        // §23.4.4 (S-16, B-3): before the job no offer document is searchable at the old point; the job writes them
        // with no point and the branch's type (LOC-05.1), then ends its chain.
        await using var host = Host();
        var (branch, offerId) = await IndexedFanAsync(host, AtTheShop);
        var before = await DocumentAsync(offerId);

        await ExecuteAsync("""
            UPDATE provider.branches SET location_type = 'SERVICE_AREA_ONLY', public_point = NULL,
              public_address_text = NULL
            WHERE id = @id
            """, new { id = branch.BranchId });
        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Location));
        var hidden = await DocumentAsync(offerId);
        var jobsRun = await RunReindexJobsAsync();

        var rewritten = await DocumentAsync(offerId);
        Assert.Equal(("STOREFRONT", true), (before.LocationType, before.Latitude is not null && before.IsSearchable));
        Assert.Equal(("STOREFRONT", false), (hidden.LocationType, hidden.IsSearchable));
        Assert.Equal(("SERVICE_AREA_ONLY", (double?)null, true),
            (rewritten.LocationType, rewritten.Latitude, rewritten.IsSearchable));
        Assert.Equal(1, jobsRun);
        Assert.Equal((1L, (long?)null), await GenerationAsync(branch.BranchId));
    }

    [Fact]
    public async Task An_archived_branch_loses_its_offers_documents_and_their_index_state()
    {
        // Security C-12: archiving sends BranchUpdated with status (BranchPublicationService); its offers leave the
        // view at once, so they are hidden in the delivery and deleted by the reindex, with nothing left.
        await using var host = Host();
        var (branch, offerId) = await IndexedFanAsync(host);

        await ExecuteAsync("UPDATE provider.branches SET status = 'ARCHIVED', archived_at = now() WHERE id = @id",
            new { id = branch.BranchId });
        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Status, status: "ARCHIVED"));
        var hidden = await DocumentAsync(offerId);
        await RunReindexJobsAsync();

        Assert.False(hidden.IsSearchable);
        Assert.Null(await TryReadDocumentAsync(offerId));
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT count(*)::int FROM search.search_index_state WHERE aggregate_type = 'OFFER' AND aggregate_id = @id
            """, new { id = offerId }));
    }

    [Fact]
    public async Task A_verification_reindexes_the_offers_of_every_public_branch_of_the_business()
    {
        // §13.2: ProviderVerified changes the badge on every offer, through one chain a branch, none in the delivery.
        await using var host = Host();
        var (branch, offerId) = await IndexedFanAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'UNVERIFIED' WHERE id = @id",
            new { id = branch.BusinessId });
        await DeliverOfferEventAsync(offerId);
        var unverified = await DocumentAsync(offerId);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id",
            new { id = branch.BusinessId });

        await DeliverAsync(ProviderEvents.ProviderVerified, branch.BusinessId);
        var queued = await ReindexJobsAsync(branch.BranchId);
        await RunReindexJobsAsync();

        Assert.Equal((false, true),
            (unverified.IsVerifiedProvider, (await DocumentAsync(offerId)).IsVerifiedProvider));
        Assert.Single(queued);
    }

    [Fact]
    public async Task An_operational_status_change_reaches_the_offers_documents()
    {
        // EVT-13 (ST-053 slice a2) reaches offer documents too: they carry the status.
        await using var host = Host();
        var (branch, offerId) = await IndexedFanAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET operational_status = 'TEMPORARILY_CLOSED' WHERE id = @id",
            new { id = branch.BusinessId });

        await DeliverAsync(ProviderEvents.BusinessOperationalStatusChanged, branch.BusinessId);
        await RunReindexJobsAsync();

        Assert.Equal(("TEMPORARILY_CLOSED", true), ((await DocumentAsync(offerId)).OperationalStatus,
            (await DocumentAsync(offerId)).IsSearchable));
    }

    [Fact]
    public async Task A_suspended_business_loses_its_branch_and_offer_documents()
    {
        // Security review C-13: v_public_branches leaves a SUSPENDED business out, so its branches are found through
        // its documents, and the reindex deletes both kinds.
        await using var host = Host();
        var (branch, offerId) = await IndexedFanAsync(host);
        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Name));
        var branchDocument = await TryReadDocumentAsync(branch.BranchId);
        await ExecuteAsync(Suspensions.OfBusiness,
            new { id = branch.BusinessId });

        await DeliverAsync(ProviderEvents.BusinessOperationalStatusChanged, branch.BusinessId);
        await RunReindexJobsAsync();

        Assert.NotNull(branchDocument);
        Assert.Null(await TryReadDocumentAsync(branch.BranchId));
        Assert.Null(await TryReadDocumentAsync(offerId));
    }

    [Fact]
    public async Task An_offer_outside_its_businesss_categories_leaves_the_branch_document_as_it_was()
    {
        // Q6 condition (1) (design §23.7, search-relevance review): a Groceries kirana's toothbrush is a Personal care
        // offer. The branch document keeps the business's categories, so the kirana doesn't become a Personal care
        // provider for every such query; the offer document alone carries the offer's category.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var groceries = await CategoryAsync("kirana-general-store");
        await ExecuteAsync("""
            DELETE FROM provider.business_categories WHERE business_id = @businessId;
            INSERT INTO provider.business_categories (business_id, category_id, is_primary)
            VALUES (@businessId, @groceries, true);
            """, new { businessId = branch.BusinessId, groceries });
        var toothbrush = await FanAsync(branch.BranchId, name: "Colgate toothbrush", brand: "Colgate", model: null);
        var personalCare = await CategoryAsync("personal-care-toiletries");
        ((Dictionary<string, object?>)toothbrush["newItem"]!)["categoryId"] = personalCare;
        toothbrush["publish"] = true;
        var offerId = OfferId(await CreatedOfferAsync(host, branch.Owner.Token, toothbrush));

        await DeliverOfferEventAsync(offerId);
        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.ServiceAreas));
        await RunReindexJobsAsync();

        var offerDocument = await DocumentAsync(offerId);
        Assert.Equal([groceries], (await DocumentAsync(branch.BranchId)).CategoryIds);
        Assert.Equal([personalCare], offerDocument.CategoryIds);
        Assert.True(offerDocument.IsSearchable);
    }

    [Fact]
    public async Task A_rebuild_writes_every_public_offer_and_a_branch_update_without_changed_fields_fails()
    {
        // ReindexAll (07 SD-7, design §20's runbook) lists the view's offers. A BranchUpdated the source can't read
        // fails its delivery, so it is retried, never taken as "no change".
        await using var host = Host();
        var (branch, offerId) = await IndexedFanAsync(host);
        await ExecuteAsync("DELETE FROM search.search_documents WHERE id = @id", new { id = offerId });

        await InTransactionAsync(async transaction =>
        {
            var source = OfferSource();
            var listed = await source.ListIdsAsync(Guid.Empty, int.MaxValue, transaction, CancellationToken.None);
            Assert.Contains(offerId, listed);
            Assert.Equal(listed.Order(UuidOrder.Instance), listed);
            await Writer(source).ReindexAsync([new(DocKinds.Offer, offerId)], null, transaction,
                CancellationToken.None);
        });
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId, new { branchId = branch.BranchId }));
        var emptyRefusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId, payloadJson: "null"));

        Assert.True((await DocumentAsync(offerId)).IsSearchable);
        Assert.EndsWith("names no changedFields.", refusal.Message);
        Assert.EndsWith("has no BranchUpdated payload.", emptyRefusal.Message);
    }
}
