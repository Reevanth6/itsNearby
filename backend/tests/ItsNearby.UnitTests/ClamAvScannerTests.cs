using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Adapters.Scanning;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

/// <summary>
/// DEC-032: the clamd INSTREAM protocol, against a stand-in clamd on a loopback port. A real clamd needs minutes and
/// a gigabyte to load its signatures, which a test run can't spare; the protocol is what this adapter owns. Each scan
/// that reaches out is counted in <c>external_calls_total</c> (ARC-06.1, ST-082).
/// </summary>
public sealed class ClamAvScannerTests : IDisposable
{
    private readonly MetricCapture metrics = MetricCapture.ForStaticMeter(ExternalCallMetrics.MeterName);

    public void Dispose() => metrics.Dispose();

    private string[] Outcomes() => metrics.All(ExternalCallMetrics.CounterName)
        .Where(call => call.HasTags(("adapter", ClamAvOptions.AdapterName)))
        .Select(call => (string)call.Tags["outcome"]!).ToArray();

    [Theory]
    [InlineData("stream: OK", ScanVerdict.Clean)]
    [InlineData("stream: Eicar-Test-Signature FOUND", ScanVerdict.Infected)]
    [InlineData("INSTREAM size limit exceeded. ERROR", ScanVerdict.Error)]
    public async Task The_reply_of_clamd_is_the_verdict(string reply, ScanVerdict expected)
    {
        await using var clamd = new StandInClamd(reply);
        var content = new byte[150 * 1024];
        Random.Shared.NextBytes(content);

        var verdict = await ScannerFor(clamd.Port).ScanAsync(new MemoryStream(content), CancellationToken.None);

        Assert.Equal(expected, verdict);
        Assert.Equal(content, await clamd.ReceivedAsync); // sent in 64 KB chunks, then a zero length
        Assert.Equal([ExternalCallOutcomes.Success], Outcomes());
    }

    [Fact]
    public async Task A_scanner_that_is_not_running_is_an_error()
    {
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        Assert.Equal(ScanVerdict.Error,
            await ScannerFor(port).ScanAsync(new MemoryStream([1, 2, 3]), CancellationToken.None));
        Assert.Equal([ExternalCallOutcomes.Failure], Outcomes());
    }

    [Fact]
    public async Task A_scanner_that_does_not_answer_in_time_is_an_error()
    {
        await using var clamd = new StandInClamd(reply: null);

        Assert.Equal(ScanVerdict.Error,
            await ScannerFor(clamd.Port, timeoutSeconds: 1).ScanAsync(new MemoryStream([1]), CancellationToken.None));
        Assert.Equal([ExternalCallOutcomes.Timeout], Outcomes());
    }

    [Fact]
    public async Task A_cancelled_scan_is_not_a_verdict()
    {
        await using var clamd = new StandInClamd(reply: null);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ScannerFor(clamd.Port).ScanAsync(new MemoryStream([1]), cancelled.Token));
        Assert.Empty(Outcomes());
    }

    [Fact]
    public async Task A_reply_that_never_ends_is_read_only_so_far()
    {
        await using var clamd = new StandInClamd(new string('x', 10_000) + " OK", endWithNul: false);

        Assert.Equal(ScanVerdict.Error,
            await ScannerFor(clamd.Port).ScanAsync(new MemoryStream([1]), CancellationToken.None));
    }

    private static ClamAvScanner ScannerFor(int port, int timeoutSeconds = 10) =>
        new(new ClamAvOptions { Host = "127.0.0.1", Port = port, TimeoutSeconds = timeoutSeconds },
            NullLogger<ClamAvScanner>.Instance);

    /// <summary>Takes one INSTREAM scan and answers with the reply; a null reply keeps it waiting.</summary>
    private sealed class StandInClamd : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();

        public StandInClamd(string? reply, bool endWithNul = true)
        {
            _listener.Start();
            ReceivedAsync = ServeAsync(reply, endWithNul);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public Task<byte[]> ReceivedAsync { get; }

        private async Task<byte[]> ServeAsync(string? reply, bool endWithNul)
        {
            using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
            await using var connection = client.GetStream();
            var command = new byte[10];
            await connection.ReadExactlyAsync(command, _stop.Token);
            Assert.Equal("zINSTREAM\0", Encoding.ASCII.GetString(command));
            using var received = new MemoryStream();
            var length = new byte[4];
            while (true)
            {
                await connection.ReadExactlyAsync(length, _stop.Token);
                var chunkBytes = (int)BinaryPrimitives.ReadUInt32BigEndian(length);
                if (chunkBytes == 0) break;
                Assert.True(chunkBytes <= 64 * 1024);
                var chunk = new byte[chunkBytes];
                await connection.ReadExactlyAsync(chunk, _stop.Token);
                received.Write(chunk);
            }
            if (reply is null) await Task.Delay(Timeout.Infinite, _stop.Token);
            await connection.WriteAsync(Encoding.ASCII.GetBytes(reply + (endWithNul ? "\0" : "")), _stop.Token);
            return received.ToArray();
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            try
            {
                await ReceivedAsync;
            }
            catch (Exception error) when (error is OperationCanceledException or SocketException or IOException)
            {
                // The scan ended before the stand-in finished serving it.
            }
            _stop.Dispose();
        }
    }
}
