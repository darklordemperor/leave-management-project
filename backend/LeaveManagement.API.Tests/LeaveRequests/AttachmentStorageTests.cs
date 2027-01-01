using System.Net;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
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
