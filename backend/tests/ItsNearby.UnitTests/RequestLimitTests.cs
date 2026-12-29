using System.Net;
using System.Security.Claims;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>BUG-030 (design §2; 03 §4.3): whose count each request goes to, and how much each has.</summary>
public sealed class RequestLimitTests
{
    private static readonly Guid Owner = Guid.Parse("0193b000-0000-7000-8000-0000000000aa");

    [Theory]
    [InlineData("/v1/provider/businesses", RequestLimitKind.SignedIn)]
    [InlineData("/V1/Provider/businesses", RequestLimitKind.SignedIn)]
    [InlineData("/v1/admin/verification/cases", RequestLimitKind.SignedIn)]
    [InlineData("/v1/me", RequestLimitKind.SignedIn)]
    [InlineData("/v1/media/uploads", RequestLimitKind.SignedIn)]
    [InlineData("/v1/mexico", RequestLimitKind.Guest)] // begins like one, and isn't
    [InlineData("/v1/search", RequestLimitKind.Guest)] // shops' phones: by address, signed in or not (05 T-06)
    [InlineData("/v1/discovery/home", RequestLimitKind.Guest)]
    [InlineData("/v1/branches/0193b000-0000-7000-8000-0000000000bb", RequestLimitKind.Guest)]
    [InlineData("/v1/auth/otp/challenges", RequestLimitKind.Guest)]
    [InlineData("/v1/auth/token/refresh", RequestLimitKind.Refresh)]
    [InlineData("/v1/categories/by-slug/fans", RequestLimitKind.Lists)]
    [InlineData("/v1/category-clusters", RequestLimitKind.Lists)]
    [InlineData("/v1/localities", RequestLimitKind.Lists)]
    public void A_signed_in_persons_request_goes_to(string path, RequestLimitKind kind)
    {
        var key = RequestLimits.KeyOf(Request(path, Owner));

        Assert.Equal(new RequestLimitKey(kind, kind == RequestLimitKind.SignedIn ? Owner.ToString() : "203.0.113.7"),
            key);
    }

    [Fact]
    public void A_person_is_one_at_any_address_and_a_guest_is_their_address()
    {
        const string path = "/v1/provider/businesses";

        Assert.Equal(RequestLimits.KeyOf(Request(path, Owner)),
            RequestLimits.KeyOf(Request(path, Owner, "198.51.100.1")));
        Assert.Equal(new RequestLimitKey(RequestLimitKind.Guest, "203.0.113.7"),
            RequestLimits.KeyOf(Request(path, person: null)));
        Assert.NotEqual(RequestLimits.KeyOf(Request("/v1/localities", null)),
            RequestLimits.KeyOf(Request("/v1/auth/token/refresh", null)));
    }

    [Fact]
    public void Two_people_behind_one_address_dont_share_and_a_refusal_says_when_the_next_is_free()
    {
        using var limiter = RequestLimits.CreateLimiter(new RequestLimitOptions
        {
            SignedIn = new() { BurstRequests = 1, RequestsPerMinute = 4 }
        });
        const string path = "/v1/provider/businesses";
        using var first = limiter.AttemptAcquire(Request(path, Owner));
        using var second = limiter.AttemptAcquire(Request(path, Owner));
        using var other = limiter.AttemptAcquire(Request(path, Guid.NewGuid()));

        Assert.True(first.IsAcquired);
        Assert.False(second.IsAcquired);
        Assert.Equal("15", RequestLimits.RetryAfterOf(second));
        Assert.True(other.IsAcquired);
    }

    [Theory]
    [InlineData("/v1/search", 1)]
    [InlineData("/v1/provider/businesses", 2)]
    [InlineData("/v1/localities", 3)]
    [InlineData("/v1/auth/token/refresh", 4)]
    public void Each_limit_has_its_own_numbers(string path, int atOnce)
    {
        using var limiter = RequestLimits.CreateLimiter(new RequestLimitOptions
        {
            Guest = new() { BurstRequests = 1, RequestsPerMinute = 1 },
            SignedIn = new() { BurstRequests = 2, RequestsPerMinute = 1 },
            Lists = new() { BurstRequests = 3, RequestsPerMinute = 1 },
            Refresh = new() { BurstRequests = 4, RequestsPerMinute = 1 }
        });

        var taken = Enumerable.Range(0, 10).Count(_ =>
        {
            using var lease = limiter.AttemptAcquire(Request(path, Owner));
            return lease.IsAcquired;
        });

        Assert.Equal(atOnce, taken);
    }

    [Fact]
    public void The_wait_is_a_second_at_least()
    {
        using var limiter = RequestLimits.CreateLimiter(new RequestLimitOptions
        {
            Guest = new() { BurstRequests = 1, RequestsPerMinute = 300 }
        });
        using var taken = limiter.AttemptAcquire(Request("/v1/search", null), permitCount: 1);
        using var refused = limiter.AttemptAcquire(Request("/v1/search", null), permitCount: 1);

        Assert.False(refused.IsAcquired);
        Assert.Equal("1", RequestLimits.RetryAfterOf(refused));
    }

    [Theory]
    [InlineData("Guest:BurstRequests", "0")]
    [InlineData("SignedIn:RequestsPerMinute", "0")]
    [InlineData("Lists:BurstRequests", "-1")]
    [InlineData("Refresh:RequestsPerMinute", "60000001")] // less than a token's shortest refill
    public void An_unusable_limit_stops_the_start(string setting, string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => RequestLimitOptions.From(
            new ConfigurationBuilder().AddInMemoryCollection([new($"RateLimiting:{setting}", value)]).Build()));

        Assert.Contains($"RateLimiting:{setting}", exception.Message);
    }

    private static DefaultHttpContext Request(string path, Guid? person, string address = "203.0.113.7")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        if (person is { } id)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new(SignedInUsers.UserIdClaim, id.ToString())],
                "test"));
        return context;
    }
}
