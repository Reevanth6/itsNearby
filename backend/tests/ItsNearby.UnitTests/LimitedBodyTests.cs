using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.UnitTests;

/// <summary>
/// NFR-08 (security scan 2026-12-26): a request body counted as it is read. Reading past the limit is a 413,
/// however the bytes are read; the rest of the stream is the body's own.
/// </summary>
public sealed class LimitedBodyTests
{
    [Fact]
    public async Task A_body_up_to_the_limit_is_read_whole_by_each_kind_of_read()
    {
        var memory = new byte[4];
        var array = new byte[4];
        var synchronous = new byte[4];

        var readToMemory = await Body(4, limit: 4).ReadAsync(memory.AsMemory());
        var readToArray = await Body(4, limit: 4).ReadAsync(array, 0, 4, CancellationToken.None);
        var readSynchronously = Body(4, limit: 4).Read(synchronous, 0, 4);

        Assert.Equal((4, 4, 4), (readToMemory, readToArray, readSynchronously));
        Assert.Equal(Bytes(4), memory);
        Assert.Equal(Bytes(4), array);
        Assert.Equal(Bytes(4), synchronous);
    }

    [Fact]
    public async Task Reading_past_the_limit_is_a_413_by_each_kind_of_read()
    {
        var buffer = new byte[8];

        var fromMemory = await Assert.ThrowsAsync<BadHttpRequestException>(async () =>
            _ = await Body(5, limit: 4).ReadAsync(buffer.AsMemory()));
        var fromArray = await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            Body(5, limit: 4).ReadAsync(buffer, 0, 8, CancellationToken.None));
        var synchronous = Assert.Throws<BadHttpRequestException>(() => Body(5, limit: 4).Read(buffer, 0, 8));

        Assert.All([fromMemory, fromArray, synchronous],
            error => Assert.Equal(StatusCodes.Status413PayloadTooLarge, error.StatusCode));
    }

    [Fact]
    public async Task The_bytes_are_counted_over_every_read_not_each_one()
    {
        var body = Body(6, limit: 4);
        var buffer = new byte[3];

        Assert.Equal(3, await body.ReadAsync(buffer.AsMemory()));
        Assert.False(body.IsPastLimit);
        await Assert.ThrowsAsync<BadHttpRequestException>(async () => _ = await body.ReadAsync(buffer.AsMemory()));
        Assert.True(body.IsPastLimit);
    }

    [Fact]
    public async Task A_body_read_to_the_limit_exactly_is_not_past_it()
    {
        var body = Body(4, limit: 4);

        _ = await body.ReadAsync(new byte[8].AsMemory());

        Assert.False(body.IsPastLimit);
    }

    [Fact]
    public void Everything_but_reading_is_the_bodys_own()
    {
        var inner = new MemoryStream();
        var body = new LimitedBody(inner, maxBytes: 4);

        body.Write([1, 2, 3], 0, 3);
        body.Flush();
        body.SetLength(2);
        body.Position = 1;
        var end = body.Seek(0, SeekOrigin.End);

        Assert.Equal((true, true, true), (body.CanRead, body.CanSeek, body.CanWrite));
        Assert.Equal((2L, 2L, 2L), (body.Length, end, body.Position));
        Assert.Equal([1, 2], inner.ToArray());
    }

    private static LimitedBody Body(int bytes, int limit) => new(new MemoryStream(Bytes(bytes)), limit);

    private static byte[] Bytes(int count) => [.. Enumerable.Range(1, count).Select(value => (byte)value)];
}
