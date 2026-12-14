namespace UmbracoSample.Domain.Governance;

/// <summary>
/// The id of a back-office user chosen as a content owner, as the user picker stores it. The Domain only compares and
/// shows it, so it keeps the stored text, trimmed. It never holds an '@', because a display name falls back to it.
/// The only way to get one is <see cref="TryParse"/>; the struct's default instance holds no id, and the rules refuse it.
/// </summary>
public readonly record struct OwnerId
{
    private OwnerId(string value) => Value = value;

    public string Value { get; }

    /// <summary>Reads a stored owner. Empty means no owner is set; text with an '@' is not an id and is refused.</summary>
    public static bool TryParse(string? stored, out OwnerId id)
    {
        var trimmed = stored?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Contains('@', StringComparison.Ordinal))
        {
            id = default;
            return false;
        }

        id = new OwnerId(trimmed);
        return true;
    }

    public override string ToString() => Value;

    internal void EnsureValid()
    {
        if (Value is null)
        {
            throw new ArgumentException("An owner id must come from TryParse; the default instance is not one.");
        }
    }
}

/// <summary>A back-office user who owns pages, as the site shows them (data-model.md, "Owner").</summary>
/// <param name="Id">The user's id.</param>
/// <param name="Name">The user's name as Umbraco holds it, which an administrator may have typed as an email address.</param>
/// <param name="Active">False when the account is disabled; a deleted account has no <see cref="Owner"/> at all (FR-005).</param>
public sealed record Owner(OwnerId Id, string Name, bool Active)
{
    /// <summary>
    /// The name to show in the summary and the list: the user's name, or "User <i>id</i>" when the name holds an '@' or is
    /// blank, so no email address is ever shown (FR-017, research R7).
    /// </summary>
    public string DisplayName =>
        string.IsNullOrWhiteSpace(Name) || Name.Contains('@', StringComparison.Ordinal) ? $"User {Id}" : Name;
}
