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

/// <summary>
/// A back-office user who owns pages, as the site may show them (data-model.md, "Owner"). It keeps the display name and
/// never the name as Umbraco holds it, which an administrator may have typed as an email address, so nothing that reads
/// an owner from a row or a summary can show an email address (FR-017, ES-025).
/// </summary>
public sealed record Owner
{
    /// <summary>Makes an owner from a back-office user, keeping only the display form of the name.</summary>
    /// <param name="id">The user's id.</param>
    /// <param name="name">The user's name as Umbraco holds it; only its display form is kept.</param>
    /// <param name="active">False when the account is disabled; a deleted account has no <see cref="Owner"/> at all (FR-005).</param>
    public Owner(OwnerId id, string? name, bool active)
    {
        id.EnsureValid();
        Id = id;
        DisplayName = string.IsNullOrWhiteSpace(name) || name.Contains('@', StringComparison.Ordinal) ? $"User {id}" : name;
        Active = active;
    }

    public OwnerId Id { get; }

    /// <summary>
    /// The name to show in the summary and the list: the user's name, or "User <i>id</i>" when the name holds an '@' or is
    /// blank (research R7).
    /// </summary>
    public string DisplayName { get; }

    public bool Active { get; }
}
