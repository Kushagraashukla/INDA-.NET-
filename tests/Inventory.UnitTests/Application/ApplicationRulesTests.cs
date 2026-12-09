using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Inventory;

namespace Inventory.UnitTests.Application;

public sealed class ApplicationRulesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class FakeReader(Dictionary<string, string> settings) : IAdministrationReader
    {
        public Task<bool> IsActiveLookupValueAsync(Guid valueId, string listCode, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<string?> GetSettingValueAsync(string settingKey, CancellationToken cancellationToken) =>
            Task.FromResult(settings.TryGetValue(settingKey, out var value) ? value : null);
    }

    private sealed class FixedClock(DateTime utcNow) : IClock
    {
        public DateTime UtcNow { get; } = utcNow;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("        ")]
    public void Unacceptable_passwords_are_refused(string? password)
    {
        Assert.Throws<BusinessRuleException>(() => PasswordRules.Validate(password));
    }

    [Fact]
    public void Overlong_passwords_are_refused_and_reasonable_ones_accepted()
    {
        Assert.Throws<BusinessRuleException>(() => PasswordRules.Validate(new string('x', PasswordRules.MaximumLength + 1)));
        PasswordRules.Validate("Correct-Horse-1");
    }

    [Theory]
    [InlineData(null, "2026-01-15")]          // seed +05:30: 20:00 UTC is 01:30 next day
    [InlineData("+05:30", "2026-01-15")]
    [InlineData("+00:00", "2026-01-14")]
    [InlineData("-05:00", "2026-01-14")]
    [InlineData("garbage", "2026-01-15")]
    public async Task Local_date_uses_the_fixed_timezone_offset_setting(string? offset, string expected)
    {
        var settings = offset is null ? [] : new Dictionary<string, string> { [SettingKeys.TimezoneOffset] = offset };
        var clock = new FixedClock(new DateTime(2026, 1, 14, 20, 0, 0, DateTimeKind.Utc));

        var today = await new FakeReader(settings).GetLocalTodayAsync(clock, Ct);

        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), today);
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("3", 3)]
    [InlineData("three", 5)]
    public async Task Integer_settings_fall_back_to_the_documented_seed(string? stored, int expected)
    {
        var settings = stored is null ? [] : new Dictionary<string, string> { [SettingKeys.LockoutThreshold] = stored };

        Assert.Equal(expected, await new FakeReader(settings).GetIntegerAsync(SettingKeys.LockoutThreshold, SettingKeys.LockoutThresholdSeed, Ct));
    }

    [Fact]
    public void Stock_position_totals_quantities_by_item_type_and_presence()
    {
        var helmet = Guid.CreateVersion7();
        var unit = Guid.CreateVersion7();
        HoldingView Row(string presence, int quantity) => new(
            Guid.CreateVersion7(), helmet, "HELMET", "Helmet", TrackingModes.Quantity, null, null, null, null,
            unit, unit, presence, unit, null, null, null, quantity);

        var line = Assert.Single(StockPositionQueries.Summarize(
        [
            Row(HoldingPresences.InStore, 30), Row(HoldingPresences.InStore, 5),
            Row(HoldingPresences.OutOnDuty, 4), Row(HoldingPresences.AwayForMaintenance, 1),
        ]));

        Assert.Equal((35, 4, 1, 40), (line.InStore, line.OutOnDuty, line.AwayForMaintenance, line.Total));
    }
}
