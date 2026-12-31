using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.Api;

public sealed class Phase3FeatureTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    [Fact]
    public async Task Attachments_delegation_policy_ical_analytics_reminders_and_lockout_work()
    {
        await factory.ResetDatabaseAsync();
        var admin = await factory.HrAdminClientAsync();
        var manager1 = await factory.AddManagerAsync();
        var manager2 = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager1, annual: 10, sick: 5);
        var empClient = factory.ClientFor(employee);
        var mgr1Client = factory.ClientFor(manager1);
        var mgr2Client = factory.ClientFor(manager2);

        // 1. Leave Policy: set 5 days advance notice for Annual leave
        var policyRes = await admin.PutAsJsonAsync("/api/leave-policy", new
        {
            defaultAnnualDays = 12,
            defaultSickDays = 6,
            annualMinNoticeDays = 5,
            sickAttachmentThresholdDays = 2
        });
        Assert.Equal(HttpStatusCode.OK, policyRes.StatusCode);

        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        var tooSoon = await empClient.RequestLeaveAsync(tomorrow, tomorrow, "Annual");
        Assert.Equal(HttpStatusCode.BadRequest, tooSoon.StatusCode);

        // Create a valid request 14 days from now
        var futureDay = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);
        while (futureDay.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            futureDay = futureDay.AddDays(1);
        }

        var leaveId = await empClient.CreateLeaveAsync(futureDay, futureDay, "Annual");

        // 2. Attachments: upload PDF with valid magic bytes, list, download
        using var form = new MultipartFormDataContent();
        var pdfBytes = "%PDF-1.4\n%test"u8.ToArray();
        var fileContent = new ByteArrayContent(pdfBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileContent, "file", "medical-note.pdf");

        var upload = await empClient.PostAsync($"/api/leave-requests/{leaveId}/attachments", form);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var attId = (await upload.DataAsync()).GetProperty("id").GetGuid();

        var listAtt = await mgr1Client.GetAsync($"/api/leave-requests/{leaveId}/attachments");
        Assert.Equal(HttpStatusCode.OK, listAtt.StatusCode);
        Assert.Single((await listAtt.DataAsync()).EnumerateArray());

        var dl = await mgr1Client.GetAsync($"/api/leave-requests/{leaveId}/attachments/{attId}");
        Assert.Equal(HttpStatusCode.OK, dl.StatusCode);
        Assert.Equal(pdfBytes, await dl.Content.ReadAsByteArrayAsync());

        // 3. Manager Delegation: manager1 delegates to manager2, manager2 can approve!
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var delRes = await mgr1Client.PostAsJsonAsync("/api/team/delegations", new
        {
            delegateUsername = manager2.Username,
            startDate = today.AddDays(-1),
            endDate = today.AddDays(5)
        });
        Assert.Equal(HttpStatusCode.OK, delRes.StatusCode);

        var delegateApprove = await mgr2Client.PatchAsync($"/api/leave-requests/{leaveId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, delegateApprove.StatusCode);

        // 4. iCal Feed
        var tokenRes = await mgr1Client.GetAsync("/api/team/calendar/feed-token");
        Assert.Equal(HttpStatusCode.OK, tokenRes.StatusCode);
        var feedPath = (await tokenRes.DataAsync()).GetProperty("feedPath").GetString()!;
        var icsRes = await factory.CreateClient().GetAsync(feedPath);
        Assert.Equal(HttpStatusCode.OK, icsRes.StatusCode);
        var icsText = await icsRes.Content.ReadAsStringAsync();
        Assert.Contains("BEGIN:VCALENDAR", icsText);
        Assert.Contains("BEGIN:VEVENT", icsText);

        // 5. Analytics Summary
        var analyticsRes = await admin.GetAsync($"/api/admin/analytics/summary?year={futureDay.Year}");
        Assert.Equal(HttpStatusCode.OK, analyticsRes.StatusCode);
        var analytics = await analyticsRes.DataAsync();
        Assert.Equal(1, analytics.GetProperty("approvedRequests").GetInt32());

        // 6. Manager SLA Reminder Job: backdate a pending request > 48h and run job
        var staleDay = futureDay.AddDays(7);
        while (staleDay.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            staleDay = staleDay.AddDays(1);
        }

        var staleId = await empClient.CreateLeaveAsync(staleDay, staleDay, "Sick");
        await factory.QueryAsync(async db =>
        {
            var req = await db.LeaveRequests.SingleAsync(r => r.Id == staleId);
            req.CreatedAt = DateTime.UtcNow.AddHours(-60);
            return await db.SaveChangesAsync();
        });

        var reminderJob = new LeaveRequestReminderService(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<LeaveRequestReminderService>.Instance);
        Assert.Equal(1, await reminderJob.SendRemindersAsync(default));
        // Second run is idempotent -> 0 new reminders
        Assert.Equal(0, await reminderJob.SendRemindersAsync(default));

        // 7. Account Lockout & Login History
        var invite = await factory.AddInvitationAsync(UserRole.Employee);
        var anon = factory.CreateClient();
        await anon.PostAsJsonAsync("/api/auth/register", new
        {
            username = "lockout.user",
            password = "CorrectPassword@123",
            registerKey = invite,
            role = "Employee",
            firstName = "Lock",
            lastName = "Test",
            department = "Sec"
        });

        HttpResponseMessage last = null!;
        for (var i = 0; i < 5; i++)
        {
            last = await anon.PostAsJsonAsync("/api/auth/login", new
            {
                username = "lockout.user",
                password = "WrongPassword@999"
            });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", await last.ErrorCodeAsync());

        var history = await admin.GetAsync("/api/admin/login-history");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        var attempts = (await history.DataAsync()).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(attempts, a => a.GetProperty("username").GetString() == "lockout.user"
                                       && a.GetProperty("failureReason").GetString() == "AccountLocked");
    }
}
