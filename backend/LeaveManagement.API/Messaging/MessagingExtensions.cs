using Confluent.Kafka;

namespace LeaveManagement.API.Messaging;

public static class MessagingExtensions
{
    public static IServiceCollection AddMessaging(this IServiceCollection services)
    {
        services.AddSingleton<OutboxSignal>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddSingleton(CreateProducer);
        services.AddSingleton<OutboxPublisher>();
        services.AddSingleton<LeaveEventConsumer>();
        services.AddHostedService(provider => provider.GetRequiredService<OutboxPublisher>());
        services.AddHostedService(provider => provider.GetRequiredService<LeaveEventConsumer>());
        return services;
    }

    public static string GetKafkaBootstrapServers(this IConfiguration configuration)
    {
        return configuration["KAFKA_BOOTSTRAP_SERVERS"] ?? "localhost:9095";
    }

    private static IProducer<string, string> CreateProducer(IServiceProvider provider)
    {
        var logger = provider.GetRequiredService<ILogger<OutboxPublisher>>();

        return new ProducerBuilder<string, string>(new ProducerConfig
            {
                BootstrapServers = provider.GetRequiredService<IConfiguration>().GetKafkaBootstrapServers(),
                Acks = Acks.All,
                EnableIdempotence = true,
                MessageTimeoutMs = 10_000
            })
            .SetLogHandler((_, message) => logger.LogDebug("Kafka: {Message}", message.Message))
            .SetErrorHandler((_, error) => logger.LogDebug("Kafka: {Error}", error.Reason))
            .Build();
    }
}
