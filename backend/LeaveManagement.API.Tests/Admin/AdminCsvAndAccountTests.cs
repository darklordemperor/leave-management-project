using System.Text;
using LeaveManagement.Admin;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LeaveManagement.API.Tests.Admin;

public sealed class AdminCsvAndAccountTests
{
    [Fact]
    public async Task Streaming_csv_writes_utf8_bom_and_supports_thai_headers()
    {
        var users = new Mock<IUserDirectory>();
        var staff = new Mock<IStaffDirectory>();
        staff.Setup(s => s.ReadLeaveRequestsForReportAsync(null, null, null, null, It.IsAny<CancellationToken>()))
            .Returns(() => new IReadOnlyList<LeaveReportRow>[] { [
                new LeaveReportRow(
                    Guid.Parse("22222222-2222-2222-2222-222222222222"),
                    Guid.Parse("33333333-3333-3333-3333-333333333333"),
                    "สมชาย ใจดี",
                    "วิศวกรรม",
                    "Annual",
                    new DateOnly(2027, 4, 1),
                    new DateOnly(2027, 4, 2),
                    2m,
                    "FullDay",
                    "Approved",
                    "พักผ่อนประจำปี",
                    null,
                    new DateTime(2027, 3, 20, 0, 0, 0, DateTimeKind.Utc))
            ] }.ToAsyncEnumerable());

        var service = new AdminService(users.Object, staff.Object, Mock.Of<IDepartmentDirectory>());

        using var enStream = new MemoryStream();
        await service.WriteLeaveRequestsCsvAsync(enStream, null, null, null, null, "en", CancellationToken.None);
        var enBytes = enStream.ToArray();
        Assert.Equal([0xEF, 0xBB, 0xBF], enBytes[..3]);
        var enText = Encoding.UTF8.GetString(enBytes, 3, enBytes.Length - 3);
        Assert.StartsWith("Id,EmployeeName,Department,", enText);
        Assert.Contains("สมชาย ใจดี", enText);

        using var thStream = new MemoryStream();
        await service.WriteLeaveRequestsCsvAsync(thStream, null, null, null, null, "th", CancellationToken.None);
        var thBytes = thStream.ToArray();
        Assert.Equal([0xEF, 0xBB, 0xBF], thBytes[..3]);
        var thText = Encoding.UTF8.GetString(thBytes, 3, thBytes.Length - 3);
        Assert.StartsWith("รหัส,ชื่อพนักงาน,แผนก,", thText);
    }

    [Fact]
    public async Task Deactivating_user_revokes_tokens_and_blocks_login_while_unlock_clears_lockout()
    {
        var repo = new Mock<IAuthRepository>();
        var tx = new Mock<ITransactionRunner>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JWT_SECRET"] = "test-secret-key-at-least-32-characters-long"
        }).Build();

        var hrId = Guid.NewGuid();
        var empId = Guid.NewGuid();
        var employee = new User
        {
            Id = empId,
            Username = "alice",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Blue-Kettle-42"),
            Role = UserRole.Employee,
            IsActive = true,
            FailedLoginAttempts = 5,
            LockoutEndUtc = DateTime.UtcNow.AddMinutes(10),
            CreatedAt = DateTime.UtcNow
        };

        repo.Setup(r => r.FindUserByIdAsync(empId, It.IsAny<CancellationToken>())).ReturnsAsync(employee);
        repo.Setup(r => r.LockUserAsync(empId, It.IsAny<CancellationToken>())).ReturnsAsync(employee);
        repo.Setup(r => r.LockActiveHrAdminsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        repo.Setup(r => r.FindUserByUsernameAsync("alice", It.IsAny<CancellationToken>())).ReturnsAsync(employee);
        repo.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        repo.Setup(r => r.RevokeAllRefreshTokensForUserAsync(empId, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        tx.Setup(t => t.RunAsync(It.IsAny<Func<CancellationToken, Task<(bool, string?)>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<(bool, string?)>> work, CancellationToken token) => work(token));

        var service = new AuthService(repo.Object, [], [], [], Mock.Of<IDepartmentDirectory>(), tx.Object, new TokenService(config), config,
            Mock.Of<IHostEnvironment>(e => e.EnvironmentName == "Testing"),
            new TwoFactorService(repo.Object, tx.Object, config, new SecretBox(config), NullLogger<TwoFactorService>.Instance),
            NullLogger<AuthService>.Instance);

        // Self-deactivation is blocked
        var (selfFound, selfError) = await service.SetActiveStatusAsync(hrId, hrId, new SetUserStatusRequest(false), CancellationToken.None);
        Assert.True(selfFound);
        Assert.NotNull(selfError);

        // Unlock clears lockout
        Assert.True(await service.UnlockAccountAsync(empId, CancellationToken.None));
        Assert.Equal(0, employee.FailedLoginAttempts);
        Assert.Null(employee.LockoutEndUtc);

        // Deactivate revokes tokens and blocks login
        var (found, error) = await service.SetActiveStatusAsync(hrId, empId, new SetUserStatusRequest(false), CancellationToken.None);
        Assert.True(found);
        Assert.Null(error);
        Assert.False(employee.IsActive);
        Assert.NotNull(employee.DeactivatedAt);
        repo.Verify(r => r.RevokeAllRefreshTokensForUserAsync(empId, It.IsAny<CancellationToken>()), Times.Once);

        var login = await service.LoginAsync(
            new LoginRequest("alice", "Blue-Kettle-42"), new ClientInfo("127.0.0.1", null), CancellationToken.None);
        Assert.Null(login.Tokens);
        Assert.Equal(LoginStatus.Deactivated, login.Status);
    }
}
