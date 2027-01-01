using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace LeaveManagement.Leave;

/// <summary>
/// Abstraction for storing leave request attachment binaries.
/// Uses local disk by default (<c>ATTACHMENTS_DIR</c>) or S3/MinIO when <c>ATTACHMENTS_S3_BUCKET</c> is configured.
/// </summary>
internal interface IAttachmentStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);
    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken);
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

/// <summary>
/// Local-directory storage for attachments. Every API instance sharing local storage must mount the same folder.
/// </summary>
internal sealed class LocalAttachmentStorage(IConfiguration configuration) : IAttachmentStorage
{
    private readonly string root = configuration["ATTACHMENTS_DIR"] is { Length: > 0 } directory
        ? directory
        : Path.Combine(Path.GetTempPath(), "leave-management-attachments");

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(root);
        try
        {
            await using var file = File.Create(PathOf(key));
            await content.CopyToAsync(file, cancellationToken);
        }
        catch
        {
            await DeleteAsync(key, CancellationToken.None);
            throw;
        }
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        Stream? stream = File.Exists(path) ? File.OpenRead(path) : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string PathOf(string key) => Path.GetFullPath(Path.Combine(root, key));
}

/// <summary>
/// S3-compatible object storage (AWS S3, MinIO, Cloudflare R2) so API replicas on multiple hosts share attachments.
/// </summary>
internal sealed class S3AttachmentStorage : IAttachmentStorage, IDisposable
{
    private readonly IAmazonS3 client;
    private readonly string bucket;
    private readonly string prefix;
    private readonly bool ownsClient;

    public S3AttachmentStorage(IConfiguration configuration)
        : this(CreateClient(configuration), configuration["ATTACHMENTS_S3_BUCKET"]!, configuration["ATTACHMENTS_S3_PREFIX"], ownsClient: true)
    {
    }

    internal S3AttachmentStorage(IAmazonS3 client, string bucket, string? prefix = null, bool ownsClient = false)
    {
        this.client = client;
        this.bucket = bucket;
        this.prefix = string.IsNullOrWhiteSpace(prefix) ? string.Empty : prefix.Trim('/') + "/";
        this.ownsClient = ownsClient;
    }

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        var request = new PutObjectRequest
        {
            BucketName = bucket,
            Key = ObjectKey(key),
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false
        };
        await client.PutObjectAsync(request, cancellationToken);
    }

    public async Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.GetObjectAsync(bucket, ObjectKey(key), cancellationToken);
            return new OwnedS3Stream(response);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        await client.DeleteObjectAsync(bucket, ObjectKey(key), cancellationToken);
    }

    public void Dispose()
    {
        if (ownsClient)
        {
            client.Dispose();
        }
    }

    private string ObjectKey(string key) => $"{prefix}{key}";

    private static AmazonS3Client CreateClient(IConfiguration configuration)
    {
        var config = new AmazonS3Config
        {
            ForcePathStyle = !bool.TryParse(configuration["ATTACHMENTS_S3_FORCE_PATH_STYLE"], out var pathStyle) || pathStyle
        };

        if (configuration["ATTACHMENTS_S3_ENDPOINT"] is { Length: > 0 } endpoint)
        {
            config.ServiceURL = endpoint;
            config.AuthenticationRegion = configuration["ATTACHMENTS_S3_REGION"] ?? "us-east-1";
        }
        else if (configuration["ATTACHMENTS_S3_REGION"] is { Length: > 0 } region)
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(region);
        }

        if (configuration["ATTACHMENTS_S3_ACCESS_KEY"] is { Length: > 0 } accessKey
            && configuration["ATTACHMENTS_S3_SECRET_KEY"] is { Length: > 0 } secretKey)
        {
            return new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), config);
        }

        return new AmazonS3Client(config);
    }

    /// <summary>Ensures the underlying S3 GetObjectResponse is disposed when ASP.NET Core finishes streaming the download.</summary>
    private sealed class OwnedS3Stream(GetObjectResponse response) : Stream
    {
        private readonly Stream inner = response.ResponseStream;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                response.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            response.Dispose();
            await base.DisposeAsync();
        }
    }
}
