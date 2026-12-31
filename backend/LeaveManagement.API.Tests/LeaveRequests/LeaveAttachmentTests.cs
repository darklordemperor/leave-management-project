using System.Net;
using System.Net.Http.Headers;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveAttachmentTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly byte[] Pdf = "%PDF-1.4\n%test"u8.ToArray();
    private static readonly DateOnly Monday = TestData.NextMonday();

    private User manager = null!;
    private User employee = null!;

    public async Task InitializeAsync()
    {
        manager = await factory.AddManagerAsync();
        employee = await factory.AddEmployeeAsync(manager);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_manager_sees_and_downloads_what_the_employee_uploads()
    {
        var client = factory.ClientFor(employee);
        var leaveId = await client.CreateLeaveAsync(Monday, leaveType: "Sick");

        var upload = await client.UploadAsync(leaveId, Pdf);
        var id = (await upload.DataAsync()).GetProperty("id").GetGuid();

        var reader = factory.ClientFor(manager);
        var listed = Assert.Single((await (await reader.GetAsync($"/api/leave-requests/{leaveId}/attachments")).DataAsync()).EnumerateArray());
        Assert.Equal("note.pdf", listed.GetProperty("fileName").GetString());
        Assert.Equal(Pdf, await reader.GetByteArrayAsync($"/api/leave-requests/{leaveId}/attachments/{id}"));

        var request = await (await reader.GetAsync($"/api/leave-requests/{leaveId}")).DataAsync();
        Assert.Equal(1, request.GetProperty("attachmentCount").GetInt32());
        var item = Assert.Single((await (await reader.GetAsync("/api/leave-requests")).DataAsync()).GetProperty("items").EnumerateArray());
        Assert.Equal(1, item.GetProperty("attachmentCount").GetInt32());
    }

    [Fact]
    public async Task Another_instance_with_the_same_folder_serves_the_file()
    {
        var folder = Directory.CreateTempSubdirectory("leave-attachments-");
        try
        {
            using var first = WithFolder(folder.FullName);
            using var second = WithFolder(folder.FullName);
            var token = factory.ClientFor(employee).DefaultRequestHeaders.Authorization;
            var uploader = first.CreateClient();
            uploader.DefaultRequestHeaders.Authorization = token;
            var downloader = second.CreateClient();
            downloader.DefaultRequestHeaders.Authorization = token;

            var leaveId = await uploader.CreateLeaveAsync(Monday);
            var id = (await (await uploader.UploadAsync(leaveId, Pdf)).DataAsync()).GetProperty("id").GetGuid();

            Assert.Equal(Pdf, await downloader.GetByteArrayAsync($"/api/leave-requests/{leaveId}/attachments/{id}"));
            Assert.Single(folder.GetFiles());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Other_people_have_no_access()
    {
        var client = factory.ClientFor(employee);
        var leaveId = await client.CreateLeaveAsync(Monday);
        var id = (await (await client.UploadAsync(leaveId, Pdf)).DataAsync()).GetProperty("id").GetGuid();

        foreach (var stranger in new[] { await factory.AddEmployeeAsync(manager), await factory.AddManagerAsync() })
        {
            var other = factory.ClientFor(stranger);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/leave-requests/{leaveId}/attachments")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/leave-requests/{leaveId}/attachments/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.UploadAsync(leaveId, Pdf)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/api/leave-requests/{leaveId}/attachments/{id}")).StatusCode);
        }
    }

    [Fact]
    public async Task A_file_that_is_not_what_it_says_is_refused()
    {
        var client = factory.ClientFor(employee);
        var leaveId = await client.CreateLeaveAsync(Monday);

        var response = await client.UploadAsync(leaveId, "<script>"u8.ToArray());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("INVALID_ATTACHMENT", await response.ErrorCodeAsync());
    }

    [Fact]
    public async Task Files_can_only_be_deleted_while_the_request_is_pending()
    {
        var client = factory.ClientFor(employee);
        var leaveId = await client.CreateLeaveAsync(Monday);
        var first = (await (await client.UploadAsync(leaveId, Pdf)).DataAsync()).GetProperty("id").GetGuid();
        var second = (await (await client.UploadAsync(leaveId, Pdf)).DataAsync()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/leave-requests/{leaveId}/attachments/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/leave-requests/{leaveId}/attachments/{first}")).StatusCode);

        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{leaveId}/approve", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/leave-requests/{leaveId}/attachments/{second}")).StatusCode);
    }

    private WebApplicationFactory<Program> WithFolder(string folder)
    {
        return factory.WithWebHostBuilder(builder => builder.UseSetting("ATTACHMENTS_DIR", folder));
    }
}
