using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LeaveManagement.API.Tests.Infrastructure;

/// <summary>Another system on this computer that gets the messages of a webhook.</summary>
public sealed class WebhookReceiver : IAsyncDisposable
{
    private readonly WebApplication app;

    private WebhookReceiver(WebApplication app) => this.app = app;

    public string Url { get; private set; } = "";
    public int AnswersWith { get; set; } = 200;
    public ConcurrentQueue<(IHeaderDictionary Headers, string Body)> Received { get; } = [];

    /// <summary>The same bodies, for those that are no text.</summary>
    public ConcurrentQueue<byte[]> ReceivedBytes { get; } = [];

    public static async Task<WebhookReceiver> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var receiver = new WebhookReceiver(builder.Build());
        receiver.app.MapPost("/hook", async (HttpContext context) =>
        {
            using var content = new MemoryStream();
            await context.Request.Body.CopyToAsync(content);
            receiver.ReceivedBytes.Enqueue(content.ToArray());
            var body = Encoding.UTF8.GetString(content.ToArray());
            receiver.Received.Enqueue((new HeaderDictionary(
                context.Request.Headers.ToDictionary(header => header.Key, header => header.Value)), body));
            context.Response.StatusCode = receiver.AnswersWith;
            context.Response.Headers.Location = "/somewhere-else";
        });
        await receiver.app.StartAsync();
        receiver.Url = receiver.app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single() + "/hook";
        return receiver;
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();
}
