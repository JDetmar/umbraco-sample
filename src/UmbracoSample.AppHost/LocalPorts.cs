using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace UmbracoSample.AppHost;

/// <summary>
/// Every port a local stack listens on at a fixed address, derived from one base so that several checkouts of the
/// repository can each run their own stack side by side (<c>make run PORT_BASE=44000</c>). The flagship answers on the
/// base and the multi-site host on the next port, as <c>make e2e PORT_BASE=...</c> expects (scripts/e2e.sh); the
/// dashboard and its two endpoints follow. Every other port in the stack (SQL Server, the MAP stub, the sites' own
/// processes behind their proxies) is already allocated per run. Without a base the launch profiles decide, as before.
/// </summary>
public sealed record LocalPorts(int Flagship, int MultiSite, int DashboardHttps, int DashboardHttp, int DashboardOtlp, int ResourceService)
{
    /// <summary>The configuration key the Makefile sets from <c>PORT_BASE</c>.</summary>
    public const string ConfigurationKey = "UMBRACO_SAMPLE_PORT_BASE";

    /// <summary>The lowest base: ports below 1024 are privileged on Linux and macOS.</summary>
    public const int MinimumBase = 1024;

    /// <summary>How many consecutive ports a stack takes from its base.</summary>
    public const int Span = 6;

    /// <summary>The highest base whose last port is still a valid TCP port.</summary>
    public const int MaximumBase = IPEndPoint.MaxPort - Span + 1;

    /// <summary>The ports for a base, which must leave room for all <see cref="Span"/> ports in the unprivileged range.</summary>
    public static LocalPorts FromBase(int portBase)
    {
        if (portBase is < MinimumBase or > MaximumBase)
        {
            throw new ArgumentOutOfRangeException(
                nameof(portBase),
                portBase,
                $"PORT_BASE must be between {MinimumBase} and {MaximumBase}, so that all {Span} ports of the stack are unprivileged TCP ports.");
        }

        return new(portBase, portBase + 1, portBase + 2, portBase + 3, portBase + 4, portBase + 5);
    }

    /// <summary>
    /// The ports for the configured base, or null when none is set. A value that is not a whole number is refused rather
    /// than ignored, so a typo never starts a stack on the default ports beside another checkout's. So is a leading zero,
    /// which bash reads as octal: scripts/e2e.sh would test another stack than this one starts.
    /// </summary>
    public static LocalPorts? FromConfiguration(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value.StartsWith('0') || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var portBase))
        {
            throw new ArgumentException($"PORT_BASE must be a whole number without a leading zero, not '{value}'.", nameof(value));
        }

        return FromBase(portBase);
    }

    /// <summary>Each port with what listens on it, in the order they follow the base.</summary>
    public IReadOnlyList<(string Name, int Port)> All =>
    [
        ("flagship", Flagship),
        ("multi-site host", MultiSite),
        ("dashboard (https)", DashboardHttps),
        ("dashboard (http)", DashboardHttp),
        ("dashboard OTLP endpoint", DashboardOtlp),
        ("dashboard resource service", ResourceService),
    ];

    /// <summary>
    /// The dashboard's settings for these ports, in the names the AppHost reads them by. They replace the ones the
    /// AppHost's launch profile sets, which the Aspire CLI applies on every start whatever the environment says.
    /// </summary>
    public IReadOnlyDictionary<string, string?> DashboardSettings => new Dictionary<string, string?>
    {
        ["ASPNETCORE_URLS"] = $"https://localhost:{DashboardHttps};http://localhost:{DashboardHttp}",
        ["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL"] = $"https://localhost:{DashboardOtlp}",
        ["ASPIRE_RESOURCE_SERVICE_ENDPOINT_URL"] = $"https://localhost:{ResourceService}",
    };

    /// <summary>
    /// The ports something on this machine already listens on, so a clash stops the start with a message that names the
    /// port and its use, instead of a bind error deep in the dashboard's or a proxy's log. A port taken between this
    /// check and the bind still fails there.
    /// </summary>
    public IReadOnlyList<(string Name, int Port)> InUse() => [.. All.Where(entry => IsInUse(entry.Port))];

    private static bool IsInUse(int port)
    {
        foreach (var address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
        {
            if (address.AddressFamily == AddressFamily.InterNetworkV6 && !Socket.OSSupportsIPv6)
            {
                continue;
            }

            try
            {
                var listener = new TcpListener(address, port);
                listener.Start();
                listener.Stop();
            }
            catch (SocketException exception) when (exception.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                return true;
            }
            catch (SocketException) when (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                // No IPv6 loopback here (a container or host with IPv6 turned off), so nothing can listen on it either.
            }
        }

        return false;
    }
}
