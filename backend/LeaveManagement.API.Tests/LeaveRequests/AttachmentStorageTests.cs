using System.Net;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using DotNet.Testcontainers.Builders;
using LeaveManagement.Leave;
using Microsoft.Extensions.Configuration;
using Moq;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class AttachmentStorageTests
{
    [Fact]
    public async Task Local_storage_saves_reads_and_deletes_files()
    {
        var dir = Directory.CreateTempSubdirectory("leave-local-storage-");
        try
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["ATTACHMENTS_DIR"] = dir.FullName })
                .Build();
            var storage = new LocalAttachmentStorage(config);
            var payload = "%PDF-1.7\nhello"u8.ToArray();

            await storage.SaveAsync("test.bin", new MemoryStream(payload), "application/pdf", CancellationToken.None);

            await using (var stream = await storage.OpenReadAsync("test.bin", CancellationToken.None))
            {
                Assert.NotNull(stream);
                using var copy = new MemoryStream();
                await stream!.CopyToAsync(copy);
                Assert.Equal(payload, copy.ToArray());
            }

            await storage.DeleteAsync("test.bin", CancellationToken.None);
            Assert.Null(await storage.OpenReadAsync("test.bin", CancellationToken.None));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    /// <summary>The same server as the profile "s3" of docker-compose.yml.</summary>
    [Fact]
    public async Task S3_storage_works_with_a_real_server()
    {
        await using var server = new ContainerBuilder("versity/versitygw:v1.12.0")
            .WithEntrypoint("sh", "-c", "mkdir -p /data/leave && exec versitygw posix /data")
            .WithEnvironment("ROOT_ACCESS_KEY", "test-access")
            .WithEnvironment("ROOT_SECRET_KEY", "test-secret")
            .WithEnvironment("VGW_HEALTH", "/health")
            .WithPortBinding(7070, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(7070).ForPath("/health")))
            .Build();
        await server.StartAsync();

        // Like the API gets it, so this also covers how the client is set up
        using var storage = new S3AttachmentStorage(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ATTACHMENTS_S3_BUCKET"] = "leave",
                ["ATTACHMENTS_S3_ENDPOINT"] = $"http://{server.Hostname}:{server.GetMappedPublicPort(7070)}",
                ["ATTACHMENTS_S3_ACCESS_KEY"] = "test-access",
                ["ATTACHMENTS_S3_SECRET_KEY"] = "test-secret",
                ["ATTACHMENTS_S3_PREFIX"] = "attachments"
            })
            .Build());
        // The largest file the API takes
        var payload = new byte[5 * 1024 * 1024];
        Random.Shared.NextBytes(payload);

        await storage.SaveAsync("ticket.bin", new MemoryStream(payload), "application/pdf", CancellationToken.None);

        await using (var stream = await storage.OpenReadAsync("ticket.bin", CancellationToken.None))
        {
            Assert.NotNull(stream);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            Assert.Equal(payload, copy.ToArray());
        }

        await storage.DeleteAsync("ticket.bin", CancellationToken.None);
        Assert.Null(await storage.OpenReadAsync("ticket.bin", CancellationToken.None));
        // A second delete is no error: another instance may have been faster
        await storage.DeleteAsync("ticket.bin", CancellationToken.None);
    }

    [Fact]
    public async Task S3_storage_uses_prefix_and_handles_missing_objects()
    {
        var s3 = new Mock<IAmazonS3>();
        PutObjectRequest? captured = null;
        s3.Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PutObjectRequest, CancellationToken>((req, _) => captured = req)
            .ReturnsAsync(new PutObjectResponse());

        s3.Setup(c => c.GetObjectAsync("leave-bucket", "prod/doc.bin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetObjectResponse { ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes("pdf-data")) });

        s3.Setup(c => c.GetObjectAsync("leave-bucket", "prod/missing.bin", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("Not found") { StatusCode = HttpStatusCode.NotFound });

        s3.Setup(c => c.DeleteObjectAsync("leave-bucket", "prod/doc.bin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeleteObjectResponse());

        var storage = new S3AttachmentStorage(s3.Object, "leave-bucket", "prod/");

        await storage.SaveAsync("doc.bin", new MemoryStream("pdf-data"u8.ToArray()), "application/pdf", CancellationToken.None);
        Assert.NotNull(captured);
        Assert.Equal("leave-bucket", captured!.BucketName);
        Assert.Equal("prod/doc.bin", captured.Key);
        Assert.Equal("application/pdf", captured.ContentType);

        await using (var stream = await storage.OpenReadAsync("doc.bin", CancellationToken.None))
        {
            Assert.NotNull(stream);
            using var reader = new StreamReader(stream!);
            Assert.Equal("pdf-data", await reader.ReadToEndAsync());
        }

        Assert.Null(await storage.OpenReadAsync("missing.bin", CancellationToken.None));

        await storage.DeleteAsync("doc.bin", CancellationToken.None);
        s3.Verify(c => c.DeleteObjectAsync("leave-bucket", "prod/doc.bin", It.IsAny<CancellationToken>()), Times.Once);
    }
}
