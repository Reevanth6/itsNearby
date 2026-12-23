using System.Net;
using Dapper;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-081 slice 1 (J04; design §4.1, D-1): while staff have a business or a branch suspended, its provider can read
/// it, take a live status down and follow a claim, and can write nothing else. The offer writes are
/// <see cref="SuspendedOfferWriteTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SuspendedProviderWriteTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private const string SuspendBusiness =
        "UPDATE provider.businesses SET operational_status = 'SUSPENDED' WHERE id = @id";

    private const string SuspendBranch = "UPDATE provider.branches SET status = 'SUSPENDED' WHERE id = @id";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_branch_write_is_refused_and_changes_nothing(bool isBusinessSuspended)
    {
        await using var host = Host();
        var ready = await SuspendedAsync(host, isBusinessSuspended);
        var token = ready.Owner.Token;
        var specialId = await AddSpecialHoursAsync(ready.BranchId, TodayOf(host).AddDays(2),
            TodayOf(host).AddDays(2), "CLOSED");
        var branch = await ReadAsync(host, token, ready.BranchId);
        var version = branch.GetProperty("version").GetInt32();
        var tomorrow = TodayOf(host).AddDays(1);

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage>
        {
            ["patch"] = await PatchAsync(host, token, branch, new { name = "Another name" }),
            ["service areas"] = await PutAsync(host, token, branch, "service-areas", Areas(Radius(3))),
            ["contacts"] = await PutAsync(host, token, branch, "contacts", PhoneContacts("+919876543219")),
            ["hours"] = await PutHoursAsync(host, token, ready.BranchId, version,
                Interval("OPENING", 1, "09:00", "18:00")),
            ["special hours"] = await AddSpecialAsync(host, token, ready.BranchId, Closed(tomorrow, tomorrow)),
            ["special hours, removed"] = await host.SendAsync(HttpMethod.Delete,
                $"{SpecialHoursPath(ready.BranchId)}/{specialId}", token),
            ["publish"] = await PublishAsync(host, token, branch),
            ["unpublish"] = await ChangeAsync(host, token, branch, "unpublish", "OTHER"),
            ["archive"] = await ChangeAsync(host, token, branch, "archive", "OTHER"),
            ["live status"] = await SetLiveAsync(host, token, ready.BranchId,
                new { status = "BUSY", durationHours = 1 })
        });

        // The read stays open, and answers what it did before.
        Assert.Equal(branch.GetRawText(), (await ReadAsync(host, token, ready.BranchId)).GetRawText());
        Assert.Empty(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Fact]
    public async Task A_suspended_business_takes_no_new_branch_profile_or_operational_status()
    {
        await using var host = Host();
        var ready = await SuspendedAsync(host, isBusinessSuspended: true);
        var token = ready.Owner.Token;
        var version = await BusinessVersionAsync(ready.BusinessId);

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage>
        {
            ["new branch"] = await host.PostAsync(Branches, token, ServiceArea(ready.BusinessId.ToString(), Home())),
            ["profile"] = await PatchBusinessAsync(host, ready, version),
            ["operational status"] = await CloseAsync(host, ready, version)
        });

        Assert.Equal(version, await BusinessVersionAsync(ready.BusinessId));
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branches WHERE business_id = @id", ready.BusinessId));
    }

    [Fact]
    public async Task A_suspended_branch_leaves_the_rest_of_the_business_open()
    {
        await using var host = Host();
        var ready = await SuspendedAsync(host, isBusinessSuspended: false);

        var sibling = await CreatedAsync(await host.PostAsync(Branches, ready.Owner.Token,
            ServiceArea(ready.BusinessId.ToString(), Home())));

        await PutOkAsync(host, ready.Owner.Token, sibling, "contacts", PhoneContacts("+919876543219"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_live_status_can_still_be_taken_down(bool isBusinessSuspended)
    {
        await using var host = Host();
        var ready = await SuspendedAsync(host, isBusinessSuspended);
        await SetLiveStatusAsync(ready.BranchId, "BUSY", setMinutesAgo: 1, endsInMinutes: 30);

        var clear = await host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token);

        Assert.Equal(HttpStatusCode.NoContent, clear.StatusCode);
    }

    [Fact]
    public async Task A_suspension_is_told_before_a_stale_version_and_a_stranger_still_gets_404()
    {
        await using var host = Host();
        var ready = await SuspendedAsync(host, isBusinessSuspended: true);

        // ready.Branch was read before this rename, so its version is behind.
        await ExecuteAsync("UPDATE provider.branches SET name = 'Renamed by staff' WHERE id = @id", ready.BranchId);
        var stale = await PutAsync(host, ready.Owner.Token, ready.Branch, "contacts", PhoneContacts("+919876543219"));
        var staleBusiness = await BusinessVersionAsync(ready.BusinessId) - 1;
        var staleProfile = await PatchBusinessAsync(host, ready, staleBusiness);
        var staleStatus = await CloseAsync(host, ready, staleBusiness);
        var stranger = await PutAsync(host, await host.SignInAsync(), ready.Branch, "contacts",
            PhoneContacts("+919876543219"));

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage>
        {
            ["stale contacts"] = stale, ["stale profile"] = staleProfile, ["stale status"] = staleStatus
        });
        await AssertNotFoundAsync(stranger, "No such branch.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_that_waited_for_the_suspension_is_refused(bool isBusinessSuspended)
    {
        // Design §8: read under the locks, so an owner can't slip a new phone number in beside the suspension.
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync(isBusinessSuspended ? SuspendBusiness : SuspendBranch,
            new { id = isBusinessSuspended ? ready.BusinessId : ready.BranchId }, holding);

        var save = PutAsync(host, ready.Owner.Token, ready.Branch, "contacts", PhoneContacts("+919876543219"));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        await holding.CommitAsync();

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage> { ["contacts"] = await save });
        Assert.Equal(Mobile, await ScalarAsync<string>(
            "SELECT value FROM provider.branch_contacts WHERE branch_id = @id", ready.BranchId));
    }

    [Theory]
    [InlineData("new branch")]
    [InlineData("profile")]
    [InlineData("operational status")]
    public async Task A_business_write_that_waited_for_the_suspension_is_refused(string write)
    {
        // Each takes the business's lock itself, so each is shown to judge the row it then holds (CS-48).
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync(SuspendBusiness, new { id = ready.BusinessId }, holding);

        var save = write switch
        {
            "new branch" => host.PostAsync(Branches, ready.Owner.Token,
                ServiceArea(ready.BusinessId.ToString(), Home())),
            "profile" => PatchBusinessAsync(host, ready, version),
            _ => CloseAsync(host, ready, version)
        };
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        await holding.CommitAsync();

        await AssertSuspendedAsync(new Dictionary<string, HttpResponseMessage> { [write] = await save });
    }

    [Fact]
    public async Task Every_provider_write_endpoint_is_named_as_refused_or_open()
    {
        // The next endpoint can't be forgotten: it fails here until it is put on one side. The refused
        // ones are each sent below or in SuspendedOfferWriteTests; this test compares the names alone.
        await using var host = Host();
        var writes = host.Auth.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/v1/provider/", StringComparison.Ordinal))
            .SelectMany(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods
                .Where(method => method != "GET")
                .Select(method => $"{method} {endpoint.RoutePattern.RawText!["/v1/provider/".Length..]}"));

        Assert.Equal(RefusedWrites.Concat(OpenWrites).Order(StringComparer.Ordinal),
            writes.Order(StringComparer.Ordinal));
    }

    /// <summary>Each is sent to a suspended one, here or in <see cref="SuspendedOfferWriteTests"/>.</summary>
    private static readonly string[] RefusedWrites =
    [
        "DELETE branches/{branchId:guid}/special-hours/{specialHoursId:guid}",
        "DELETE offers/{offerId:guid}",
        "PATCH branches/{branchId:guid}",
        "PATCH businesses/{businessId:guid}",
        "PATCH offers/{offerId:guid}",
        "POST branches/",
        "POST branches/{branchId:guid}/archive",
        "POST branches/{branchId:guid}/publish",
        "POST branches/{branchId:guid}/special-hours",
        "POST branches/{branchId:guid}/unpublish",
        "POST businesses/{businessId:guid}/operational-status",
        "POST offers",
        "POST offers/copy",
        "POST offers/{offerId:guid}/confirm",
        "POST offers/{offerId:guid}/pause",
        "POST offers/{offerId:guid}/publish",
        "PUT branches/{branchId:guid}/contacts",
        "PUT branches/{branchId:guid}/hours",
        "PUT branches/{branchId:guid}/live-status",
        "PUT branches/{branchId:guid}/service-areas"
    ];

    /// <summary>
    /// An existing claim and its appeal (J04; ClaimFollowUpApiTests answers, withdraws and appeals one), taking a live
    /// status down, and what names no existing business. A new claim on a suspended listing is a 404: it isn't public.
    /// </summary>
    private static readonly string[] OpenWrites =
    [
        "DELETE branches/{branchId:guid}/live-status",
        "DELETE claims/{claimId:guid}/evidence/{evidenceId:guid}",
        "POST businesses",
        "POST businesses/duplicate-check",
        "POST claims",
        "POST claims/{claimId:guid}/appeals",
        "POST claims/{claimId:guid}/evidence",
        "POST claims/{claimId:guid}/respond",
        "POST claims/{claimId:guid}/submit",
        "POST claims/{claimId:guid}/withdraw",
        "POST geo/geocode-address"
    ];

    /// <summary>A published branch of a managed business, one of them suspended as slice 2 will do it.</summary>
    private async Task<ReadyBranch> SuspendedAsync(ProviderApiTestHost host, bool isBusinessSuspended)
    {
        var ready = await PublishedBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, "MANAGED");
        await ExecuteAsync(isBusinessSuspended ? SuspendBusiness : SuspendBranch,
            isBusinessSuspended ? ready.BusinessId : ready.BranchId);
        return ready;
    }

    private static Task<HttpResponseMessage> PatchBusinessAsync(ProviderApiTestHost host, ReadyBranch ready,
        int version) =>
        host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{ready.BusinessId}", ready.Owner.Token,
            new { description = "Still here" }, IfMatch(version));

    private static Task<HttpResponseMessage> CloseAsync(ProviderApiTestHost host, ReadyBranch ready, int version) =>
        SetOperationalAsync(host, ready.Owner.Token, ready.BusinessId, version,
            new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" });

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
