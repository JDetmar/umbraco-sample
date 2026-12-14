namespace UmbracoSample.Domain.Governance;

/// <summary>
/// How often a page's owner checks it: 3, 6, 12 or 24 months, the four items of the Review cycle dropdown (FR-001).
/// The only ways to get one are <see cref="All"/>, <see cref="Default"/> and <see cref="TryParse"/>, so every instance a
/// caller holds is one of the four (ES-021); the struct's zero value is not, and the rules refuse it.
/// </summary>
public readonly record struct ReviewCycle
{
    private ReviewCycle(int months) => Months = months;

    /// <summary>The four cycles, shortest first.</summary>
    public static IReadOnlyList<ReviewCycle> All { get; } = [new(3), new(6), new(12), new(24)];

    /// <summary>The cycle of a page when neither it nor anything above it sets one: 12 months (FR-003, FR-019).</summary>
    public static ReviewCycle Default { get; } = All[2];

    public int Months { get; }

    /// <summary>
    /// Parses the dropdown's stored item, exactly as the data type spells it. Anything else, such as an item that has
    /// since been removed from the dropdown, is not a cycle, so the page inherits one (data-model.md, "Data types").
    /// </summary>
    public static bool TryParse(string? stored, out ReviewCycle cycle)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(stored, candidate.ToString(), StringComparison.Ordinal))
            {
                cycle = candidate;
                return true;
            }
        }

        cycle = default;
        return false;
    }

    /// <summary>The dropdown item, such as "12 months".</summary>
    public override string ToString() => $"{Months} months";

    internal void EnsureValid()
    {
        if (Months == 0)
        {
            throw new ArgumentException("A review cycle must be one of the four cycles; the default instance is not one.");
        }
    }
}
