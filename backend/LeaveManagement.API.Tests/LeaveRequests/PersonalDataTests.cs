using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using System.IO.Compression;
using System.Text.Json;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class PersonalDataTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_file_has_the_own_data_and_nothing_of_others()
    {
        var manager = await factory.AddManagerAsync();
        var client = factory.ClientFor(await factory.AddEmployeeAsync(manager, firstName: "สมชาย"));
        var id = await client.CreateLeaveAsync(Monday, leaveType: "Sick");
        (await client.UploadAsync(id, "%PDF-1.4 mine"u8.ToArray())).EnsureSuccessStatusCode();
        (await factory.ClientFor(manager).PostAsJsonAsync($"/api/leave-requests/{id}/comments", new { text = "Get well" }))
            .EnsureSuccessStatusCode();
        var other = factory.ClientFor(await factory.AddEmployeeAsync(manager));
        await other.CreateLeaveAsync(Monday.AddDays(1));

        (await client.PostAsJsonAsync("/api/leave-drafts", new { reason = "Maybe later" })).EnsureSuccessStatusCode();

        var response = await client.GetAsync("/api/my-data");

        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        await using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync());
        Assert.Contains("สมชาย", await ReadAsync(zip, "profile.json"));
        using var requests = JsonDocument.Parse(await ReadAsync(zip, "leave-requests.json"));
        Assert.Equal(id, Assert.Single(requests.RootElement.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Contains("LeaveTaken", await ReadAsync(zip, "balance-history.json"));
        Assert.Contains("Get well", await ReadAsync(zip, "comments.json"));
        Assert.Contains("Maybe later", await ReadAsync(zip, "drafts.json"));
        var file = Assert.Single(zip.Entries, entry => entry.FullName.StartsWith($"files/{id}/", StringComparison.Ordinal));
        Assert.EndsWith("-note.pdf", file.FullName);
        Assert.Equal("%PDF-1.4 mine", await ReadAsync(zip, file.FullName));
    }

    [Fact]
    public async Task HR_admins_without_a_profile_get_their_account()
    {
        var admin = await factory.HrAdminClientAsync();

        await using var zip = new ZipArchive(await (await admin.GetAsync("/api/my-data")).Content.ReadAsStreamAsync());

        Assert.Contains("hradmin", await ReadAsync(zip, "profile.json"));
        Assert.Equal("[]", await ReadAsync(zip, "leave-requests.json"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/my-data")).StatusCode);
    }

    private static async Task<string> ReadAsync(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(await zip.GetEntry(name)!.OpenAsync());
        return await reader.ReadToEndAsync();
    }
}
