using System.Net;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.UnitTests;

/// <summary>ST-090 §8: who acted and under which correlation id, with and without a request.</summary>
public sealed class RequestAuditActorsTests
{
    private static readonly AuditPepper Pepper =
        AuditPepper.From("Security:OtpPepper", "unit-test-audit-pepper-not-a-secret-0123456789");

    [Fact]
    public void Outside_a_request_the_user_has_no_ip_or_agent_and_a_fresh_correlation_id_is_made()
    {
        var actors = new RequestAuditActors(new HttpContextAccessor(), Pepper);
        var userId = Guid.CreateVersion7();

        var actor = actors.CurrentUser(userId);

        Assert.Equal(userId, actor.Id);
        Assert.Null(actor.IpHash);
        Assert.Null(actor.UserAgent);
        Assert.NotEqual(Guid.Empty, actors.CurrentCorrelationId());
    }

    [Fact]
    public void In_a_request_the_ip_is_hashed_with_the_pepper_and_the_request_correlation_id_is_kept()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        context.Request.Headers.UserAgent = "itsNearby/1.0";
        var correlationId = Guid.CreateVersion7();
        context.Items[CorrelationMiddleware.Header] = correlationId;
        var actors = new RequestAuditActors(new HttpContextAccessor { HttpContext = context }, Pepper);

        var actor = actors.CurrentUser(Guid.CreateVersion7());

        Assert.Equal(IpHashes.Of(Pepper.Key, "203.0.113.7"), actor.IpHash);
        Assert.Equal("itsNearby/1.0", actor.UserAgent);
        Assert.Equal(correlationId, actors.CurrentCorrelationId());
    }

    [Fact]
    public void A_request_without_ip_agent_or_correlation_id_falls_back()
    {
        var actors = new RequestAuditActors(new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            Pepper);

        var actor = actors.CurrentUser(Guid.CreateVersion7());

        Assert.Null(actor.IpHash);
        Assert.Null(actor.UserAgent);
        Assert.NotEqual(Guid.Empty, actors.CurrentCorrelationId());
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short")]
    public void A_weak_pepper_is_refused(string pepper)
    {
        var error = Assert.Throws<InvalidOperationException>(() => AuditPepper.From("Security:OtpPepper", pepper));

        Assert.Contains("Security:OtpPepper", error.Message);
    }
}
