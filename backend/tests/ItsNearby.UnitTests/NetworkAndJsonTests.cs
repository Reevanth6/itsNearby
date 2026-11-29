using System.Net;
using System.Text.Json;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

public sealed class NetworkAndJsonTests
{
    [Fact]
    public void With_no_trusted_proxies_no_forwarded_header_is_believed()
    {
        // 03 §1.4 step 1: an empty list must not mean "trust everyone" (spoofed IPs would dodge per-IP limits).
        var forwardedHeaders = new ForwardedHeadersOptions();

        TrustedProxyOptions.From(new ConfigurationBuilder().Build()).ApplyTo(forwardedHeaders);

        Assert.Equal(ForwardedHeaders.None, forwardedHeaders.ForwardedHeaders);
        Assert.Empty(forwardedHeaders.KnownIPNetworks);
        Assert.Empty(forwardedHeaders.KnownProxies);
    }

    [Fact]
    public void Configured_proxy_networks_and_client_ip_header_are_trusted()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Network:TrustedProxies:Networks:0"] = "10.0.0.0/8",
            ["Network:TrustedProxies:Networks:1"] = "172.16.0.0/12",
            ["Network:TrustedProxies:ClientIpHeader"] = "CF-Connecting-IP"
        }).Build();
        var forwardedHeaders = new ForwardedHeadersOptions();

        TrustedProxyOptions.From(configuration).ApplyTo(forwardedHeaders);

        Assert.Equal(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            forwardedHeaders.ForwardedHeaders);
        Assert.Equal("CF-Connecting-IP", forwardedHeaders.ForwardedForHeaderName);
        Assert.Contains(forwardedHeaders.KnownIPNetworks, network => network.Contains(IPAddress.Parse("10.1.2.3")));
        Assert.Equal(2, forwardedHeaders.KnownIPNetworks.Count);
    }

    [Fact]
    public void A_malformed_proxy_network_stops_startup()
    {
        var options = new TrustedProxyOptions { Networks = ["not-a-cidr"] };

        Assert.ThrowsAny<FormatException>(() => options.ApplyTo(new ForwardedHeadersOptions()));
    }

    [Fact]
    public void Timestamps_are_written_in_utc_with_a_z_suffix_and_read_from_any_offset()
    {
        // DB-00.2
        var json = new JsonSerializerOptions { Converters = { new UtcDateTimeOffsetConverter() } };
        var istTime = new DateTimeOffset(2026, 11, 29, 15, 45, 30, 125, TimeSpan.FromHours(5.5));

        var written = JsonSerializer.Serialize(istTime, json);
        var read = JsonSerializer.Deserialize<DateTimeOffset>("\"2026-11-29T15:45:30.125+05:30\"", json);

        Assert.Equal("\"2026-11-29T10:15:30.125Z\"", written);
        Assert.Equal(istTime, read);
        Assert.Equal("\"2026-11-29T10:15:30Z\"",
            JsonSerializer.Serialize(new DateTimeOffset(2026, 11, 29, 10, 15, 30, TimeSpan.Zero), json));
    }
}
