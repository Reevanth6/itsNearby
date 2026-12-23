using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-081 slice 1 (J04; design §4.1, D-1): no offer write goes through while staff have the business or the branch
/// suspended, whatever the write's own management rule (S-14); the reads stay open.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SuspendedOfferWriteTests(PostgresFixture database) : OfferApiTestBase(database)
{
    private const string SuspendBusiness =
        "UPDATE provider.businesses SET operational_status = 'SUSPENDED' WHERE id = @id";

    private const string SuspendBranch = "UPDATE provider.branches SET status = 'SUSPENDED' WHERE id = @id";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_offer_write_is_refused_and_changes_nothing(bool isBusinessSuspended)
    {
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        var token = branch.Owner.Token;
        var created = await CreatedOfferAsync(host, token, await FanAsync(branch.BranchId));
        var offer = await TransitionedAsync(host, token, created, "publish");
        var siblingOffer = await CreatedOfferAsync(host, token,
            await FanAsync(sibling, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        await SuspendAsync(branch, isBusinessSuspended);
        var offerId = offer.GetProperty("id").GetGuid();
        var before = await OfferAsync(host, token, offerId);

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage>
        {
            ["create"] = await CreateAsync(host, token,
                await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker")),
            ["patch"] = await PatchOfferAsync(host, token, offer, new { priceAmount = 1999 }),
            ["confirm"] = await ConfirmAsync(host, token, offerId, new { fields = new[] { "PRICE" } }),
            ["publish"] = await TransitionAsync(host, token, offer, "publish"),
            ["pause"] = await TransitionAsync(host, token, offer, "pause"),
            ["delete"] = await TransitionAsync(host, token, offer, "delete"),
            ["copy from it"] = await CopyOffersAsync(host, token, CopyBody(branch.BranchId, sibling, offerId)),
            ["copy to it"] = await CopyOffersAsync(host, token,
                CopyBody(sibling, branch.BranchId, siblingOffer.GetProperty("id").GetGuid()))
        });

        Assert.Equal(before.GetRawText(), (await OfferAsync(host, token, offerId)).GetRawText());
        Assert.Equal(2, await ScalarAsync<int>("""
            SELECT count(*)::int FROM catalog.offers offer
            JOIN provider.branches branch ON branch.id = offer.branch_id WHERE branch.business_id = @id
            """, new { id = branch.BusinessId }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_drafts_creator_is_refused_too(bool isBusinessSuspended)
    {
        // The creator's path skips the management rule (S-13), not a suspension.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        await SuspendAsync(branch, isBusinessSuspended);

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage>
        {
            ["create"] = await CreateAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId))
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_offer_write_that_waited_for_the_suspension_is_refused(bool isBusinessSuspended)
    {
        // Offers lock through CatalogBranchAccess, not BranchAccess, so their own locked read is shown here (CS-48).
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var fan = await FanAsync(branch.BranchId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync(isBusinessSuspended ? SuspendBusiness : SuspendBranch,
            new { id = isBusinessSuspended ? branch.BusinessId : branch.BranchId }, holding);

        var create = CreateAsync(host, branch.Owner.Token, fan);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        await holding.CommitAsync();

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage> { ["create"] = await create });
    }

    private Task SuspendAsync(OfferBranch branch, bool isBusinessSuspended) =>
        ExecuteAsync(isBusinessSuspended ? SuspendBusiness : SuspendBranch,
            new { id = isBusinessSuspended ? branch.BusinessId : branch.BranchId });

    private static async Task AssertSuspendedAsync(Dictionary<string, HttpResponseMessage> answers)
    {
        foreach (var (write, answer) in answers)
        {
            var problem = await ProviderApiTestHost.JsonAsync(answer);
            Assert.Equal((write, HttpStatusCode.UnprocessableEntity, "invalid_state_transition",
                    "This business is suspended. Contact support."),
                (write, answer.StatusCode, problem.GetProperty("code").GetString(),
                    problem.GetProperty("detail").GetString()));
        }
    }
}
