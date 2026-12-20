using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using ItsNearby.Adapters.Resilience;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Adapters.Storage;

/// <summary>
/// <c>Adapters:ObjectStorage</c> with <c>Provider: S3</c> (DEC-032, ADR-04/15): SeaweedFS locally, DigitalOcean
/// Spaces in staging and production. The keys come from the secret store (ARC-08.2), never from appsettings.
/// </summary>
public sealed class S3StorageOptions
{
    public const string Section = "Adapters:ObjectStorage";
    public const string ProviderName = "S3";

    /// <summary>The <c>external_calls_total</c> adapter label (ARC-06.1).</summary>
    public const string AdapterName = "storage.s3";

    /// <summary>The S3 endpoint, e.g. http://localhost:9000 or https://blr1.digitaloceanspaces.com.</summary>
    public string ServiceUrl { get; set; } = "";

    /// <summary>
    /// The endpoint a browser reaches storage at, when it differs from <see cref="ServiceUrl"/>: compose's API calls
    /// http://object-storage:8333, which a browser can't resolve, and a presigned URL signs its host, so it can't be
    /// rewritten afterwards (ST-053 A2). Empty means <see cref="ServiceUrl"/>.
    /// </summary>
    public string PublicServiceUrl { get; set; } = "";

    public string Bucket { get; set; } = "";
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";

    /// <summary>Path-style addressing (bucket in the path): SeaweedFS needs it.</summary>
    public bool ForcePathStyle { get; set; } = true;

    /// <summary>Local runs only: create the bucket on first use when it is missing.</summary>
    public bool CreateBucketIfMissing { get; set; }

    /// <summary>Each call to storage ends within this (ARC-06).</summary>
    public int TimeoutSeconds { get; set; } = 30;

    public static S3StorageOptions From(IConfiguration configuration)
    {
        var options = new S3StorageOptions();
        configuration.GetSection(Section).Bind(options);
        if (!Uri.TryCreate(options.ServiceUrl, UriKind.Absolute, out _) || options.Bucket.Length == 0
            || options.AccessKey.Length == 0 || options.SecretKey.Length == 0)
            throw new InvalidOperationException(
                $"{Section} needs ServiceUrl, Bucket, AccessKey and SecretKey with Provider {ProviderName}.");
        if (options.PublicServiceUrl.Length > 0 && !IsSafePublicUrl(options.PublicServiceUrl))
            throw new InvalidOperationException(
                $"{Section}:PublicServiceUrl must be an https URL, or http on this machine, when set.");
        if (options.TimeoutSeconds <= 0)
            throw new InvalidOperationException($"{Section}:TimeoutSeconds must be positive.");
        return options;
    }

    // Security ST-053 S-41: browsers upload evidence to this host, so it is https, except a local stack's loopback.
    private static bool IsSafePublicUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback));
}

/// <summary>
/// Private storage over the S3 API. Presigned URLs are signed locally, so creating one makes no network call. Calls
/// that reach storage have a timeout and the SDK's own retries (ARC-06), and each is counted in
/// <c>external_calls_total</c>; a 404 or 409 is storage's answer, so it counts as a success.
/// </summary>
public sealed class S3ObjectStorage : IObjectStorage, IDisposable
{
    private readonly S3StorageOptions _options;
    private readonly AmazonS3Client _client;
    // Signs upload URLs for the public endpoint; it never calls storage. The same client when there is none.
    private readonly AmazonS3Client _signingClient;
    private readonly string _signingUrl;
    // Set once a bucket check succeeded. Two first uploads may both create the bucket; the second gets a conflict,
    // which is fine. A failed check is simply tried again next time.
    private volatile bool _isBucketReady;

    public S3ObjectStorage(S3StorageOptions options)
    {
        _options = options;
        _client = ClientFor(options, options.ServiceUrl);
        _signingUrl = options.PublicServiceUrl.Length > 0 ? options.PublicServiceUrl : options.ServiceUrl;
        _signingClient = _signingUrl == options.ServiceUrl ? _client : ClientFor(options, _signingUrl);
    }

    public async Task<SignedUpload> CreateSignedUploadAsync(string key, string contentType, TimeSpan validFor,
        CancellationToken ct)
    {
        await EnsureBucketAsync(ct);
        var expiresAt = DateTimeOffset.UtcNow.Add(validFor);
        var url = await _signingClient.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = _options.Bucket,
            Key = key,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = expiresAt.UtcDateTime,
            Protocol = new Uri(_signingUrl).Scheme == Uri.UriSchemeHttps ? Protocol.HTTPS : Protocol.HTTP
        });
        return new SignedUpload(key, new Uri(url), new Dictionary<string, string> { ["Content-Type"] = contentType },
            expiresAt);
    }

    public async Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct) =>
        await CallAsync(() => _client.CopyObjectAsync(_options.Bucket, sourceKey, _options.Bucket, destinationKey, ct),
            ct);

    public async Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct)
    {
        using var stream = new MemoryStream(content, writable: false);
        await CallAsync(() => _client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _options.Bucket, Key = key, InputStream = stream, ContentType = contentType,
            AutoCloseStream = false
        }, ct), ct);
    }

    public async Task<StoredObject?> GetInfoAsync(string key, CancellationToken ct)
    {
        try
        {
            var metadata = await CallAsync(() => _client.GetObjectMetadataAsync(_options.Bucket, key, ct), ct);
            return new StoredObject(metadata.ContentLength, metadata.Headers.ContentType);
        }
        catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken ct)
    {
        var response = await CallAsync(() => _client.GetObjectAsync(_options.Bucket, key, ct), ct);
        return new OwnedResponseStream(response);
    }

    public async Task<Stream?> TryOpenReadAsync(string key, CancellationToken ct)
    {
        try
        {
            return await OpenReadAsync(key, ct);
        }
        catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken ct) =>
        await CallAsync(() => _client.DeleteObjectAsync(_options.Bucket, key, ct), ct);

    public void Dispose()
    {
        if (_signingClient != _client) _signingClient.Dispose();
        _client.Dispose();
    }

    private static AmazonS3Client ClientFor(S3StorageOptions options, string serviceUrl) =>
        new(new BasicAWSCredentials(options.AccessKey, options.SecretKey), new AmazonS3Config
        {
            ServiceURL = serviceUrl,
            ForcePathStyle = options.ForcePathStyle,
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
            MaxErrorRetry = 2,
            AuthenticationRegion = "us-east-1"
        });

    private async Task EnsureBucketAsync(CancellationToken ct)
    {
        if (_isBucketReady || !_options.CreateBucketIfMissing) return;
        try
        {
            await CallAsync(() => _client.PutBucketAsync(_options.Bucket, ct), ct);
        }
        catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.Conflict)
        {
            // It exists already: what was wanted.
        }
        _isBucketReady = true;
    }

    private static Task<T> CallAsync<T>(Func<Task<T>> call, CancellationToken ct) =>
        ExternalCallMetrics.MeasureAsync(S3StorageOptions.AdapterName, call, ct, IsAnswer);

    private static bool IsAnswer(Exception exception) =>
        exception is AmazonS3Exception { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Conflict };

    /// <summary>The object's body; disposing it disposes the response that owns it.</summary>
    private sealed class OwnedResponseStream(GetObjectResponse response) : Stream
    {
        private readonly Stream _body = response.ResponseStream;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => response.ContentLength;
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => _body.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _body.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count,
            CancellationToken cancellationToken) =>
            _body.ReadAsync(buffer, offset, count, cancellationToken);

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            // Stream has no finalizer, so this runs only from Dispose.
            response.Dispose();
            base.Dispose(disposing);
        }
    }
}
