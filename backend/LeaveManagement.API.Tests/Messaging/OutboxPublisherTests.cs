using System.Collections.Concurrent;
using Confluent.Kafka;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace LeaveManagement.API.Tests.Messaging;

public sealed class OutboxPublisherTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    private static readonly DateOnly Day = new(2027, 5, 3);
    private readonly ConcurrentQueue<LeaveEvent> sent = new();

    [Fact]
    public async Task Events_of_one_employee_are_sent_in_order_and_only_once()
    {
        await factory.ResetDatabaseAsync();
        var employee = await ThreeEventsAsync();

        Assert.True(await NewPublisher().PublishPendingAsync(default));
        Assert.True(await NewPublisher().PublishPendingAsync(default));

        Assert.Equal(
            [LeaveEventType.Requested, LeaveEventType.Cancelled, LeaveEventType.Requested],
            sent.Where(e => e.EmployeeId == employee).Select(e => e.Type));
    }

    [Fact]
    public async Task Two_instances_do_not_send_the_same_event()
    {
        await factory.ResetDatabaseAsync();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ThreeEventsAsync()));

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => NewPublisher().PublishPendingAsync(default)));

        Assert.Equal(15, sent.Count);
        Assert.Equal(15, sent.Select(e => e.Id).Distinct().Count());
        Assert.Equal(0, await WaitingAsync());
    }

    [Fact]
    public async Task What_Kafka_does_not_take_waits_and_nothing_overtakes_it()
    {
        await factory.ResetDatabaseAsync();
        var unlucky = await ThreeEventsAsync();
        var lucky = await ThreeEventsAsync();
        var refused = true;
        var publisher = NewPublisher(e => refused && e.EmployeeId == unlucky && e.Type == LeaveEventType.Cancelled);

        Assert.False(await publisher.PublishPendingAsync(default));

        Assert.Equal([LeaveEventType.Requested], sent.Where(e => e.EmployeeId == unlucky).Select(e => e.Type));
        Assert.Equal(3, sent.Count(e => e.EmployeeId == lucky));
        Assert.Equal(2, await WaitingAsync());

        refused = false;
        Assert.True(await publisher.PublishPendingAsync(default));

        Assert.Equal(
            [LeaveEventType.Requested, LeaveEventType.Cancelled, LeaveEventType.Requested],
            sent.Where(e => e.EmployeeId == unlucky).Select(e => e.Type));
        Assert.Equal(6, sent.Count);
    }

    [Fact]
    public async Task Old_events_are_deleted_but_never_ones_that_still_wait()
    {
        await factory.ResetDatabaseAsync();
        await ThreeEventsAsync();
        await NewPublisher().PublishPendingAsync(default);
        await ThreeEventsAsync();

        var deleted = await factory.QueryAsync(db =>
            new OutboxRepository(db).DeletePublishedBeforeAsync(DateTime.UtcNow.AddMinutes(1), default));

        Assert.Equal(3, deleted);
        Assert.Equal(3, await WaitingAsync());
    }

    private async Task<Guid> ThreeEventsAsync()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);
        var id = await client.CreateLeaveAsync(Day);
        (await client.PatchAsync($"/api/leave-requests/{id}/cancel", null)).EnsureSuccessStatusCode();
        await client.CreateLeaveAsync(Day);
        return employee.Id;
    }

    private Task<int> WaitingAsync() => factory.QueryAsync(db => db.OutboxEvents.CountAsync(e => e.PublishedAt == null));

    private OutboxPublisher NewPublisher(Func<LeaveEvent, bool>? refuse = null)
    {
        var producer = new Mock<IProducer<string, string>>();
        producer
            .Setup(p => p.ProduceAsync(LeaveEvent.Topic, It.IsAny<Message<string, string>>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, Message<string, string> message, CancellationToken _) =>
            {
                await Task.Delay(5);
                var leaveEvent = LeaveEvent.FromJson(message.Value);
                Assert.Equal(leaveEvent.EmployeeId.ToString(), message.Key);
                if (refuse?.Invoke(leaveEvent) == true)
                {
                    throw new KafkaException(new Error(ErrorCode.Local_MsgTimedOut));
                }

                sent.Enqueue(leaveEvent);
                return new DeliveryResult<string, string>();
            });

        return ActivatorUtilities.CreateInstance<OutboxPublisher>(factory.Services, producer.Object);
    }
}
