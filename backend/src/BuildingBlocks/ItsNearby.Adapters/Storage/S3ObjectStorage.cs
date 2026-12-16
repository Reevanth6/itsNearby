using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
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

    /// <summary>The S3 endpoint, e.g. http://localhost:9000 or https://blr1.digitaloceanspaces.com.</summary>
    public string ServiceUrl { get; set; } = "";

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
        if (options.TimeoutSeconds <= 0)
            throw new InvalidOperationException($"{Section}:TimeoutSeconds must be positive.");
        return options;
    }
}

/// <summary>
/// Private storage over the S3 API. Presigned URLs are signed locally, so creating one makes no network call. Calls
/// that reach storage have a timeout and the SDK's own retries (ARC-06).
/// </summary>
public sealed class S3ObjectStorage : IObjectStorage, IDisposable
{
    private readonly S3StorageOptions _options;
    private readonly AmazonS3Client _client;
    // Set once a bucket check succeeded. Two first uploads may both create the bucket; the second gets a conflict,
    // which is fine. A failed check is simply tried again next time.
    private volatile bool _isBucketReady;

    public S3ObjectStorage(S3StorageOptions options)
    {
        _options = options;
        _client = new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey),
            new AmazonS3Config
            {
                ServiceURL = options.ServiceUrl,
                ForcePathStyle = options.ForcePathStyle,
                Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
                MaxErrorRetry = 2,
                AuthenticationRegion = "us-east-1"
            });
    }

    public async Task<SignedUpload> CreateSignedUploadAsync(string key, string contentType, TimeSpan validFor,
        CancellationToken ct)
    {
        await EnsureBucketAsync(ct);
        var expiresAt = DateTimeOffset.UtcNow.Add(validFor);
        var url = await _client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = _options.Bucket,
            Key = key,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = expiresAt.UtcDateTime,
            Protocol = new Uri(_options.ServiceUrl).Scheme == Uri.UriSchemeHttps ? Protocol.HTTPS : Protocol.HTTP
        });
        return new SignedUpload(key, new Uri(url), new Dictionary<string, string> { ["Content-Type"] = contentType },
            expiresAt);
    }

    public async Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct) =>
        await _client.CopyObjectAsync(_options.Bucket, sourceKey, _options.Bucket, destinationKey, ct);

    public async Task PutAsync(string key, byte[] content, string contentType, CancellationToken ct)
    {
        using var stream = new MemoryStream(content, writable: false);
        await _client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _options.Bucket, Key = key, InputStream = stream, ContentType = contentType,
            AutoCloseStream = false
        }, ct);
    }

    public async Task<StoredObject?> GetInfoAsync(string key, CancellationToken ct)
    {
        try
        {
            var metadata = await _client.GetObjectMetadataAsync(_options.Bucket, key, ct);
            return new StoredObject(metadata.ContentLength, metadata.Headers.ContentType);
        }
        catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken ct)
    {
        var response = await _client.GetObjectAsync(_options.Bucket, key, ct);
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
        await _client.DeleteObjectAsync(_options.Bucket, key, ct);

    public void Dispose() => _client.Dispose();

    private async Task EnsureBucketAsync(CancellationToken ct)
    {
        if (_isBucketReady || !_options.CreateBucketIfMissing) return;
        try
        {
            await _client.PutBucketAsync(_options.Bucket, ct);
        }
        catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.Conflict)
        {
            // It exists already: what was wanted.
        }
        _isBucketReady = true;
    }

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
