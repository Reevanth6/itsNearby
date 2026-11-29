using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Infrastructure;

/// <summary>
/// 03 §1.4 step 1: trust forwarded client IPs only from configured proxy CIDRs ("Network:TrustedProxies").
/// Per-IP limits (guest rate limit, OTP sends and verifies) need the real client IP behind Cloudflare and the
/// load balancer, or every user shares the proxy's IP and one limit. With no CIDRs configured nothing is
/// trusted: ASP.NET Core would otherwise accept forwarded headers from anyone when both lists are empty.
/// </summary>
public sealed class TrustedProxyOptions
{
    public const string Section = "Network:TrustedProxies";

    /// <summary>CIDRs of the proxies in front of the API, e.g. the load balancer's private network.</summary>
    public List<string> Networks { get; set; } = [];

    /// <summary>Header holding the client IP. Cloudflare in front: "CF-Connecting-IP".</summary>
    public string ClientIpHeader { get; set; } = ForwardedHeadersDefaults.XForwardedForHeaderName;

    public static TrustedProxyOptions From(IConfiguration configuration)
    {
        var options = new TrustedProxyOptions();
        configuration.GetSection(Section).Bind(options);
        return options;
    }

    /// <summary>Applies these settings; throws at startup on a CIDR that doesn't parse.</summary>
    public void ApplyTo(ForwardedHeadersOptions forwardedHeaders)
    {
        forwardedHeaders.KnownIPNetworks.Clear();
        forwardedHeaders.KnownProxies.Clear();
        if (Networks.Count == 0)
        {
            forwardedHeaders.ForwardedHeaders = ForwardedHeaders.None;
            return;
        }
        foreach (var network in Networks)
            forwardedHeaders.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        forwardedHeaders.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        forwardedHeaders.ForwardedForHeaderName = ClientIpHeader;
    }
}
