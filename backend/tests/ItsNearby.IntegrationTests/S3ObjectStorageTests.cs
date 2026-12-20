using System.Net;
using System.Net.Http.Headers;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Adapters.Storage;
using ItsNearby.UnitTests;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-032: the S3 adapter against SeaweedFS, the store compose runs locally (ADR-15), in a container of its own so
/// the shared stack is never touched. Each call that reaches storage is counted in <c>external_calls_total</c>
/// (ARC-06.1, ST-082); only these tests use the S3 adapter.
/// </summary>
public sealed class S3ObjectStorageTests : IAsyncLifetime
{
    private readonly MetricCapture _metrics = MetricCapture.ForStaticMeter(ExternalCallMetrics.MeterName);

    private const int S3Port = 8333;
    private const string Credentials = """
        {"identities":[{"name":"tests","credentials":[{"accessKey":"tests","secretKey":"tests-secret"}],
          "actions":["Admin","Read","Write","List","Tagging"]}]}
        """;

    private readonly IContainer _seaweed = new ContainerBuilder("chrislusf/seaweedfs:4.53")
        .WithCommand("server", "-dir=/data", "-ip.bind=0.0.0.0", "-s3", $"-s3.port={S3Port}",
            "-s3.config=/etc/seaweedfs/s3.json")
        .WithResourceMapping(Encoding.UTF8.GetBytes(Credentials), FilePath.Of("/etc/seaweedfs/s3.json"))
        .WithPortBinding(S3Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer()
            .UntilHttpRequestIsSucceeded(request => request.ForPort(S3Port).ForPath("/healthz")))
        .Build();

    public Task InitializeAsync() => _seaweed.StartAsync();

    public async Task DisposeAsync()
    {
        _metrics.Dispose();
        await _seaweed.DisposeAsync();
    }

    private string[] Calls() => _metrics.All(ExternalCallMetrics.CounterName)
        .Where(call => call.HasTags(("adapter", S3StorageOptions.AdapterName)))
        .Select(call => (string)call.Tags["outcome"]!).ToArray();

    [Fact]
    public async Task A_signed_upload_is_stored_read_and_deleted()
    {
        using var storage = StorageFor("evidence-tests");
        var content = Encoding.ASCII.GetBytes("%PDF-1.7 a shop licence");

        var upload = await storage.CreateSignedUploadAsync("evidence/a/b", "application/pdf",
            TimeSpan.FromMinutes(5), CancellationToken.None);
        await PutAsync(upload.UploadUrl, content, upload.Headers["Content-Type"]);

        var info = await storage.GetInfoAsync("evidence/a/b", CancellationToken.None);
        Assert.Equal(content.Length, info?.SizeBytes);
        Assert.Equal("application/pdf", info?.ContentType);
        await using (var stream = await storage.OpenReadAsync("evidence/a/b", CancellationToken.None))
        {
            Assert.Equal(content.Length, stream.Length);
            Assert.True(stream.CanRead);
            Assert.False(stream.CanSeek);
            Assert.False(stream.CanWrite);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            Assert.Equal(content, copy.ToArray());
        }
        await storage.CopyAsync("evidence/a/b", "scanned/evidence/a/b", CancellationToken.None);
        Assert.Equal(content.Length, (await storage.GetInfoAsync("scanned/evidence/a/b", CancellationToken.None))
            ?.SizeBytes);
        await using (var found = await storage.TryOpenReadAsync("scanned/evidence/a/b", CancellationToken.None))
            Assert.Equal(content.Length, found?.Length);
        await storage.DeleteAsync("evidence/a/b", CancellationToken.None);
        Assert.Null(await storage.GetInfoAsync("evidence/a/b", CancellationToken.None));
        Assert.Null(await storage.TryOpenReadAsync("evidence/a/b", CancellationToken.None));
        // Bucket, info, read, copy, info, read, delete, and the two 404s, which are storage's answers.
        Assert.Equal(Enumerable.Repeat(ExternalCallOutcomes.Success, 9), Calls());
    }

    [Fact]
    public async Task A_call_storage_does_not_answer_is_counted_as_a_failure()
    {
        using var storage = new S3ObjectStorage(new S3StorageOptions
        {
            ServiceUrl = "http://127.0.0.1:1", Bucket = "evidence", AccessKey = "key", SecretKey = "secret"
        });

        await Assert.ThrowsAnyAsync<Exception>(() => storage.DeleteAsync("file", CancellationToken.None));

        Assert.Equal([ExternalCallOutcomes.Failure], Calls());
    }

    [Fact]
    public async Task A_second_storage_finds_the_bucket_already_made()
    {
        using var first = StorageFor("shared-bucket");
        using var second = StorageFor("shared-bucket");

        await first.CreateSignedUploadAsync("one", "image/png", TimeSpan.FromMinutes(5), CancellationToken.None);
        var upload = await second.CreateSignedUploadAsync("two", "image/png", TimeSpan.FromMinutes(5),
            CancellationToken.None);
        await second.CreateSignedUploadAsync("three", "image/png", TimeSpan.FromMinutes(5), CancellationToken.None);

        await PutAsync(upload.UploadUrl, [0x89, 0x50], "image/png");
        Assert.Equal(2, (await second.GetInfoAsync("two", CancellationToken.None))?.SizeBytes);
    }

    [Fact]
    public async Task Bytes_the_server_made_replace_the_object_with_their_type()
    {
        using var storage = StorageFor("put-tests");
        await storage.PutAsync("file", [1, 2, 3], "image/png", CancellationToken.None);
        await storage.PutAsync("file", [4, 5], "image/jpeg", CancellationToken.None);

        await using var stream = await storage.OpenReadAsync("file", CancellationToken.None);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        Assert.Equal([4, 5], copy.ToArray());
        Assert.Equal(new StoredObject(2, "image/jpeg"), await storage.GetInfoAsync("file", CancellationToken.None));
    }

    [Fact]
    public async Task The_read_stream_only_reads()
    {
        using var storage = StorageFor("read-only-tests");
        var upload = await storage.CreateSignedUploadAsync("file", "image/png", TimeSpan.FromMinutes(5),
            CancellationToken.None);
        await PutAsync(upload.UploadUrl, [1, 2, 3, 4], "image/png");

        await using var stream = await storage.OpenReadAsync("file", CancellationToken.None);
        var buffer = new byte[4];

        Assert.Throws<NotSupportedException>(() => stream.Position);
        Assert.Equal(2, stream.Read(buffer, 0, 2));
        Assert.Equal(2, await stream.ReadAsync(buffer, 2, 2));
        Assert.Equal([1, 2, 3, 4], buffer);
        stream.Flush();
        Assert.Throws<NotSupportedException>(() => stream.Position = 0);
        Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
        Assert.Throws<NotSupportedException>(() => stream.Write(buffer, 0, 1));
    }

    [Fact]
    public async Task A_url_for_an_https_endpoint_is_https()
    {
        using var storage = new S3ObjectStorage(new S3StorageOptions
        {
            ServiceUrl = "https://blr1.digitaloceanspaces.com", Bucket = "evidence", AccessKey = "key",
            SecretKey = "secret"
        });

        var upload = await storage.CreateSignedUploadAsync("file", "image/png", TimeSpan.FromMinutes(5),
            CancellationToken.None);

        Assert.Equal("https", upload.UploadUrl.Scheme);
    }

    [Fact]
    public async Task An_upload_url_names_the_public_endpoint_and_is_signed_for_it()
    {
        // ST-053 A2: the API reaches storage at one host and the browser at another; the URL must work from the
        // second, so it is signed for it rather than rewritten.
        var port = _seaweed.GetMappedPublicPort(S3Port);
        var publicHost = _seaweed.Hostname == "localhost" ? "127.0.0.1" : "localhost";
        using var storage = new S3ObjectStorage(new S3StorageOptions
        {
            ServiceUrl = $"http://{_seaweed.Hostname}:{port}", PublicServiceUrl = $"http://{publicHost}:{port}",
            Bucket = "public-url-tests", AccessKey = "tests", SecretKey = "tests-secret", CreateBucketIfMissing = true
        });

        var upload = await storage.CreateSignedUploadAsync("file", "image/png", TimeSpan.FromMinutes(5),
            CancellationToken.None);
        await PutAsync(upload.UploadUrl, [1, 2, 3], "image/png");

        Assert.Equal(publicHost, upload.UploadUrl.Host);
        Assert.Equal(3, (await storage.GetInfoAsync("file", CancellationToken.None))?.SizeBytes);
    }

    private S3ObjectStorage StorageFor(string bucket) => new(new S3StorageOptions
    {
        ServiceUrl = $"http://{_seaweed.Hostname}:{_seaweed.GetMappedPublicPort(S3Port)}",
        Bucket = bucket, AccessKey = "tests", SecretKey = "tests-secret", CreateBucketIfMissing = true
    });

    private static async Task PutAsync(Uri url, byte[] content, string contentType)
    {
        using var client = new HttpClient();
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        var response = await client.PutAsync(url, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
