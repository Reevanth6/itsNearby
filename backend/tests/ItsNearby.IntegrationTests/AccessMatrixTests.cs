using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-085: the BOLA/IDOR matrix the launch list asks for (row B3; 05 §2 T-03, TC-S-01; API-04.2): every signed-in
/// endpoint, called with one shop's real ids by everyone who may not touch it. The endpoints come from the host's own
/// list, so the next one fails here until it is in the matrix.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed partial class AccessMatrixTests(PostgresFixture database) : AccessMatrixTestBase(database)
{
    [Fact]
    public async Task Nobody_else_reads_or_changes_anything_of_a_shop_by_its_ids()
    {
        await using var host = UnlimitedHost();
        var shop = await ShopAsync(host);
        var others = await OthersAsync(host, shop);
        var requests = await RequestsAsync(host, shop);
        var before = await RowsOfAsync(shop);

        var reached = new List<string>();
        foreach (var caller in others)
            foreach (var request in requests)
                if (await WhatReachedAsync(shop, caller, request, await SendAsync(host, caller.Token, request))
                    is { } problem)
                    reached.Add(problem);

        Assert.Empty(reached);
        var after = await RowsOfAsync(shop);
        Assert.All(before, table => Assert.Equal(table.Value, after[table.Key]));
    }

    [Fact]
    public async Task The_shop_s_own_owner_gets_past_every_check_with_the_same_requests()
    {
        // The control: a request that is refused to everyone, for its body or its path, would prove nothing above.
        await using var host = UnlimitedHost();
        var shop = await ShopAsync(host);

        var refused = new List<string>();
        foreach (var request in await RequestsAsync(host, shop))
        {
            var answer = await SendAsync(host, shop.Owner.Token, request);
            if (!IsPastTheChecks(answer.StatusCode, await CodeOfAsync(answer)))
                refused.Add($"{request.Endpoint}: {(int)answer.StatusCode} {await answer.Content.ReadAsStringAsync()}");
        }

        Assert.Empty(refused);
    }

    [Fact]
    public async Task Every_signed_in_endpoint_is_in_the_matrix()
    {
        await using var host = UnlimitedHost();
        var shop = await ShopAsync(host);

        var tested = (await RequestsAsync(host, shop)).Select(request => request.Endpoint)
            .Concat(ShopRequests.TestedElsewhere);

        Assert.Equal(ApiEndpoints.Of(host.Auth)
                .Where(endpoint => !ApiEndpoints.IsPublic(endpoint) && !ApiEndpoints.IsForStaff(endpoint))
                .Select(ApiEndpoints.Describe).Order(StringComparer.Ordinal),
            tested.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_owner_can_t_reach_another_shop_through_ids_of_their_own()
    {
        // Each path names something of the rival's, where they may write, and something of the shop's.
        await using var host = UnlimitedHost();
        var shop = await ShopAsync(host);
        var rival = await ManagedBranchAsync(host);
        var token = rival.Owner.Token;
        var rivalsClaim = IdOf(await CreatedAsync(await host.ClaimAsync(token, await host.CreateDraftAsync(token),
            null)));
        var before = await RowsOfAsync(shop);

        var answers = new Dictionary<string, HttpResponseMessage>
        {
            ["the shop's day off under the rival's branch"] = await host.SendAsync(HttpMethod.Delete,
                $"{Branches}/{rival.BranchId}/special-hours/{shop.SpecialHoursId}", token),
            ["the shop's evidence under the rival's claim"] = await host.SendAsync(HttpMethod.Delete,
                $"/v1/provider/claims/{rivalsClaim}/evidence/{shop.EvidenceId}", token),
            ["the shop's file for the rival's claim"] = await host.PostAsync(
                $"/v1/provider/claims/{rivalsClaim}/evidence", token,
                new { evidenceType = "UTILITY_BILL", mediaAssetId = shop.SpareMediaId }),
            ["the shop's items, copied to the rival"] = await CopyOffersAsync(host, token,
                CopyBody(shop.BranchId, rival.BranchId, shop.OfferId)),
            ["the rival's items, copied to the shop"] = await CopyOffersAsync(host, token,
                CopyBody(rival.BranchId, shop.BranchId, shop.OfferId))
        };

        foreach (var (what, answer) in answers)
            Assert.True(await IsNotFoundAsync(answer), $"{what}: {(int)answer.StatusCode}");
        var after = await RowsOfAsync(shop);
        Assert.All(before, table => Assert.Equal(table.Value, after[table.Key]));
    }

    [Fact]
    public async Task Without_a_session_every_endpoint_that_isn_t_public_answers_401()
    {
        await using var host = UnlimitedHost();

        var open = new List<string>();
        foreach (var endpoint in ApiEndpoints.Of(host.Auth).Where(endpoint => !ApiEndpoints.IsPublic(endpoint)))
        {
            var answer = await SendBareAsync(host, ApiEndpoints.Describe(endpoint), accessToken: null);
            if (answer.StatusCode != HttpStatusCode.Unauthorized)
                open.Add($"{ApiEndpoints.Describe(endpoint)}: {(int)answer.StatusCode}");
        }

        Assert.Empty(open);
    }

    [Fact]
    public async Task No_staff_endpoint_answers_a_customer_an_owner_or_a_shop_s_manager()
    {
        await using var host = UnlimitedHost();
        var shop = await ManagedBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", shop.BusinessIdText, shop.BranchId);
        var staffEndpoints = ApiEndpoints.Of(host.Auth).Where(ApiEndpoints.IsForStaff).Select(ApiEndpoints.Describe)
            .ToList();

        var open = new List<string>();
        foreach (var token in new[] { await host.SignInAsync(), shop.Owner.Token, manager.Token })
            foreach (var endpoint in staffEndpoints)
            {
                var answer = await SendBareAsync(host, endpoint, token);
                if ((answer.StatusCode, await CodeOfAsync(answer)) != (HttpStatusCode.Forbidden, "forbidden"))
                    open.Add($"{endpoint}: {(int)answer.StatusCode}");
            }

        Assert.NotEmpty(staffEndpoints);
        Assert.Empty(open);
    }

    private async Task<List<ShopRequest>> RequestsAsync(ProviderApiTestHost host, Shop shop) =>
        new ShopRequests(host, shop,
            await FanAsync(shop.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900")).All();

    /// <summary>
    /// What is wrong with an answer to someone who isn't the shop's owner, or null: 404 for a thing of the shop's
    /// (API-04.2), and no word of the shop where they may be answered.
    /// </summary>
    private static async Task<string?> WhatReachedAsync(Shop shop, Caller caller, ShopRequest request,
        HttpResponseMessage answer)
    {
        var isAnswered = request.IsTheCallersOwn || (request.IsReadByItsStaff && caller.WorksAtSibling);
        var body = await answer.Content.ReadAsStringAsync();
        if (!isAnswered)
            return await IsNotFoundAsync(answer)
                ? null
                : $"{caller.Name}, {request.Endpoint}: {(int)answer.StatusCode} {body}";
        if (shop.SecretsFrom(caller.WorksAtSibling).FirstOrDefault(body.Contains) is { } secret)
            return $"{caller.Name}, {request.Endpoint}: holds {secret}";
        // A request refused for how it is written would say nothing of the shop whatever the endpoint does.
        return IsPastTheChecks(answer.StatusCode, await CodeOfAsync(answer))
            ? null
            : $"{caller.Name}, {request.Endpoint}: {(int)answer.StatusCode} {body}";
    }

    /// <summary>API-04.2: what isn't the caller's is as if it weren't there.</summary>
    private static async Task<bool> IsNotFoundAsync(HttpResponseMessage answer) =>
        (answer.StatusCode, await CodeOfAsync(answer)) == (HttpStatusCode.NotFound, "not_found");

    /// <summary>
    /// The request was judged on what the shop or the account allows now, not on who sent it or how it was written.
    /// </summary>
    private static bool IsPastTheChecks(HttpStatusCode status, string? code) => status switch
    {
        HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity => true,
        HttpStatusCode.Forbidden => code == "step_up_required",
        _ => (int)status < 300
    };

    /// <summary>
    /// The endpoint with made-up ids and an empty body: it is refused before either is read. A write without a JSON
    /// body would never reach it, but the page that isn't there.
    /// </summary>
    private static Task<HttpResponseMessage> SendBareAsync(ProviderApiTestHost host, string endpoint,
        string? accessToken)
    {
        var (method, route) = (endpoint.Split(' ')[0], endpoint.Split(' ')[1]);
        return host.Auth.SendSignedInAsync(new HttpMethod(method),
            RouteParameter().Replace(route, Guid.NewGuid().ToString()), accessToken,
            method is "POST" or "PUT" or "PATCH" ? new { } : null);
    }

    private static async Task<string?> CodeOfAsync(HttpResponseMessage answer)
    {
        var body = await answer.Content.ReadAsStringAsync();
        if ((int)answer.StatusCode < 400 || body.Length == 0) return null;
        try
        {
            using var problem = JsonDocument.Parse(body);
            return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
        }
        catch (JsonException)
        {
            return null; // not a problem of the API's own, so the caller's failure shows the body
        }
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
