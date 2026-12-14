using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace UmbracoSample.Governance;

/// <summary>
/// The <c>Governance</c> configuration section (research R9). <see cref="StartDate"/> is the day governance began in this
/// environment, from which never-reviewed pages get their first due dates.
/// </summary>
public sealed class GovernanceOptions
{
    public const string Section = "Governance";

    /// <summary>The format of <see cref="StartDate"/>: an ISO calendar date.</summary>
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// An ISO date, such as <c>2026-12-01</c>. Unset or empty is a decision not yet made: the summary reports it as an
    /// error per site and works out no due dates (FR-011). Anything else that is not a date stops the site at start-up.
    /// </summary>
    public string? StartDate { get; set; }

    /// <summary>The parsed start date, or null when it is unset or empty.</summary>
    public DateOnly? Start => string.IsNullOrEmpty(StartDate) ? null : Parse(StartDate);

    internal static DateOnly? Parse(string value) =>
        DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}

/// <summary>Refuses a start date that is present but not an ISO date: that is a typing mistake, not a missing decision.</summary>
public sealed class GovernanceOptionsValidator : IValidateOptions<GovernanceOptions>
{
    public ValidateOptionsResult Validate(string? name, GovernanceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return string.IsNullOrEmpty(options.StartDate) || GovernanceOptions.Parse(options.StartDate) is not null
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{GovernanceOptions.Section}:StartDate is '{options.StartDate}', which is not a date in the form {GovernanceOptions.DateFormat}. Leave it empty if governance has not started.");
    }
}

public static class GovernanceServiceCollectionExtensions
{
    /// <summary>Binds <c>Governance</c> and validates it when the host starts.</summary>
    public static IServiceCollection AddGovernanceOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GovernanceOptions>().Bind(configuration.GetSection(GovernanceOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<GovernanceOptions>, GovernanceOptionsValidator>();
        return services;
    }
}
