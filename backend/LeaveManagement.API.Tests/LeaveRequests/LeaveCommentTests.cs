using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class LeaveCommentTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Monday = TestData.NextMonday();

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Both_sides_talk_and_only_the_others_are_notified()
    {
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var (client, managerClient) = (factory.ClientFor(employee), factory.ClientFor(manager));
        var id = await client.CreateLeaveAsync(Monday);

        await CommentAsync(client, id, "Can I also have the day after?");
        Assert.Equal([manager.Id], await RecipientsAsync());
        await CommentAsync(managerClient, id, "  Only until noon.  ");
        Assert.Equal([manager.Id, employee.Id], await RecipientsAsync());
        await CommentAsync(await factory.HrAdminClientAsync(), id, "Fine with HR.");
        await CommentAsync(client, id, "Thank you");
        Assert.Contains(IdentityModel.SeedHrAdminId, (await RecipientsAsync()).TakeLast(2));

        var first = await (await managerClient.GetAsync($"/api/leave-requests/{id}/comments?limit=3")).DataAsync();
        Assert.Equal(
            ["Thank you", "Fine with HR.", "Only until noon."],
            first.GetProperty("items").EnumerateArray().Select(comment => comment.GetProperty("text").GetString()));
        Assert.True(first.GetProperty("items")[2].GetProperty("isOwn").GetBoolean());
        Assert.Equal("hradmin", first.GetProperty("items")[1].GetProperty("authorName").GetString());
        var cursor = first.GetProperty("nextCursor").GetString();
        var rest = await (await managerClient.GetAsync(
            $"/api/leave-requests/{id}/comments?limit=3&cursor={Uri.EscapeDataString(cursor!)}")).DataAsync();
        Assert.Single(rest.GetProperty("items").EnumerateArray());
        var request = await (await client.GetAsync($"/api/leave-requests/{id}")).DataAsync();
        Assert.Equal(4, request.GetProperty("commentCount").GetInt32());

        // What people wrote stays out of Kafka
        var payloads = await factory.QueryAsync(db => db.OutboxEvents.Select(e => e.Payload).ToListAsync());
        Assert.DoesNotContain(payloads, payload => payload.Contains("noon", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Strangers_see_nothing_and_a_comment_needs_text()
    {
        var client = factory.ClientFor(await factory.AddEmployeeAsync());
        var id = await client.CreateLeaveAsync(Monday);

        foreach (var stranger in new[] { await factory.AddEmployeeAsync(), await factory.AddManagerAsync() })
        {
            var strangerClient = factory.ClientFor(stranger);
            Assert.Equal(HttpStatusCode.NotFound, (await strangerClient.GetAsync($"/api/leave-requests/{id}/comments")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(strangerClient, id, "Hello")).StatusCode);
        }

        Assert.Equal("INVALID_COMMENT", await (await PostAsync(client, id, "  ")).ErrorCodeAsync());
        Assert.Equal("INVALID_COMMENT", await (await PostAsync(client, id, new string('x', 1001))).ErrorCodeAsync());

        // Without a manager HR hears about it
        await CommentAsync(client, id, "Anybody there?");
        Assert.Equal([IdentityModel.SeedHrAdminId], await RecipientsAsync());
    }

    private async Task<List<Guid>> RecipientsAsync()
    {
        var payloads = await factory.QueryAsync(db => db.OutboxEvents.OrderBy(e => e.Sequence).Select(e => e.Payload).ToListAsync());
        return
        [
            .. payloads.Select(LeaveEvent.FromJson)
                .Where(e => e.Type == LeaveEventType.CommentAdded)
                .Select(e => e.RecipientUserId!.Value)
        ];
    }

    private static async Task CommentAsync(HttpClient client, Guid id, string text)
    {
        (await PostAsync(client, id, text)).EnsureSuccessStatusCode();
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid id, string text)
    {
        return client.PostAsJsonAsync($"/api/leave-requests/{id}/comments", new { text });
    }
}
