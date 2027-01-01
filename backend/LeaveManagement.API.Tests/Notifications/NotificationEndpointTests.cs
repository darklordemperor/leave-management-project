using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class NotificationEndpointTests : IClassFixture<LeaveApiFactory>
{
    private readonly LeaveApiFactory factory;

    public NotificationEndpointTests(LeaveApiFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Get_notifications_returns_only_own_unread_first_then_created_desc()
    {
        await factory.ResetDatabaseAsync();
        var userId = await SeedEmployeeAsync("employee.notifications", "Blue-Kettle-42");
        var otherUserId = await SeedEmployeeAsync("employee.other.notifications", "Blue-Kettle-42");
        var newestRead = await SeedNotificationAsync(userId, "newest read", isRead: true, DateTime.UtcNow.AddMinutes(-1));
        var olderUnread = await SeedNotificationAsync(userId, "older unread", isRead: false, DateTime.UtcNow.AddMinutes(-10));
        await SeedNotificationAsync(otherUserId, "not yours", isRead: false, DateTime.UtcNow);
        var client = await CreateAuthenticatedClientAsync("employee.notifications", "Blue-Kettle-42");

        var response = await client.GetAsync("/api/notifications");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.True(json.RootElement.GetProperty("success").GetBoolean());
        var notifications = json.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().ToList();

        Assert.Equal(1, json.RootElement.GetProperty("data").GetProperty("unreadCount").GetInt32());
        Assert.Equal(2, notifications.Count);
        Assert.Equal(olderUnread.ToString(), notifications[0].GetProperty("id").GetString());
        Assert.False(notifications[0].GetProperty("isRead").GetBoolean());
        Assert.Equal(newestRead.ToString(), notifications[1].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Mark_read_and_read_all_update_only_own_notifications()
    {
        await factory.ResetDatabaseAsync();
        var userId = await SeedEmployeeAsync("employee.read", "Blue-Kettle-42");
        var otherUserId = await SeedEmployeeAsync("employee.other.read", "Blue-Kettle-42");
        var ownOne = await SeedNotificationAsync(userId, "one", isRead: false, DateTime.UtcNow.AddMinutes(-3));
        var ownTwo = await SeedNotificationAsync(userId, "two", isRead: false, DateTime.UtcNow.AddMinutes(-2));
        var other = await SeedNotificationAsync(otherUserId, "other", isRead: false, DateTime.UtcNow.AddMinutes(-1));
        var client = await CreateAuthenticatedClientAsync("employee.read", "Blue-Kettle-42");

        var markOne = await client.PatchAsync($"/api/notifications/{ownOne}/read", null);
        var markOther = await client.PatchAsync($"/api/notifications/{other}/read", null);
        var markAll = await client.PatchAsync("/api/notifications/read-all", null);

        Assert.Equal(HttpStatusCode.OK, markOne.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, markOther.StatusCode);
        Assert.Equal(HttpStatusCode.OK, markAll.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        Assert.True((await db.Notifications.FindAsync(ownOne))!.IsRead);
        Assert.True((await db.Notifications.FindAsync(ownTwo))!.IsRead);
        Assert.False((await db.Notifications.FindAsync(other))!.IsRead);
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string username, string password)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        var json = await JsonDocument.ParseAsync(await login.Content.ReadAsStreamAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("data").GetProperty("accessToken").GetString());
        return client;
    }

    private async Task<Guid> SeedEmployeeAsync(string username, string password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var userId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = userId,
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Role = UserRole.Employee,
            CreatedAt = DateTime.UtcNow
        });
        db.EmployeeProfiles.Add(new EmployeeProfile
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FirstName = "Notification",
            LastName = "Owner",
            Department = "Engineering",
            BalanceYear = TestData.BalanceYear,
            JoinedAt = DateTime.UtcNow.AddMonths(-3)
        });
        await db.SaveChangesAsync();
        return userId;
    }

    private async Task<Guid> SeedNotificationAsync(Guid userId, string message, bool isRead, DateTime createdAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
        var notificationId = Guid.NewGuid();
        db.Notifications.Add(new Notification
        {
            Id = notificationId,
            UserId = userId,
            Message = message,
            Type = NotificationType.RequestRejected,
            IsRead = isRead,
            CreatedAt = createdAt
        });
        await db.SaveChangesAsync();
        return notificationId;
    }
}
