using Confluent.Kafka;
using Confluent.Kafka.Admin;
using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Notifications;

internal static class KafkaTopics
{
    /// <summary>Messages the notifications could not use, with the reason in the header "error".</summary>
    public const string DeadLetters = "leave-events.notifications.dlt";

    public const string NotificationsGroup = "leave-notifications";

    /// <summary>A consumer finds a topic that is created later only after minutes, so it creates them first.</summary>
    public static async Task CreateAsync(string bootstrapServers)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers })
            .SetLogHandler((_, _) => { })
            .Build();

        try
        {
            await admin.CreateTopicsAsync(
                [
                    new TopicSpecification { Name = LeaveEvent.Topic, NumPartitions = 3, ReplicationFactor = -1 },
                    new TopicSpecification { Name = DeadLetters, NumPartitions = 1, ReplicationFactor = -1 }
                ],
                new CreateTopicsOptions { RequestTimeout = TimeSpan.FromSeconds(10) });
        }
        catch (CreateTopicsException ex) when (ex.Results.All(
            result => result.Error.Code is ErrorCode.NoError or ErrorCode.TopicAlreadyExists))
        {
            // Usual after the first start
        }
    }
}
