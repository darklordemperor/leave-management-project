using Confluent.Kafka;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Messaging;
using LeaveManagement.Shared.Observability;
using LeaveManagement.Shared.Security;

namespace LeaveManagement.Shared;

/// <summary>What every module needs: transactions, the outbox, and the connection to Kafka. No business rules.</summary>
public static class SharedModule
{
    public static IServiceCollection AddSharedModule(this IServiceCollection services)
    {
        services.AddSingleton<SharedMetrics>();
        services.AddSingleton<IModuleModel, MessagingModel>();
        services.AddScoped<ITransactionRunner, TransactionRunner>();
        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<SecretBox>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IOutbox>(provider => provider.GetRequiredService<IOutboxRepository>());
        services.AddSingleton(CreateProducer);
        services.AddSingleton<OutboxPublisher>();
        services.AddHostedService(provider => provider.GetRequiredService<OutboxPublisher>());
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
