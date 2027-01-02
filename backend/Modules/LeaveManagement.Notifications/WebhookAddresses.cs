using System.Net;
using System.Net.Sockets;

namespace LeaveManagement.Notifications;

internal sealed class WebhookAddressException(string message) : Exception(message);

/// <summary>
/// Keeps webhooks out of the internal network: an HR admin chooses the address, but the server calls it, and can reach
/// more than they can. Hosts in WEBHOOK_ALLOWED_HOSTS are fine, because whoever runs the server chose them.
/// </summary>
internal sealed class WebhookAddresses(IConfiguration configuration)
{
    private static readonly IPNetwork[] Internal =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24",
            "192.0.2.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",
            // These contain an IPv4 address, or are only for examples
            "2001::/32", "2001:db8::/32", "2002::/16"
        }.Select(network => IPNetwork.Parse(network))
    ];

    private static readonly IPNetwork PublicIPv6 = IPNetwork.Parse("2000::/3");

    private readonly HashSet<string> allowed = new(
        (configuration["WEBHOOK_ALLOWED_HOSTS"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The address without the brackets of IPv6, or null when it may not be used.</summary>
    public Uri? Parse(string? url)
    {
        return Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)
               && uri.UserInfo.Length == 0
               && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && allowed.Contains(uri.IdnHost)))
            ? uri
            : null;
    }

    /// <exception cref="WebhookAddressException">There is no address outside of the internal network.</exception>
    /// <exception cref="SocketException">Nobody knows the host.</exception>
    public async Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(host.Trim('[', ']'), cancellationToken);
        if (allowed.Contains(host))
        {
            return addresses;
        }

        IPAddress[] open = [.. addresses.Where(IsPublic)];
        return open.Length > 0 ? open : throw new WebhookAddressException("The address is in an internal network");
    }

    /// <summary>
    /// Connects to the address that was checked. Checking first and connecting by name would ask the DNS twice, and it could
    /// give another answer the second time.
    /// </summary>
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = await ResolveAsync(context.DnsEndPoint.Host, cancellationToken);
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    internal static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return (address.AddressFamily == AddressFamily.InterNetwork || PublicIPv6.Contains(address))
               && !Internal.Any(network => network.Contains(address));
    }
}
