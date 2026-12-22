using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace UmbracoSample.Security;

/// <summary>
/// Where the edge sits (threat model 0001, boundary 2). Bound from <c>Leads:Edge</c>, a name kept from when the lead form
/// was its only reader: every per-client limit reads it, the lead form's and site search's (threat model 0002, T11).
/// </summary>
public sealed class EdgeOptions
{
    public const string Section = "Leads:Edge";

    /// <summary>
    /// This deployment's Front Door ID. Unset until the edge exists; then every request uses the connection IP. Trusting
    /// the edge's client IP header is safe only once the origin accepts traffic from Front Door alone (threat model 0001,
    /// R2 and DEV-010); until then the ID must stay unset.
    /// </summary>
    public string? FrontDoorId { get; set; }

    /// <summary>
    /// For an environment with no edge in front of the Azure Container Apps ingress (dev, ADR 0022): count the client the
    /// ingress names. The ingress appends the address it accepted the connection from to <c>X-Forwarded-For</c>, so only
    /// the last entry is believed; anything a client sent comes before it. Without this, every visitor arrives from the
    /// ingress's own address and shares one limit. Never set together with <see cref="FrontDoorId"/>: behind an edge the
    /// last entry would be the edge itself.
    /// </summary>
    public bool TrustIngressForwardedFor { get; set; }
}

/// <summary>
/// The client a rate limit counts (threat model 0001, automated abuse). The edge's client IP header is believed only on a
/// request that carries this deployment's Front Door ID header; otherwise the connection IP is used, so a forged
/// <c>X-Forwarded-For</c> or client IP header changes nothing. An IPv6 client counts as its /64 network, because one
/// subscriber normally holds a whole /64 and could otherwise use a new address for every post. The value is used for
/// counting and is never logged.
/// </summary>
public static class ClientIdentity
{
    public const string FrontDoorIdHeader = "X-Azure-FDID";
    public const string ClientIpHeader = "X-Azure-ClientIP";

    public static string Resolve(HttpContext context, EdgeOptions edge)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(edge);
        var headers = context.Request.Headers;
        if (!string.IsNullOrEmpty(edge.FrontDoorId)
            && headers[FrontDoorIdHeader] is [var id] && string.Equals(id, edge.FrontDoorId, StringComparison.Ordinal)
            && headers[ClientIpHeader] is [var forwarded] && IPAddress.TryParse(forwarded, out var client))
        {
            return Key(client);
        }

        if (string.IsNullOrEmpty(edge.FrontDoorId) && edge.TrustIngressForwardedFor
            && LastForwardedFor(headers["X-Forwarded-For"]) is { } ingressClient)
        {
            return Key(ingressClient);
        }

        return context.Connection.RemoteIpAddress is { } connection ? Key(connection) : "unknown";
    }

    // The entry the nearest proxy added: the last one across every X-Forwarded-For header line.
    private static IPAddress? LastForwardedFor(Microsoft.Extensions.Primitives.StringValues values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        var last = values[^1]?.Split(',')[^1].Trim();
        return IPAddress.TryParse(last, out var address) ? address : null;
    }

    private static string Key(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        Span<byte> bytes = stackalloc byte[16];
        _ = address.TryWriteBytes(bytes, out _);
        bytes[8..].Clear();
        return $"{new IPAddress(bytes)}/64";
    }
}

public static class EdgeOptionsServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="EdgeOptions"/> from <c>Leads:Edge</c> and checks it at startup: the ingress's
    /// <c>X-Forwarded-For</c> is never trusted together with a Front Door ID. Every per-client limit calls this; calling
    /// it again adds nothing.
    /// </summary>
    public static IServiceCollection AddEdgeOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (services.Any(service => service.ServiceType == typeof(EdgeOptionsMarker)))
        {
            return services;
        }

        services.AddSingleton<EdgeOptionsMarker>();
        services.AddOptions<EdgeOptions>().Bind(configuration.GetSection(EdgeOptions.Section))
            .Validate(o => string.IsNullOrEmpty(o.FrontDoorId) || !o.TrustIngressForwardedFor,
                "Leads:Edge:TrustIngressForwardedFor must not be set with a Front Door ID: behind an edge the ingress's last X-Forwarded-For entry is the edge.")
            .ValidateOnStart();
        return services;
    }

    // Records that the options are registered, so a second call does not bind and validate them twice.
    private sealed class EdgeOptionsMarker;
}
