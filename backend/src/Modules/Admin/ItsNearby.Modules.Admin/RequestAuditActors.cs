using System.Text;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Admin;

/// <summary>
/// <see cref="IAuditActors"/> from the current request (design ST-090 §8): the IP hashed with the server pepper, as
/// Identity hashes it, and the user agent (the writer cuts it). A singleton: it holds only the accessor and the
/// pepper, and reads the request each call.
/// </summary>
public sealed class RequestAuditActors(IHttpContextAccessor requests, AuditPepper pepper) : IAuditActors
{
    public AuditActor CurrentUser(Guid userId)
    {
        if (requests.HttpContext is not { } request) return AuditActor.User(userId, null, null, null);
        var ipAddress = request.Connection.RemoteIpAddress?.ToString();
        var userAgent = request.Request.Headers.UserAgent.ToString();
        return AuditActor.User(userId, null, ipAddress is null ? null : IpHashes.Of(pepper.Key, ipAddress),
            userAgent.Length == 0 ? null : userAgent);
    }

    public Guid CurrentCorrelationId() =>
        requests.HttpContext?.CorrelationId() is { } id && id != Guid.Empty ? id : Guid.CreateVersion7();
}

/// <summary>The server pepper (<c>Security:OtpPepper</c>, from the secret store), for IP hashes.</summary>
public sealed record AuditPepper(byte[] Key)
{
    public static AuditPepper From(string pepper) => new(Encoding.UTF8.GetBytes(pepper));
}
