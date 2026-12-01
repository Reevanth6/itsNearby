using ItsNearby.Infrastructure;

namespace ItsNearby.UnitTests;

/// <summary>
/// DEC-009, 05 §2: the web origins allowed to call the API with credentials (CORS and the CSRF check).
/// </summary>
public sealed class WebClientOptionsTests
{
    [Theory]
    [InlineData("Production", "https://itsnearby.app")]
    [InlineData("Development", "http://localhost:3000")]
    public void Exact_origins_are_valid(string environment, string origin)
    {
        var options = new WebClientOptions { AllowedOrigins = [origin] };

        options.EnsureValid(new TestHostEnvironment(environment));

        Assert.True(options.IsAllowed(origin));
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://itsnearby.app")]
    [InlineData("https://itsnearby.app/")] // a trailing slash is a path, not an origin
    [InlineData("https://itsnearby.app/signin")]
    public void Anything_but_an_exact_origin_stops_startup(string origin)
    {
        var options = new WebClientOptions { AllowedOrigins = [origin] };

        var error = Assert.Throws<InvalidOperationException>(() =>
            options.EnsureValid(new TestHostEnvironment("Production")));

        Assert.Contains("must be an origin", error.Message);
    }

    [Fact]
    public void Cors_lets_the_web_client_send_identity_s_own_headers()
    {
        // Identity references Infrastructure, so Infrastructure keeps copies; this pins them to Identity's constants.
        Assert.Contains(ItsNearby.Modules.Identity.AuthEndpoints.DeviceIdHeader, WebClientOptions.RequestHeaders);
        Assert.Contains(ItsNearby.Modules.Identity.MeEndpoints.StepUpTokenHeader, WebClientOptions.RequestHeaders);
    }

    [Fact]
    public void A_preflight_cache_of_zero_stops_startup()
    {
        var options = new WebClientOptions { PreflightMaxAgeSeconds = 0 };

        var error = Assert.Throws<InvalidOperationException>(() =>
            options.EnsureValid(new TestHostEnvironment("Production")));

        Assert.Contains("PreflightMaxAgeSeconds", error.Message);
    }

    [Fact]
    public void Plain_http_origins_are_refused_outside_development()
    {
        // The refresh cookie is Secure: credentials must never come from an unencrypted page.
        var options = new WebClientOptions { AllowedOrigins = ["http://itsnearby.app"] };

        var error = Assert.Throws<InvalidOperationException>(() =>
            options.EnsureValid(new TestHostEnvironment("Staging")));

        Assert.Contains("must use https", error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://ITSNEARBY.app")] // origins are compared exactly, as browsers send them
    [InlineData("https://itsnearby.app.evil.example")]
    public void Only_listed_origins_are_allowed(string? origin)
    {
        var options = new WebClientOptions { AllowedOrigins = ["https://itsnearby.app"] };

        Assert.False(options.IsAllowed(origin));
    }
}
