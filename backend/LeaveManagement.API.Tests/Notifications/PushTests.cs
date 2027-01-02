using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class PushTests : IAsyncLifetime
{
    // The example of RFC 8291, section 5
    private const string ServerKey = "yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw";
    private const string ServerPublicKey =
        "BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8";
    private const string BrowserKey =
        "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4";
    private const string BrowserSecret = "BTBZMqHH6r4Tts7J_aSIgg";

    private readonly LeaveApiFactory factory = new()
    {
        Settings = new Dictionary<string, string>
        {
            ["PUSH_PRIVATE_KEY"] = ServerKey,
            ["PUSH_CONTACT"] = "mailto:hr@example.com",
            ["PUSH_EXTRA_HOSTS"] = "127.0.0.1"
        }
    };

    private WebhookReceiver pushService = null!;

    public async Task InitializeAsync()
    {
        await factory.InitializeAsync();
        pushService = await WebhookReceiver.StartAsync();
        pushService.AnswersWith = 201;
    }

    public async Task DisposeAsync()
    {
        await pushService.DisposeAsync();
        await factory.DisposeAsync();
    }

    [Fact]
    public void Messages_are_encrypted_like_the_example_of_the_standard()
    {
        using var ownKey = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256, D = Base64Url.DecodeFromChars(ServerKey)
        });

        var encrypted = PushEncryption.Encrypt(
            "When I grow up, I want to be a watermelon"u8.ToArray(),
            Base64Url.DecodeFromChars(BrowserKey),
            Base64Url.DecodeFromChars(BrowserSecret),
            ownKey,
            Base64Url.DecodeFromChars("DGv6ra1nlYgDCS1FRnbzlw"));

        Assert.Equal(
            "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN",
            Base64Url.EncodeToString(encrypted));
    }

    [Fact]
    public async Task A_browser_gets_a_signed_message_that_its_push_service_cannot_read()
    {
        var employee = await factory.AddEmployeeAsync();
        var client = factory.ClientFor(employee);
        var settings = await (await client.GetAsync("/api/notifications/push")).DataAsync();
        Assert.Equal(ServerPublicKey, settings.GetProperty("publicKey").GetString());
        (await SubscribeAsync(client, pushService.Url)).EnsureSuccessStatusCode();
        // The browser asks again with every start of the app
        (await SubscribeAsync(client, pushService.Url)).EnsureSuccessStatusCode();

        await NotifyAsync(employee);
        await factory.SendWaitingAsync();
        await factory.SendWaitingAsync();

        var (headers, _) = Assert.Single(pushService.Received);
        Assert.Equal("aes128gcm", headers.ContentEncoding.ToString());
        Assert.Equal("86400", headers["TTL"].ToString());
        // 86 for salt, size, and key, 1 for the end, and 16 for the tag
        Assert.InRange(Assert.Single(pushService.ReceivedBytes).Length, 86 + 17 + 50, 86 + 17 + 300);

        var authorization = headers.Authorization.ToString();
        Assert.EndsWith($", k={ServerPublicKey}", authorization);
        var token = authorization["vapid t=".Length..].Split(',')[0].Split('.');
        using var key = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256, D = Base64Url.DecodeFromChars(ServerKey)
        });
        Assert.True(key.VerifyData(
            Encoding.ASCII.GetBytes($"{token[0]}.{token[1]}"), Base64Url.DecodeFromChars(token[2]), HashAlgorithmName.SHA256));
        var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(token[1])).RootElement;
        Assert.Equal(pushService.Url.Replace("/hook", ""), claims.GetProperty("aud").GetString());
        Assert.Equal("mailto:hr@example.com", claims.GetProperty("sub").GetString());
        Assert.InRange(
            claims.GetProperty("exp").GetInt64(), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), DateTimeOffset.UtcNow.AddHours(24).ToUnixTimeSeconds());
    }

    [Theory]
    [InlineData("RequestRejected", "en", "There is news about your request")]
    [InlineData("PendingReminder", "en", "A request is waiting for your decision")]
    [InlineData("CommentAdded", "th", "คุณมีการแจ้งเตือนใหม่")]
    public void The_text_only_says_that_something_happened(string type, string language, string expected)
    {
        var message = JsonDocument.Parse(PushService.Render(Guid.NewGuid(), Enum.Parse<NotificationType>(type), language)).RootElement;

        Assert.Equal(expected, message.GetProperty("body").GetString());
    }

    [Theory]
    [InlineData(410, 0, 0)]
    [InlineData(503, 1, 1)]
    [InlineData(403, 1, 0)]
    public async Task A_browser_that_is_gone_is_forgotten_and_a_busy_service_is_tried_again(
        int answer, int subscriptions, int waiting)
    {
        var employee = await factory.AddEmployeeAsync();
        (await SubscribeAsync(factory.ClientFor(employee), pushService.Url)).EnsureSuccessStatusCode();
        pushService.AnswersWith = answer;

        await NotifyAsync(employee);
        await factory.SendWaitingAsync();

        Assert.Equal(subscriptions, await factory.QueryAsync(db => db.PushSubscriptions.CountAsync()));
        Assert.Equal(waiting, await factory.QueryAsync(db => db.OutgoingMessages.CountAsync()));
    }

    [Fact]
    public async Task A_browser_belongs_to_whoever_turned_it_on_last_and_only_they_can_turn_it_off()
    {
        var first = factory.ClientFor(await factory.AddEmployeeAsync());
        var secondUser = await factory.AddEmployeeAsync();
        var second = factory.ClientFor(secondUser);
        (await SubscribeAsync(first, pushService.Url)).EnsureSuccessStatusCode();
        (await SubscribeAsync(second, pushService.Url)).EnsureSuccessStatusCode();

        await first.PostAsJsonAsync("/api/notifications/push/unsubscribe", new { endpoint = pushService.Url });
        Assert.Equal(secondUser.Id, (await factory.QueryAsync(db => db.PushSubscriptions.SingleAsync())).UserId);
        await second.PostAsJsonAsync("/api/notifications/push/unsubscribe", new { endpoint = pushService.Url });
        Assert.False(await factory.QueryAsync(db => db.PushSubscriptions.AnyAsync()));
    }

    [Fact]
    public async Task Only_the_newest_ten_browsers_stay()
    {
        var client = factory.ClientFor(await factory.AddEmployeeAsync());
        for (var i = 0; i < 12; i++)
        {
            (await SubscribeAsync(client, $"https://fcm.googleapis.com/fcm/send/{i}")).EnsureSuccessStatusCode();
        }

        var endpoints = await factory.QueryAsync(db => db.PushSubscriptions.Select(s => s.Endpoint).ToListAsync());
        Assert.Equal(10, endpoints.Count);
        Assert.DoesNotContain("https://fcm.googleapis.com/fcm/send/0", endpoints);
        Assert.Contains("https://fcm.googleapis.com/fcm/send/11", endpoints);
    }

    [Theory]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/a", true)]
    [InlineData("https://web.push.apple.com/a", true)]
    [InlineData("https://wns2-sg2p.notify.windows.com/w/?token=a", true)]
    [InlineData("http://fcm.googleapis.com/a", false)]
    [InlineData("https://fcm.googleapis.com:8443/a", false)]
    [InlineData("https://fcm.googleapis.com.example.com/a", false)]
    [InlineData("https://evilpush.apple.com/a", false)]
    [InlineData("https://user@web.push.apple.com/a", false)]
    [InlineData("http://10.0.0.1/a", false)]
    [InlineData("nonsense", false)]
    [InlineData(null, false)]
    public async Task The_server_only_calls_the_services_of_browsers(string? endpoint, bool allowed)
    {
        var response = await SubscribeAsync(factory.ClientFor(await factory.AddEmployeeAsync()), endpoint);

        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_keys_of_a_browser_are_refused()
    {
        var client = factory.ClientFor(await factory.AddEmployeeAsync());
        foreach (var (p256dh, auth) in new[]
                 {
                     (ServerKey, BrowserSecret), (BrowserKey, "AAAA"), ("?", BrowserSecret), (null, null),
                     // Not on the curve
                     (Base64Url.EncodeToString([4, .. new byte[64]]), BrowserSecret)
                 })
        {
            var response = await client.PostAsJsonAsync(
                "/api/notifications/push/subscribe", new { endpoint = pushService.Url, p256dh, auth });
            Assert.Equal("INVALID_PUSH_SUBSCRIPTION", await response.ErrorCodeAsync());
        }
    }

    [Theory]
    [InlineData(null, "mailto:hr@example.com")]
    [InlineData("not-a-key", "mailto:hr@example.com")]
    [InlineData(ServerKey, "hr@example.com")]
    [InlineData(ServerKey, null)]
    public async Task Without_a_good_key_and_contact_push_messages_are_off(string? key, string? contact)
    {
        await using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PUSH_PRIVATE_KEY", key);
            builder.UseSetting("PUSH_CONTACT", contact);
        });
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            factory.ClientFor(await factory.AddEmployeeAsync()).DefaultRequestHeaders.Authorization;

        var settings = await (await client.GetAsync("/api/notifications/push")).DataAsync();

        Assert.Equal(JsonValueKind.Null, settings.GetProperty("publicKey").ValueKind);
        Assert.Equal("PUSH_OFF", await (await SubscribeAsync(client, pushService.Url)).ErrorCodeAsync());
    }

    private static Task<HttpResponseMessage> SubscribeAsync(HttpClient client, string? endpoint)
    {
        return client.PostAsJsonAsync(
            "/api/notifications/push/subscribe",
            new { endpoint, p256dh = BrowserKey, auth = BrowserSecret, language = "en" });
    }

    private Task NotifyAsync(User employee)
    {
        return factory.InScopeAsync(services => services.GetRequiredService<LeaveEventHandler>().HandleAsync(
            new LeaveEvent(
                Guid.NewGuid(), LeaveEventType.Approved, Guid.NewGuid(), employee.Id, LeaveType.Annual,
                new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 2), 30, null, DateTime.UtcNow),
            CancellationToken.None));
    }
}
