namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// The parts of the Management API's document requests the governance tests send. Every document here is invariant, so
/// culture and segment stay null. Typed records keep those nulls out of anonymous objects, where they would need casts.
/// </summary>
internal sealed record DocumentValue(string Alias, object? Value, string? Culture = null, string? Segment = null);

internal sealed record DocumentVariant(string Name, string? Culture = null, string? Segment = null);

internal sealed record PublishSchedule(string? Culture = null);

internal sealed record UnpublishRequest(IReadOnlyList<string>? Cultures = null);

internal sealed record Reference(Guid Id);

/// <summary>The editor value of a date-only field: the day, with no time zone.</summary>
internal sealed record DateOnlyValue(string Date, string? TimeZone = null);
