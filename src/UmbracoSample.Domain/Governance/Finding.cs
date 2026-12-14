namespace UmbracoSample.Domain.Governance;

/// <summary>A reason a published page needs attention (FR-013). A page can have more than one.</summary>
[Flags]
public enum Finding
{
    None = 0,

    /// <summary>The page has no effective owner, or its effective owner's account is disabled or deleted.</summary>
    NoOwner = 1,

    /// <summary>The due date is before today.</summary>
    Overdue = 2,

    /// <summary>The due date is today or one of the 30 days after it. Never together with <see cref="Overdue"/>.</summary>
    DueSoon = 4,
}

/// <summary>Judges a page's owner and due date against today.</summary>
public static class Findings
{
    /// <summary>How many days after today a due date still counts as due soon.</summary>
    public const int DueSoonDays = 30;

    /// <summary>The findings of one page, judged against today.</summary>
    /// <param name="hasOwner">Whether the page has an active effective owner.</param>
    /// <param name="due">The page's due date; null while the governance start date is not set.</param>
    /// <param name="today">Today, in UTC.</param>
    public static Finding For(bool hasOwner, DateOnly? due, DateOnly today)
    {
        var findings = hasOwner ? Finding.None : Finding.NoOwner;

        if (due is not { } date)
        {
            return findings;
        }

        if (date < today)
        {
            return findings | Finding.Overdue;
        }

        // Due today counts as due soon, not overdue: the review can still happen on the day.
        return date.DayNumber - today.DayNumber <= DueSoonDays ? findings | Finding.DueSoon : findings;
    }
}
