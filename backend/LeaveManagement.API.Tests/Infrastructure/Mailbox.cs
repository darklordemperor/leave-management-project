using System.Collections.Concurrent;
using LeaveManagement.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Infrastructure;

/// <summary>Takes the emails instead of a mail server.</summary>
internal sealed class Mailbox : INotificationEmailSender
{
    private readonly ConcurrentQueue<(string Address, string Subject, string Text)> emails = [];

    /// <summary>In the order in which they arrived.</summary>
    public IReadOnlyList<(string Address, string Subject, string Text)> Emails => [.. emails];

    /// <summary>What sending an email throws, or null.</summary>
    public Exception? Failure { get; set; }

    public int Attempts { get; private set; }

    public Task SendAsync(
        string toAddress, string subject, string plainTextBody, string htmlBody, CancellationToken cancellationToken)
    {
        Attempts++;
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        emails.Enqueue((toAddress, subject, plainTextBody));
        return Task.CompletedTask;
    }
}

internal static class MailboxExtensions
{
    /// <summary>The same API and database, but with emails.</summary>
    public static WebApplicationFactory<Program> WithMailbox(this LeaveApiFactory factory, Mailbox mailbox)
    {
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("APP_BASE_URL", "https://leave.example.com/");
            builder.UseSetting("SMTP_HOST", "nowhere");
            builder.ConfigureTestServices(services => services.AddSingleton<INotificationEmailSender>(mailbox));
        });
    }

    /// <summary>Sends what waits, as the background service would at this time.</summary>
    public static Task<int> SendWaitingAsync(this WebApplicationFactory<Program> app, DateTime? now = null)
    {
        return app.Services.GetRequiredService<OutgoingMessageSender>()
            .SendDueAsync(now ?? DateTime.UtcNow.AddSeconds(1), CancellationToken.None);
    }

    public static async Task InScopeAsync(
        this WebApplicationFactory<Program> app, Func<IServiceProvider, Task> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await work(scope.ServiceProvider);
    }
}
