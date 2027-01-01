using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LeaveManagement.API.Data;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Infrastructure;

/// <summary>Users and requests written straight to the database, and clients that are already signed in.</summary>
internal static class TestData
{
    /// <summary>The year of <see cref="NextMonday"/>, so that its leave comes from the balances, also in December.</summary>
    public static int BalanceYear => NextMonday().Year;

    public static async Task<User> AddManagerAsync(this LeaveApiFactory factory, int? maxAwayPerDay = null)
    {
        var user = NewUser(UserRole.Manager);
        await factory.QueryAsync(async db =>
        {
            db.Users.Add(user);
            db.ManagerProfiles.Add(new ManagerProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                FirstName = "Test",
                LastName = "Manager",
                Department = "Engineering",
                MaxAwayPerDay = maxAwayPerDay
            });
            db.EmployeeProfiles.Add(new EmployeeProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                FirstName = "Test",
                LastName = "Manager",
                Department = "Engineering",
                BalanceYear = BalanceYear,
                JoinedAt = DateTime.UtcNow
            });
            return await db.SaveChangesAsync();
        });
        return user;
    }

    public static async Task<User> AddEmployeeAsync(this LeaveApiFactory factory, User? manager = null, int annual = 10, int sick = 5, string firstName = "Test")
    {
        var user = NewUser(UserRole.Employee);
        await factory.QueryAsync(async db =>
        {
            db.Users.Add(user);
            db.EmployeeProfiles.Add(new EmployeeProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                FirstName = firstName,
                LastName = "Employee",
                Department = "Engineering",
                ManagerId = manager?.Id,
                BalanceYear = BalanceYear,
                AnnualLeaveBalance = annual,
                SickLeaveBalance = sick,
                JoinedAt = DateTime.UtcNow
            });
            return await db.SaveChangesAsync();
        });
        return user;
    }

    public static async Task<string> AddInvitationAsync(
        this LeaveApiFactory factory,
        UserRole role = UserRole.Employee,
        Guid? managerId = null,
        DateTime? expiresAt = null)
    {
        var code = $"INV-{Guid.NewGuid():N}";
        var now = DateTime.UtcNow;
        await factory.QueryAsync(async db =>
        {
            db.Invitations.Add(new Invitation
            {
                Id = Guid.NewGuid(),
                Code = code,
                Role = role,
                ManagerId = managerId,
                CreatedByUserId = IdentityModel.SeedHrAdminId,
                CreatedAt = now,
                ExpiresAt = expiresAt ?? now.AddDays(7)
            });
            return await db.SaveChangesAsync();
        });
        return code;
    }

    public static async Task<HttpClient> HrAdminClientAsync(this LeaveApiFactory factory)
    {
        var admin = await factory.QueryAsync(db => db.Users.SingleAsync(u => u.Id == IdentityModel.SeedHrAdminId));
        return factory.ClientFor(admin);
    }

    /// <summary>A client with a valid access token, without the slow password check of a login.</summary>
    public static HttpClient ClientFor(this LeaveApiFactory factory, User user)
    {
        var client = factory.CreateClient();
        var token = factory.Services.GetRequiredService<TokenService>().CreateAccessToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<T> QueryAsync<T>(this LeaveApiFactory factory, Func<LeaveManagementDbContext, Task<T>> query)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>());
    }

    public static Task<EmployeeProfile> ProfileAsync(this LeaveApiFactory factory, User employee)
    {
        return factory.QueryAsync(db => db.EmployeeProfiles.SingleAsync(profile => profile.UserId == employee.Id));
    }

    public static Task<HttpResponseMessage> RequestLeaveAsync(
        this HttpClient client, DateOnly start, DateOnly? end = null, string leaveType = "Annual")
    {
        return client.PostAsJsonAsync("/api/leave-requests", new
        {
            leaveType,
            startDate = start,
            endDate = end ?? start,
            reason = "Test leave"
        });
    }

    public static async Task<Guid> CreateLeaveAsync(
        this HttpClient client, DateOnly start, DateOnly? end = null, string leaveType = "Annual")
    {
        var response = await client.RequestLeaveAsync(start, end, leaveType);
        return (await response.DataAsync()).GetProperty("id").GetGuid();
    }

    /// <summary>
    /// One to two weeks from now, so the days after it are working days of the future too. The three weeks from it are in one
    /// year, whose balance pays for all of them.
    /// </summary>
    public static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);
        if (day.AddDays(27).Year != day.Year)
        {
            day = new DateOnly(day.Year + 1, 1, 1);
        }

        while (day.DayOfWeek != DayOfWeek.Monday)
        {
            day = day.AddDays(1);
        }

        return day;
    }

    /// <summary>Sends the content as a PDF, whatever it is.</summary>
    public static async Task<HttpResponseMessage> UploadAsync(this HttpClient client, Guid leaveRequestId, byte[] content)
    {
        using var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        using var form = new MultipartFormDataContent { { file, "file", "note.pdf" } };
        return await client.PostAsync($"/api/leave-requests/{leaveRequestId}/attachments", form);
    }

    public static async Task<JsonElement> DataAsync(this HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
    }

    public static async Task<string?> ErrorCodeAsync(this HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
    }

    private static User NewUser(UserRole role)
    {
        return new User
        {
            Id = Guid.NewGuid(),
            Username = $"{role}.{Guid.NewGuid():N}",
            PasswordHash = "not a hash, nobody logs in with it",
            Role = role,
            CreatedAt = DateTime.UtcNow
        };
    }
}
