using System.Buffers.Binary;
using System.Security.Cryptography;

namespace UmbracoSample.Domain.Governance;

/// <summary>
/// When a page is next due for review (FR-008 to FR-011; data-model.md, "Due date"; research R8). A day is a calendar
/// day in UTC; the caller passes today and the governance start date, so the rule never reads a clock.
/// </summary>
public static class DueDate
{
    /// <summary>Works out a page's due date, or null when the governance start date is not set (FR-011).</summary>
    /// <param name="key">The page's key, from which a never-reviewed page's first due date is spread.</param>
    /// <param name="created">The day the page was created, in UTC.</param>
    /// <param name="lastReviewed">The day the page was last reviewed, if set.</param>
    /// <param name="cycle">The page's effective review cycle.</param>
    /// <param name="startDate">The governance start date of the environment, if set.</param>
    /// <param name="today">Today, in UTC.</param>
    /// <remarks>
    /// With no start date, even a reviewed page has no due date, so the summary, the list and the scheduled check, which
    /// all use this rule, never disagree while the site reports the configuration error.
    /// </remarks>
    public static DateOnly? For(Guid key, DateOnly created, DateOnly? lastReviewed, ReviewCycle cycle, DateOnly? startDate, DateOnly today)
    {
        cycle.EnsureValid();

        if (startDate is not { } start)
        {
            return null;
        }

        if (lastReviewed is { } reviewed)
        {
            // A date after today counts as today, so it cannot push the due date more than one cycle from now.
            // AddMonths clamps to the end of a shorter month.
            return (reviewed < today ? reviewed : today).AddMonths(cycle.Months);
        }

        return First(key, created > start ? created : start, cycle);
    }

    /// <summary>
    /// A never-reviewed page's first due date: the anchor plus floor(f × n) days, where n is the number of days from the
    /// anchor to one cycle after it and f, in [0, 1), is the first eight bytes of SHA-256 of the key (in RFC 4122 byte
    /// order) read as a big-endian unsigned integer over 2^64. It falls in [anchor, anchor + cycle), the same key always
    /// gets the same date, and many keys spread close to evenly across the cycle (FR-009, FR-010, SC-002).
    /// </summary>
    private static DateOnly First(Guid key, DateOnly anchor, ReviewCycle cycle)
    {
        Span<byte> keyBytes = stackalloc byte[16];
        key.TryWriteBytes(keyBytes, bigEndian: true, out _);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(keyBytes, hash);

        var fraction = BinaryPrimitives.ReadUInt64BigEndian(hash);
        var days = (ulong)(anchor.AddMonths(cycle.Months).DayNumber - anchor.DayNumber);

        // Exact integer arithmetic: floor(fraction / 2^64 × days), which a double could round up to `days` itself.
        var offset = (int)(((UInt128)fraction * days) >> 64);
        return anchor.AddDays(offset);
    }
}
