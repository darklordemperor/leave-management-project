using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Security;
using OpenTelemetry;

namespace LeaveManagement.Notifications;

/// <summary>Sends one message, with a signature by which the receiver knows that it is from here.</summary>
internal sealed class WebhookClient(IHttpClientFactory clients, SecretBox secrets, ILogger<WebhookClient> logger)
{
    public const string HttpClientName = "webhooks";
    public const string Purpose = "webhook";

    /// <summary>Null when it arrived, otherwise why not, in words for HR.</summary>
    public async Task<string?> SendAsync(
        Webhook webhook,
        Guid deliveryId,
        string type,
        string body,
        CancellationToken cancellationToken)
    {
        if (secrets.Decrypt(webhook.EncryptedSecret, Purpose, webhook.Id) is not { } secret)
        {
            logger.LogError("The secret of webhook {Id} was encrypted with another TWO_FACTOR_KEY.", webhook.Id);
            return "The secret cannot be read any more. Delete the webhook and add it again";
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Post, webhook.Url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Leave-Delivery", deliveryId.ToString());
        request.Headers.Add("X-Leave-Event", type);
        request.Headers.Add("X-Leave-Timestamp", timestamp);
        request.Headers.Add("X-Leave-Signature", Sign(secret, timestamp, body));

        // A trace would have the whole address, which can contain a key of the other system
        using var untraced = SuppressInstrumentationScope.Begin();
        try
        {
            // Nobody reads the answer, so it cannot tell HR anything about the server behind the address
            using var response = await clients.CreateClient(HttpClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return response.IsSuccessStatusCode ? null : $"The other system answered with {(int)response.StatusCode}";
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Webhook {Id} did not get message {Delivery}: {Error}", webhook.Id, deliveryId, ex.Message);
            return Describe(ex);
        }
    }

    /// <summary>With the time, so that nobody can send an old message again much later.</summary>
    public static string Sign(byte[] secret, string timestamp, string body)
    {
        var hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(Convert.ToHexStringLower(secret)), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));
        return $"sha256={Convert.ToHexStringLower(hash)}";
    }

    private static string Describe(Exception exception)
    {
        for (var inner = exception; inner is not null; inner = inner.InnerException)
        {
            switch (inner)
            {
                case WebhookAddressException:
                    return inner.Message;
                case OperationCanceledException:
                    return "The other system did not answer in time";
                case SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain }:
                    return "Nobody knows this address";
            }
        }

        return "The other system cannot be reached";
    }
}
