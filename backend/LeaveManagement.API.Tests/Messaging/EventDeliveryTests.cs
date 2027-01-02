using System.Net.Http.Json;
using System.Text;
using Confluent.Kafka;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Messaging;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.Kafka;

namespace LeaveManagement.API.Tests.Messaging;

/// <summary>The whole way: API, outbox, a real Kafka, consumer, notification, and the browser of the employee.</summary>
public sealed class EventDeliveryTests(EventDeliveryTests.RunningApi api) : IClassFixture<EventDeliveryTests.RunningApi>
{
    private static readonly DateOnly Day = new(2027, 5, 3);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private LeaveApiFactory Factory => api.Factory;

    [Fact]
    public async Task A_decision_reaches_the_employee_who_is_online_once()
    {
        var (employee, manager, requestId) = await PendingRequestAsync();
        List<NotificationPayload> received = [];
        await using var browser = await ConnectAsync(employee, received);

        (await Factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{requestId}/approve", null))
            .EnsureSuccessStatusCode();

        await UntilAsync(() => Task.FromResult(received.Count > 0));
        var saved = await NotificationsAsync(employee);
        Assert.Equal(requestId, Assert.Single(saved).LeaveRequestId);
        Assert.Equal(saved[0].Id, received[0].Id);

        // As if the API had stopped between sending the event and marking it, or somebody sends a dead letter again
        await Factory.QueryAsync(db => db.OutboxEvents.Where(e => e.EventId == saved[0].Id)
            .ExecuteUpdateAsync(set => set.SetProperty(e => e.PublishedAt, (DateTime?)null)));
        await UntilAsync(() => Factory.QueryAsync(db => db.OutboxEvents.AllAsync(e => e.PublishedAt != null)));
        await DecideAnotherAsync(employee, manager);

        Assert.Equal(2, (await NotificationsAsync(employee)).Count);
        await UntilAsync(() => Task.FromResult(received.Count >= 2));
        Assert.Equal(2, received.Count);
    }

    [Fact]
    public async Task Events_that_cannot_be_handled_become_dead_letters_and_block_nobody()
    {
        var (employee, manager, _) = await PendingRequestAsync();
        var key = employee.Id.ToString();
        // PostgreSQL cannot store the character 0
        var broken = new LeaveEvent(
            Guid.NewGuid(), LeaveEventType.Rejected, Guid.NewGuid(), Guid.NewGuid(), default, Day, Day, 30, "\0", DateTime.UtcNow);

        // The same key, so they are in the same partition before the event of the good request
        await api.Producer.ProduceAsync(LeaveEvent.Topic, new() { Key = key, Value = "{ not json" });
        await api.Producer.ProduceAsync(LeaveEvent.Topic, new() { Key = key, Value = broken.ToJson() });
        await DecideAnotherAsync(employee, manager);

        Assert.Single(await NotificationsAsync(employee));
        var letters = ReadDeadLetters(2);
        Assert.Equal(["{ not json", broken.ToJson()], letters.Select(letter => letter.Value));
        Assert.Contains("invalid byte sequence", Encoding.UTF8.GetString(letters[1].Headers.GetLastBytes("error")));
        // HR sees both
        Assert.Equal(2, await Factory.QueryAsync(db => db.DeadLetters.CountAsync()));
        Assert.True(await Factory.QueryAsync(db => db.DeadLetters.AnyAsync(letter => letter.Id == broken.Id)));
    }

    private async Task<(User Employee, User Manager, Guid RequestId)> PendingRequestAsync()
    {
        var manager = await Factory.AddManagerAsync();
        var employee = await Factory.AddEmployeeAsync(manager);
        return (employee, manager, await Factory.ClientFor(employee).CreateLeaveAsync(Day));
    }

    /// <summary>Returns when the notification is there, so everything before it has been handled as well.</summary>
    private async Task DecideAnotherAsync(User employee, User manager)
    {
        var id = await Factory.ClientFor(employee).CreateLeaveAsync(Day.AddDays(1));
        (await Factory.ClientFor(manager).PatchAsJsonAsync(
            $"/api/leave-requests/{id}/reject", new { rejectionReason = "Too many people are away." })).EnsureSuccessStatusCode();
        await UntilAsync(async () => (await NotificationsAsync(employee)).Any(n => n.LeaveRequestId == id));
    }

    private Task<List<Notification>> NotificationsAsync(User employee)
    {
        return Factory.QueryAsync(db => db.Notifications.AsNoTracking().Where(n => n.UserId == employee.Id).ToListAsync());
    }

    private async Task<HubConnection> ConnectAsync(User employee, List<NotificationPayload> received)
    {
        var token = Factory.Services.GetRequiredService<TokenService>().CreateAccessToken(employee);
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(Factory.Server.BaseAddress, "hubs/notifications"), options =>
            {
                options.HttpMessageHandlerFactory = _ => Factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
        connection.On<NotificationPayload>("ReceiveNotification", received.Add);
        await connection.StartAsync();
        return connection;
    }

    private List<Message<string, string>> ReadDeadLetters(int count)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = Factory.KafkaBootstrapServers,
            GroupId = Guid.NewGuid().ToString(),
            AutoOffsetReset = AutoOffsetReset.Earliest
        }).Build();
        consumer.Subscribe(KafkaTopics.DeadLetters);

        List<Message<string, string>> letters = [];
        while (letters.Count < count && consumer.Consume(Patience) is { } result)
        {
            letters.Add(result.Message);
        }

        consumer.Close();
        return letters;
    }

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(Patience);
        while (!await condition())
        {
            await Task.Delay(50, timeout.Token);
        }
    }

    public sealed class RunningApi : IAsyncLifetime
    {
        private readonly KafkaContainer kafka = new KafkaBuilder("apache/kafka:3.9.2").Build();

        public LeaveApiFactory Factory { get; private set; } = null!;
        public IProducer<string, string> Producer => Factory.Services.GetRequiredService<IProducer<string, string>>();

        public async Task InitializeAsync()
        {
            await kafka.StartAsync();
            Factory = new LeaveApiFactory { KafkaBootstrapServers = kafka.GetBootstrapAddress() };
            await Factory.InitializeAsync();
            await Factory.Services.GetRequiredService<LeaveEventConsumer>().StartAsync(default);
            await Factory.Services.GetRequiredService<OutboxPublisher>().StartAsync(default);
        }

        public async Task DisposeAsync()
        {
            await Factory.Services.GetRequiredService<OutboxPublisher>().StopAsync(default);
            await Factory.Services.GetRequiredService<LeaveEventConsumer>().StopAsync(default);
            await Factory.DisposeAsync();
            await kafka.DisposeAsync();
        }
    }
}
