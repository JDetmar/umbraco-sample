using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Domain.Tests.Governance;

public sealed class DueDateTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly Guid Key = new("6f1c2a7e-8d3b-4c55-9a61-2e7f0b9d3c18");

    private static readonly Gen<DateOnly> GenDate = Gen.Int[new DateOnly(2000, 1, 1).DayNumber, new DateOnly(2100, 12, 31).DayNumber].Select(DateOnly.FromDayNumber);
    private static readonly Gen<ReviewCycle> GenCycle = Gen.Int[0, 3].Select(index => ReviewCycle.All[index]);

    // Reviewed pages (FR-008)

    [Fact]
    public void A_reviewed_page_is_due_one_cycle_after_its_review() =>
        DueDate.For(Key, created: Start, lastReviewed: new DateOnly(2026, 3, 10), Cycle(6), Start, Today).ShouldBe(new DateOnly(2026, 9, 10));

    [Theory]
    [InlineData("2025-11-30", 3, "2026-02-28")]
    [InlineData("2025-08-31", 6, "2026-02-28")]
    [InlineData("2024-02-29", 12, "2025-02-28")]
    [InlineData("2024-02-29", 24, "2026-02-28")]
    [InlineData("2027-11-30", 3, "2028-02-29")]
    [InlineData("2025-12-31", 12, "2026-12-31")]
    public void A_review_late_in_a_month_is_due_on_the_last_day_of_a_shorter_month(string reviewed, int months, string expected) =>
        DueDate.For(Key, Start, DateOnly.Parse(reviewed, System.Globalization.CultureInfo.InvariantCulture), Cycle(months), Start, new DateOnly(2030, 1, 1))
            .ShouldBe(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void A_future_review_date_counts_as_today() =>
        // Edge case "future date": it cannot push a due date further than one cycle from now.
        DueDate.For(Key, Start, Today.AddDays(40), Cycle(12), Start, Today).ShouldBe(Today.AddMonths(12));

    [Fact]
    public void A_review_today_is_due_one_cycle_from_today() =>
        DueDate.For(Key, Start, Today, Cycle(3), Start, Today).ShouldBe(Today.AddMonths(3));

    [Fact]
    public void A_reviewed_page_is_due_one_cycle_after_its_review_and_never_more_than_one_cycle_from_today() =>
        Gen.Select(GenDate, GenDate, GenCycle).Sample((reviewed, today, cycle) =>
        {
            var due = DueDate.For(Key, Start, reviewed, cycle, Start, today);

            due.ShouldNotBeNull();
            due.Value.ShouldBeLessThanOrEqualTo(today.AddMonths(cycle.Months));
            due.Value.ShouldBeGreaterThan(reviewed > today ? today : reviewed);
            if (reviewed <= today)
            {
                due.Value.ShouldBe(reviewed.AddMonths(cycle.Months));
            }
            else
            {
                due.Value.ShouldBe(today.AddMonths(cycle.Months));
            }
        });

    // Never-reviewed pages (FR-009, FR-010)

    [Fact]
    public void A_page_created_before_the_start_gets_its_first_due_date_in_the_cycle_after_the_start()
    {
        var due = DueDate.For(Key, created: new DateOnly(2020, 5, 5), lastReviewed: null, Cycle(12), Start, Today);

        due.ShouldNotBeNull();
        due.Value.ShouldBeGreaterThanOrEqualTo(Start);
        due.Value.ShouldBeLessThan(Start.AddMonths(12));
    }

    [Fact]
    public void A_page_created_after_the_start_gets_its_first_due_date_in_the_cycle_after_its_creation()
    {
        var created = new DateOnly(2026, 6, 15);
        var due = DueDate.For(Key, created, lastReviewed: null, Cycle(6), Start, Today);

        due.ShouldNotBeNull();
        due.Value.ShouldBeGreaterThanOrEqualTo(created);
        due.Value.ShouldBeLessThan(created.AddMonths(6));
    }

    [Fact]
    public void A_first_due_date_always_falls_within_the_first_cycle() =>
        Gen.Select(Gen.Guid, GenDate, GenDate, GenCycle).Sample((key, created, start, cycle) =>
        {
            var anchor = created > start ? created : start;
            var due = DueDate.For(key, created, lastReviewed: null, cycle, start, Today);

            due.ShouldNotBeNull();
            due.Value.ShouldBeGreaterThanOrEqualTo(anchor);
            due.Value.ShouldBeLessThan(anchor.AddMonths(cycle.Months));
        });

    [Fact]
    public void The_same_page_always_gets_the_same_first_due_date() =>
        Gen.Select(Gen.Guid, GenDate, GenCycle, GenDate).Sample((key, anchor, cycle, today) =>
            DueDate.For(key, anchor, null, cycle, anchor, today).ShouldBe(DueDate.For(new Guid(key.ToString()), anchor, null, cycle, anchor, today)));

    [Fact]
    public void The_first_due_date_does_not_depend_on_today() =>
        Gen.Select(Gen.Guid, GenDate, GenDate).Sample((key, today, otherDay) =>
            DueDate.For(key, Start, null, Cycle(12), Start, today).ShouldBe(DueDate.For(key, Start, null, Cycle(12), Start, otherDay)));

    [Fact]
    public void The_first_due_date_is_pinned_for_a_known_key() =>
        // Pins the arithmetic of research R8 (SHA-256 of the key in RFC 4122 byte order, the first eight bytes read as a
        // big-endian unsigned integer, scaled to the cycle's days), so a change that moves every site's first due dates
        // fails here. The expected date was worked out outside .NET: 365 days, offset 36.
        DueDate.For(Key, Start, null, Cycle(12), Start, Today).ShouldBe(new DateOnly(2026, 2, 6));

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000001", "2026-01-01", 12, "2026-06-27")]
    [InlineData("ffffffff-ffff-ffff-ffff-ffffffffffff", "2026-01-01", 3, "2026-02-01")]
    [InlineData("0bf3d636-27bd-4add-884a-f93b31a1e223", "2026-03-15", 24, "2028-02-12")]
    public void First_due_dates_are_pinned_for_more_keys(string key, string anchor, int months, string expected)
    {
        // Worked out in Python from the key's RFC 4122 bytes, so a change of byte order, which the BigInteger oracle below
        // shares with the code, still fails here.
        var start = DateOnly.Parse(anchor, System.Globalization.CultureInfo.InvariantCulture);
        DueDate.For(new Guid(key), start, null, Cycle(months), start, Today).ShouldBe(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void The_first_due_date_matches_research_r8_for_any_key() =>
        Gen.Select(Gen.Guid, GenDate, GenCycle).Sample((key, anchor, cycle) =>
            DueDate.For(key, anchor, null, cycle, anchor, Today).ShouldBe(anchor.AddDays(FirstOffset(key, anchor, cycle.Months))));

    [Fact]
    public void Different_keys_get_different_first_due_dates()
    {
        var dates = SeededKeys(200).Select(key => DueDate.For(key, Start, null, Cycle(24), Start, Today)).Distinct().Count();

        // 200 keys over 730 days: if the key played no part, every date would be the same.
        dates.ShouldBeGreaterThan(100);
    }

    [Fact]
    public void First_due_dates_of_1500_pages_spread_across_a_12_month_cycle()
    {
        // SC-002: no week holds more than twice the average number of first due dates, measured on 1,500 fixed keys.
        var days = Start.AddMonths(12).DayNumber - Start.DayNumber;
        var weeks = SeededKeys(1500)
            .Select(key => DueDate.For(key, Start, null, Cycle(12), Start, Today)!.Value)
            .GroupBy(due => (due.DayNumber - Start.DayNumber) / 7)
            .ToDictionary(week => week.Key, week => week.Count());
        var average = 1500d / (days / 7d);

        weeks.Keys.ShouldAllBe(week => week >= 0 && week <= days / 7);
        ((double)weeks.Values.Max()).ShouldBeLessThanOrEqualTo(2 * average);

        // And the dates are not bunched at one end: every full week of the cycle has some.
        Enumerable.Range(0, days / 7).ShouldAllBe(week => weeks.ContainsKey(week));
    }

    [Fact]
    public void First_due_dates_are_identical_on_a_second_run()
    {
        var keys = SeededKeys(1500);
        var first = keys.Select(key => DueDate.For(key, Start, null, Cycle(12), Start, Today)).ToList();
        var second = keys.Select(key => DueDate.For(key, Start, null, Cycle(12), Start, Today)).ToList();

        second.ShouldBe(first);
    }

    // Start date not set (FR-011)

    [Fact]
    public void With_no_start_date_a_never_reviewed_page_has_no_due_date() =>
        DueDate.For(Key, Start, null, Cycle(12), startDate: null, Today).ShouldBeNull();

    [Fact]
    public void With_no_start_date_a_reviewed_page_has_no_due_date_either() =>
        // One rule for the summary, the export and the scheduled check, so the three never disagree (data-model.md, "Due date").
        DueDate.For(Key, Start, new DateOnly(2026, 3, 1), Cycle(12), startDate: null, Today).ShouldBeNull();

    [Fact]
    public void A_start_date_in_the_past_can_give_a_first_due_date_that_has_passed()
    {
        // Edge case: pages older than the start date are due; that is intended.
        var longAgo = new DateOnly(2020, 1, 1);
        var due = SeededKeys(50).Select(key => DueDate.For(key, longAgo, null, Cycle(3), longAgo, Today)!.Value);

        due.ShouldAllBe(date => date < Today);
    }

    [Fact]
    public void A_default_cycle_is_refused() =>
        Should.Throw<ArgumentException>(() => DueDate.For(Key, Start, null, default, Start, Today)).Message.ShouldContain("one of the four cycles");

    private static ReviewCycle Cycle(int months) => ReviewCycle.All.Single(cycle => cycle.Months == months);

    /// <summary>
    /// The offset research R8 gives this key, worked out the slow way with exact big-integer arithmetic, as an oracle
    /// written apart from the code under test.
    /// </summary>
    private static int FirstOffset(Guid key, DateOnly anchor, int months)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(key.ToByteArray(bigEndian: true));
        var fraction = new System.Numerics.BigInteger(hash.AsSpan(0, 8), isUnsigned: true, isBigEndian: true);
        var days = anchor.AddMonths(months).DayNumber - anchor.DayNumber;
        return (int)(fraction * days / System.Numerics.BigInteger.Pow(2, 64));
    }

    private static List<Guid> SeededKeys(int count)
    {
        var random = new Random(20261214);
        var bytes = new byte[16];
        var keys = new List<Guid>(count);
        for (var i = 0; i < count; i++)
        {
            random.NextBytes(bytes);
            keys.Add(new Guid(bytes));
        }

        return keys;
    }
}
