using System.Net;
using System.Text;
using System.Text.Json;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.ApiTests;

/// <summary>
/// NFR-08 (security scan 2026-12-26): no request body is longer than <c>Http:MaxRequestBodyBytes</c>, for a guest as
/// for anyone, whether the request declares its length or not. The answer is 03 §4.2's 413 payload_too_large.
/// </summary>
public sealed class RequestBodyLimitTests
{
    private const int LimitBytes = 2048;
    private const string GuestEndpoint = "/v1/auth/otp/challenges";

    private static readonly Dictionary<string, string?> SmallLimit = new()
    {
        ["Http:MaxRequestBodyBytes"] = LimitBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    [Fact]
    public async Task A_body_declared_longer_than_the_limit_is_refused_with_413()
    {
        await using var factory = new ApiFactory(settings: SmallLimit);

        var response = await factory.CreateClient().PostAsync(GuestEndpoint, JsonOf(LimitBytes + 1));

        await AssertTooLargeAsync(response);
    }

    [Fact]
    public async Task A_body_declared_too_long_is_refused_even_where_nothing_would_read_it()
    {
        // The declared length is refused before the endpoint runs: liveness reads no body.
        await using var factory = new ApiFactory(settings: SmallLimit);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live") { Content = JsonOf(LimitBytes + 1) };

        var response = await factory.CreateClient().SendAsync(request);

        await AssertTooLargeAsync(response);
    }

    [Fact]
    public async Task A_body_of_undeclared_length_is_refused_once_the_bytes_read_pass_the_limit()
    {
        // Chunked: there is no Content-Length to check, so the limit holds on the bytes as the endpoint reads them.
        // The in-memory server always declares a length, so the test takes it off before the pipeline runs.
        await using var factory = new ApiFactory(settings: SmallLimit);
        var client = factory.WithWebHostBuilder(host => host.ConfigureServices(services =>
            services.AddSingleton<IStartupFilter, NoDeclaredLength>())).CreateClient();

        var tooLong = await client.PostAsync(GuestEndpoint, JsonOf(LimitBytes + 1));
        var atTheLimit = await client.PostAsync(GuestEndpoint, JsonOf(LimitBytes));

        await AssertTooLargeAsync(tooLong);
        Assert.Equal(HttpStatusCode.BadRequest, atTheLimit.StatusCode);
    }

    [Fact]
    public async Task A_body_at_the_limit_is_read_and_answered_by_its_endpoint()
    {
        // The endpoint's own answer (its validation's 400), not the limit's 413.
        await using var factory = new ApiFactory(settings: SmallLimit);

        var response = await factory.CreateClient().PostAsync(GuestEndpoint, JsonOf(LimitBytes));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public void The_limit_is_256_KiB_unless_configured()
    {
        var options = RequestBodyLimitOptions.From(new ConfigurationBuilder().Build());

        Assert.Equal(256 * 1024, options.MaxRequestBodyBytes);
    }

    [Theory]
    [InlineData("1023")]
    [InlineData("0")]
    [InlineData("16777217")]
    public void A_limit_out_of_range_stops_the_host_from_starting(string value)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Http:MaxRequestBodyBytes"] = value }).Build();

        var error = Assert.Throws<InvalidOperationException>(() => RequestBodyLimitOptions.From(configuration));

        Assert.Contains("Http:MaxRequestBodyBytes", error.Message);
    }

    [Theory]
    [InlineData("1024")]
    [InlineData("16777216")]
    public void The_ends_of_the_range_are_allowed(string value)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Http:MaxRequestBodyBytes"] = value }).Build();

        Assert.Equal(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            RequestBodyLimitOptions.From(configuration).MaxRequestBodyBytes);
    }

    /// <summary>A JSON object of exactly <paramref name="bytes"/> bytes, padded in a field no endpoint reads.</summary>
    private static ByteArrayContent JsonOf(int bytes)
    {
        const string start = """{"padding":" """;
        const string end = "\"}";
        var json = start + new string('a', bytes - start.Length - end.Length) + end;
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
        content.Headers.ContentType = new("application/json");
        return content;
    }

    private static async Task AssertTooLargeAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("payload_too_large", problem.GetProperty("code").GetString());
        Assert.Equal("The request body is too large.", problem.GetProperty("detail").GetString());
    }

    private sealed class NoDeclaredLength : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                context.Request.ContentLength = null;
                await nextMiddleware(context);
            });
            next(app);
        };
    }
}
