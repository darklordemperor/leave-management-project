using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LeaveManagement.Notifications.Domain;
using OpenTelemetry;

namespace LeaveManagement.Notifications;

/// <summary>Gives one message to the push service of a browser.</summary>
internal sealed class PushClient(IHttpClientFactory clients, PushKeys keys)
{
    public const string HttpClientName = "push";

    /// <summary>How long the push service keeps the message for a phone that is off.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(1);

    /// <summary>Returns false when the browser does not want messages any more.</summary>
    /// <exception cref="MessageRefusedException">The push service will never take this message.</exception>
    /// <exception cref="HttpRequestException">It may take it later.</exception>
    public async Task<bool> SendAsync(PushSubscription subscription, string payload, CancellationToken cancellationToken)
    {
        if (keys.PublicKey is null)
        {
            throw new MessageRefusedException("Push messages are off");
        }

        var endpoint = new Uri(subscription.Endpoint);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new ByteArrayContent(PushEncryption.Encrypt(
                Encoding.UTF8.GetBytes(payload),
                Base64Url.DecodeFromChars(subscription.P256dh),
                Base64Url.DecodeFromChars(subscription.Auth)))
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.Add("TTL", ((int)KeepFor.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation(
            "Authorization", $"vapid t={CreateToken(endpoint, DateTimeOffset.UtcNow)}, k={keys.PublicKey}");

        // A trace would have the address, which only the push service and we should know
        using var untraced = SuppressInstrumentationScope.Begin();
        using var response = await clients.CreateClient(HttpClientName)
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        return response.StatusCode switch
        {
            HttpStatusCode.NotFound or HttpStatusCode.Gone => false,
            _ when response.IsSuccessStatusCode => true,
            HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError =>
                throw new HttpRequestException($"{endpoint.Host} answered with {(int)response.StatusCode}"),
            _ => throw new MessageRefusedException($"{endpoint.Host} answered with {(int)response.StatusCode}")
        };
    }

    /// <summary>Shows that the message is from the server for which the browser subscribed.</summary>
    internal string CreateToken(Uri endpoint, DateTimeOffset now)
    {
        var header = Base64Url.EncodeToString("""{"typ":"JWT","alg":"ES256"}"""u8);
        var claims = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = endpoint.GetLeftPart(UriPartial.Authority),
            exp = now.AddHours(12).ToUnixTimeSeconds(),
            sub = keys.Contact
        }));
        using var key = keys.OpenPrivateKey();
        var signature = key.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256);
        return $"{header}.{claims}.{Base64Url.EncodeToString(signature)}";
    }
}
