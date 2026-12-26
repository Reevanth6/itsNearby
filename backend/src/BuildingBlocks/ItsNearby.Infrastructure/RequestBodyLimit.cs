using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Infrastructure;

/// <summary>
/// The most bytes any request body may hold (NFR-08; security scan 2026-12-26). The API takes JSON only, and files
/// go straight to object storage, so the server's own default of about 30 MB only helps someone filling memory.
/// Provisional, so configurable (<c>Http:MaxRequestBodyBytes</c>), and checked when the host starts. An endpoint may
/// read less (offers 64 KiB, client faults 8 KiB).
/// </summary>
public sealed class RequestBodyLimitOptions
{
    public const string Section = "Http";

    /// <summary>The largest body the API's own forms send is a service area's polygon, some tens of KiB.</summary>
    public const int DefaultMaxBytes = 256 * 1024;

    private const int MinimumBytes = 1024;
    private const int MaximumBytes = 16 * 1024 * 1024;

    public int MaxRequestBodyBytes { get; set; } = DefaultMaxBytes;

    public static RequestBodyLimitOptions From(IConfiguration configuration)
    {
        var options = new RequestBodyLimitOptions();
        configuration.GetSection(Section).Bind(options);
        if (options.MaxRequestBodyBytes is < MinimumBytes or > MaximumBytes)
            throw new InvalidOperationException(
                $"{Section}:{nameof(MaxRequestBodyBytes)} must be from {MinimumBytes} to {MaximumBytes}.");
        return options;
    }
}

public static class RequestBodyLimit
{
    /// <summary>
    /// Refuses a body longer than the limit with 413 <c>payload_too_large</c>: at once when the request declares its
    /// length, else when the bytes read pass the limit (developer lesson "a size limit holds on the bytes read").
    /// The server's own, larger limit stays as it is: this one is counted here, so it holds on any server.
    /// </summary>
    public static IApplicationBuilder UseRequestBodyLimit(this IApplicationBuilder app,
        RequestBodyLimitOptions options) =>
        app.Use(async (context, next) =>
        {
            long maxBytes = options.MaxRequestBodyBytes;
            if (context.Request.ContentLength > maxBytes)
            {
                await Problems.Write(context, TooLargeError);
                return;
            }
            var body = new LimitedBody(context.Request.Body, maxBytes);
            context.Request.Body = body;
            await next(context);
            // An endpoint whose body is bound for it answers the refusal with a bare 413: give it 03 §4.2's body.
            if (body.IsPastLimit && !context.Response.HasStarted) await Problems.Write(context, TooLargeError);
        });

    private static readonly Error TooLargeError = new(ErrorCodes.PayloadTooLarge, TooLargeDetail,
        StatusCodes.Status413PayloadTooLarge);

    private const string TooLargeDetail = "The request body is too large.";

    internal static BadHttpRequestException TooLarge() =>
        new(TooLargeDetail, StatusCodes.Status413PayloadTooLarge);
}

/// <summary>
/// A request's body, counted as it is read: reading past the limit is the caller's 413. Everything else is the
/// body's own.
/// </summary>
internal sealed class LimitedBody(Stream inner, long maxBytes) : Stream
{
    private long bytesRead;

    /// <summary>
    /// True once a read has passed the limit: for whoever catches the read's exception and answers without a body,
    /// as an endpoint whose body is bound for it does.
    /// </summary>
    public bool IsPastLimit => bytesRead > maxBytes;

    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => Counted(await inner.ReadAsync(buffer, cancellationToken));

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count,
        CancellationToken cancellationToken) =>
        Counted(await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken));

    public override int Read(byte[] buffer, int offset, int count) => Counted(inner.Read(buffer, offset, count));

    public override void Flush() => inner.Flush();
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

    private int Counted(int read)
    {
        bytesRead += read;
        return bytesRead > maxBytes ? throw RequestBodyLimit.TooLarge() : read;
    }
}
