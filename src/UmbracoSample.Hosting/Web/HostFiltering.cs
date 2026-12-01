namespace UmbracoSample.Hosting.Web;

/// <summary>
/// Host filtering for a host that serves sites by hostname (ADR 0024): ASP.NET Core refuses any Host header outside
/// <c>AllowedHosts</c> with 400. The value comes from the environment (the stack sets the hostnames and the app's own
/// address in dev; the AppHost sets the local names), so this only checks that it is there.
/// </summary>
public static class HostFiltering
{
    public const string Setting = "AllowedHosts";

    /// <summary>
    /// Stops the site outside Development when <c>AllowedHosts</c> is missing, empty or <c>*</c>, so an image run without
    /// its stack's settings fails closed instead of answering on any Host header.
    /// </summary>
    public static void Require(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        if (environment.IsDevelopment())
        {
            return;
        }

        var hosts = (configuration[Setting] ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hosts.Length == 0 || hosts.Contains("*"))
        {
            throw new InvalidOperationException(
                $"{Setting} must list this host's hostnames and the app's own address outside Development; it is '{configuration[Setting]}'.");
        }
    }
}
