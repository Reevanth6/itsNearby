using System.Net;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>ST-080 design §10, security S-1: how a guest is keyed.</summary>
public sealed class GuestKeysTests
{
    private static readonly GuestKeys Keys = new("unit-test-guest-keys-pepper-not-a-secret-0123456789");

    [Fact]
    public void An_ipv6_address_is_counted_by_its_64_and_a_mapped_ipv4_as_the_ipv4()
    {
        Assert.Equal(KeyOf("2001:db8:1:2::1"), KeyOf("2001:db8:1:2:ffff::9"));
        Assert.NotEqual(KeyOf("2001:db8:1:2::1"), KeyOf("2001:db8:1:3::1"));
        Assert.Equal(KeyOf("203.0.113.7"), KeyOf("::ffff:203.0.113.7"));
    }

    [Fact]
    public void Spellings_of_one_device_id_are_one_device_and_a_malformed_one_is_none()
    {
        var deviceId = Guid.NewGuid();

        Assert.Equal(DeviceKeyOf(deviceId.ToString()), DeviceKeyOf($" {{{deviceId.ToString().ToUpperInvariant()}}} "));
        Assert.Null(DeviceKeyOf("not-a-uuid"));
        Assert.Null(Keys.IpKeyOf(new DefaultHttpContext()));
    }

    [Fact]
    public void A_host_without_a_pepper_does_not_start()
    {
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() =>
            services.AddGuestKeys(new ConfigurationBuilder().Build()));
    }

    private static byte[]? KeyOf(string address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return Keys.IpKeyOf(context);
    }

    private static byte[]? DeviceKeyOf(string header)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[GuestKeys.DeviceIdHeader] = header;
        return Keys.DeviceKeyOf(context);
    }
}
