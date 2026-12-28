using Inventory.Domain.Modules.Inspections;

namespace Inventory.UnitTests.Domain;

/// <summary>Due-date arithmetic of the six inspection frequencies. Every date is computed from the anchor, never from the previous date.</summary>
public sealed class VerificationFrequencyTests
{
    [Theory]
    [InlineData("2026-01-15", 0, "2026-01-15")]
    [InlineData("2026-01-15", 1, "2026-01-16")]
    [InlineData("2026-02-27", 2, "2026-03-01")]
    [InlineData("2028-02-28", 1, "2028-02-29")]
    [InlineData("2026-12-31", 1, "2027-01-01")]
    public void Daily_advances_one_calendar_day_each_time(string anchor, int index, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), VerificationFrequencies.DueDate(DateOnly.Parse(anchor), VerificationFrequencies.Daily, index));

    [Theory]
    [InlineData("2026-01-15", 1, "2026-01-22")]
    [InlineData("2026-12-28", 1, "2027-01-04")]
    [InlineData("2028-02-24", 1, "2028-03-02")]
    [InlineData("2026-01-15", 52, "2027-01-14")]
    public void Weekly_advances_seven_days_each_time(string anchor, int index, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), VerificationFrequencies.DueDate(DateOnly.Parse(anchor), VerificationFrequencies.Weekly, index));

    [Theory]
    [InlineData("2026-01-31", 1, "2026-02-28")] // month end in a common year
    [InlineData("2026-01-31", 2, "2026-03-31")] // and back to the 31st: no drift
    [InlineData("2026-01-31", 3, "2026-04-30")]
    [InlineData("2028-01-31", 1, "2028-02-29")] // leap year
    [InlineData("2026-01-30", 1, "2026-02-28")]
    [InlineData("2026-01-15", 12, "2027-01-15")]
    [InlineData("2026-12-15", 1, "2027-01-15")]
    public void Monthly_clamps_to_month_end_without_drifting(string anchor, int index, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), VerificationFrequencies.DueDate(DateOnly.Parse(anchor), VerificationFrequencies.Monthly, index));

    [Theory]
    [InlineData("2026-01-31", 1, "2026-04-30")]
    [InlineData("2026-01-31", 2, "2026-07-31")]
    [InlineData("2026-11-30", 1, "2027-02-28")]
    [InlineData("2027-11-30", 1, "2028-02-29")]
    [InlineData("2026-03-31", 3, "2026-12-31")]
    public void Quarterly_advances_three_months_from_the_anchor(string anchor, int index, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), VerificationFrequencies.DueDate(DateOnly.Parse(anchor), VerificationFrequencies.Quarterly, index));

    [Theory]
    [InlineData("2026-01-31", 1, "2026-07-31")]
    [InlineData("2026-08-31", 1, "2027-02-28")]
    [InlineData("2027-08-31", 1, "2028-02-29")]
    [InlineData("2026-03-15", 2, "2027-03-15")]
    public void Half_yearly_advances_six_months_from_the_anchor(string anchor, int index, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), VerificationFrequencies.DueDate(DateOnly.Parse(anchor), VerificationFrequencies.HalfYearly, index));

    [Theory]
    [InlineData("2026-03-15", 1, "2027-03-15")]
    [InlineData("2028-02-29", 1, "2029-02-28")] // 29 Feb falls back to 28 Feb in a common year
    [InlineData("2028-02-29", 4, "2032-02-29")] // and returns to 29 Feb in the next leap year
    [InlineData("2026-12-31", 10, "2036-12-31")]
    public void Yearly_handles_the_leap_day(string anchor, int index, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), VerificationFrequencies.DueDate(DateOnly.Parse(anchor), VerificationFrequencies.Yearly, index));

    [Fact]
    public void An_unknown_frequency_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => VerificationFrequencies.DueDate(new DateOnly(2026, 1, 1), "FORTNIGHTLY", 1));

    [Fact]
    public void All_six_frequencies_are_defined_and_each_produces_a_strictly_increasing_sequence()
    {
        Assert.Equal(6, VerificationFrequencies.All.Count);
        foreach (var frequency in VerificationFrequencies.All)
        {
            var previous = VerificationFrequencies.DueDate(new DateOnly(2026, 1, 31), frequency, 0);
            for (var i = 1; i <= 30; i++)
            {
                var next = VerificationFrequencies.DueDate(new DateOnly(2026, 1, 31), frequency, i);
                Assert.True(next > previous, $"{frequency} #{i}: {next} is not after {previous}");
                previous = next;
            }
        }
    }

    [Fact]
    public void The_eight_inspection_types_are_seeded_without_any_authority_mapping()
    {
        // Seed data shape: eight distinct types; who may act is configuration, not seed data (the seeder tuple carries no roles).
        var types = Inventory.Application.Modules.Inspections.VerificationSeeder.Types;
        Assert.Equal(8, types.Length);
        Assert.Equal(8, types.Select(t => t.Code).Distinct().Count());
        Assert.All(types, t => Assert.StartsWith("VER_", t.Code, StringComparison.Ordinal));
    }

    [Fact]
    public void The_checklist_keeps_every_requirement_of_the_brief()
    {
        var checklist = Inventory.Application.Modules.Inspections.VerificationSeeder.Checklist;
        Assert.Equal([7, 5, 4, 4, 5], checklist.Select(c => c.Items.Length).ToArray());
        Assert.Equal(25, checklist.Sum(c => c.Items.Length));
        Assert.Contains("Handing/taking-over documentation is complete.", checklist[0].Items);
        Assert.Contains("Outstanding discrepancies are reported.", checklist[3].Items);
        Assert.Contains("Reports are submitted to the competent authority.", checklist[4].Items);
    }
}
