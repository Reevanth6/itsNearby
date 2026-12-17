using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using ItsNearby.Adapters.Resilience;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Adapters.Scanning;

/// <summary><c>Adapters:MalwareScanner</c> with <c>Provider: ClamAv</c> (DEC-032): a clamd daemon over TCP.</summary>
public sealed class ClamAvOptions
{
    public const string Section = "Adapters:MalwareScanner";
    public const string ProviderName = "ClamAv";

    /// <summary>The <c>external_calls_total</c> adapter label (ARC-06.1).</summary>
    public const string AdapterName = "scanner.clamav";

    public string Host { get; set; } = "";
    public int Port { get; set; } = 3310;

    /// <summary>A whole scan, connection included, ends within this (ARC-06); then the verdict is Error.</summary>
    public int TimeoutSeconds { get; set; } = 60;

    public static ClamAvOptions From(IConfiguration configuration)
    {
        var options = new ClamAvOptions();
        configuration.GetSection(Section).Bind(options);
        if (options.Host.Length == 0 || options.Port is <= 0 or > 65535 || options.TimeoutSeconds <= 0)
            throw new InvalidOperationException(
                $"{Section} needs Host, a Port and a positive TimeoutSeconds with Provider {ProviderName}.");
        return options;
    }
}

/// <summary>
/// Scans with clamd's INSTREAM command: the bytes go in chunks, each with its length, then a zero length; clamd
/// answers "stream: OK" or "stream: &lt;name&gt; FOUND". Anything else, a timeout or a lost connection is
/// <see cref="ScanVerdict.Error"/>, which the caller retries and never takes as clean (05 §2).
/// </summary>
public sealed class ClamAvScanner(ClamAvOptions options, ILogger<ClamAvScanner> logger) : IMalwareScanner
{
    private const int ChunkBytes = 64 * 1024;
    // clamd's reply is one short line; a longer one is not clamd, and is not read further.
    private const int MaxReplyBytes = 4 * 1024;
    private static readonly byte[] InstreamCommand = Encoding.ASCII.GetBytes("zINSTREAM\0");

    public async Task<ScanVerdict> ScanAsync(Stream content, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        string reply;
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(options.Host, options.Port, timeout.Token);
            await using var connection = client.GetStream();
            await SendAsync(connection, content, timeout.Token);
            reply = await ReadReplyAsync(connection, timeout.Token);
            ExternalCallMetrics.Record(ClamAvOptions.AdapterName, ExternalCallOutcomes.Success);
        }
        catch (Exception error) when (error is SocketException or IOException
                                          || (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            ExternalCallMetrics.Record(ClamAvOptions.AdapterName, error is OperationCanceledException
                ? ExternalCallOutcomes.Timeout
                : ExternalCallOutcomes.Failure);
            logger.LogWarning("The malware scanner could not be reached or did not answer in time: {Reason}",
                error.GetType().Name);
            return ScanVerdict.Error;
        }
        return VerdictOf(reply);
    }

    private static async Task SendAsync(Stream connection, Stream content, CancellationToken ct)
    {
        await connection.WriteAsync(InstreamCommand, ct);
        var buffer = new byte[ChunkBytes];
        var length = new byte[4];
        int read;
        while ((read = await content.ReadAsync(buffer, ct)) > 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)read);
            await connection.WriteAsync(length, ct);
            await connection.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        BinaryPrimitives.WriteUInt32BigEndian(length, 0);
        await connection.WriteAsync(length, ct);
        await connection.FlushAsync(ct);
    }

    private static async Task<string> ReadReplyAsync(Stream connection, CancellationToken ct)
    {
        using var reply = new MemoryStream();
        var buffer = new byte[256];
        int read;
        while ((read = await connection.ReadAsync(buffer, ct)) > 0)
        {
            reply.Write(buffer, 0, read);
            if (buffer[read - 1] == 0 || reply.Length >= MaxReplyBytes) break;
        }
        return Encoding.ASCII.GetString(reply.ToArray()).TrimEnd('\0', '\n');
    }

    /// <summary>clamd's reply as a verdict: OK is clean, FOUND is infected, anything else is an error.</summary>
    public static ScanVerdict VerdictOf(string reply) =>
        reply.EndsWith(" OK", StringComparison.Ordinal) ? ScanVerdict.Clean
        : reply.EndsWith(" FOUND", StringComparison.Ordinal) ? ScanVerdict.Infected
        : ScanVerdict.Error;
}
