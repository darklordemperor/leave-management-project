using System.Net;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;

namespace LeaveManagement.API.Tests.Api;

public sealed class PagingTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateTime Now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Pages_of_leave_requests_contain_every_request_once_and_newest_first()
    {
        var employee = await factory.AddEmployeeAsync();
        // Pairs with the same time, so a page can end between two of them
        await factory.QueryAsync(async db =>
        {
            db.LeaveRequests.AddRange(Enumerable.Range(0, 7).Select(i => new LeaveRequest
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Id,
                LeaveType = LeaveType.Annual,
                StartDate = new DateOnly(2027, 1, 1).AddDays(i),
                EndDate = new DateOnly(2027, 1, 1).AddDays(i),
                Days = 1,
                IdempotencyKey = Guid.NewGuid().ToString(),
                CreatedAt = Now.AddMinutes(-(i / 2)),
                UpdatedAt = Now,
                ExpiresAt = Now
            }));
            return await db.SaveChangesAsync();
        });

        var items = await ReadAllAsync(factory.ClientFor(employee), "/api/leave-requests?limit=3", pages: 3);

        Assert.Equal(7, items.Select(item => item.GetProperty("id").GetGuid()).Distinct().Count());
        var times = items.Select(item => item.GetProperty("createdAt").GetDateTime()).ToList();
        Assert.Equal(times.OrderDescending(), times);
    }

    [Fact]
    public async Task Pages_of_notifications_go_from_unread_to_read()
    {
        var employee = await factory.AddEmployeeAsync();
        await factory.QueryAsync(async db =>
        {
            db.Notifications.AddRange(Enumerable.Range(0, 7).Select(i => new Notification
            {
                Id = Guid.NewGuid(),
                UserId = employee.Id,
                Message = i.ToString(),
                Type = NotificationType.RequestApproved,
                IsRead = i % 2 == 0,
                CreatedAt = Now.AddMinutes(-i)
            }));
            return await db.SaveChangesAsync();
        });

        var items = await ReadAllAsync(factory.ClientFor(employee), "/api/notifications?limit=2", pages: 4);

        Assert.Equal(["1", "3", "5", "0", "2", "4", "6"], items.Select(item => item.GetProperty("message").GetString()));
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=101")]
    [InlineData("cursor=nonsense")]
    [InlineData("cursor=%21%21")]
    public async Task An_invalid_page_is_refused(string query)
    {
        var client = factory.ClientFor(await factory.AddEmployeeAsync());

        foreach (var list in new[] { "leave-requests", "notifications" })
        {
            var response = await client.GetAsync($"/api/{list}?{query}");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("INVALID_PAGE", await response.ErrorCodeAsync());
        }
    }

    private static async Task<List<JsonElement>> ReadAllAsync(HttpClient client, string url, int pages)
    {
        List<JsonElement> items = [];
        string? cursor = null;
        for (var page = 1; page <= pages; page++)
        {
            var data = await (await client.GetAsync($"{url}&cursor={cursor}")).DataAsync();
            items.AddRange(data.GetProperty("items").EnumerateArray());
            cursor = data.GetProperty("nextCursor").GetString();
            Assert.Equal(page == pages, cursor is null);
        }

        return items;
    }
}
