using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;

namespace Inventory.UnitTests.Domain;

public sealed class DomainRulesTests
{
    private static readonly Guid A = Guid.CreateVersion7();
    private static readonly Guid B = Guid.CreateVersion7();
    private static readonly Guid C = Guid.CreateVersion7();

    [Fact]
    public void Placing_a_node_under_itself_or_a_descendant_is_a_cycle()
    {
        // Tree: A → B → C (C's ancestors are B, A).
        Assert.True(UnitHierarchy.WouldCreateCycle(A, A, []));
        Assert.True(UnitHierarchy.WouldCreateCycle(A, C, [B, A]));
        Assert.False(UnitHierarchy.WouldCreateCycle(C, A, []));
        Assert.False(UnitHierarchy.WouldCreateCycle(B, C, [A]));
    }

    [Theory]
    [InlineData(TrackingModes.Serialized, false, false, false, 0)]
    [InlineData(TrackingModes.Quantity, true, true, true, 0)]
    [InlineData(TrackingModes.Quantity, false, false, false, 0)]
    [InlineData(TrackingModes.Serialized, true, false, false, 1)]
    [InlineData(TrackingModes.Serialized, false, true, false, 1)]
    [InlineData(TrackingModes.Quantity, false, false, true, 1)]
    [InlineData("BULK", false, false, false, 1)]
    public void Item_type_tracking_rules(string mode, bool lot, bool consumable, bool caseReturn, int expectedViolations)
    {
        var itemType = new ItemType
        {
            ItemCode = "X", Nomenclature = "X", TrackingModeCode = mode,
            IsLotTracked = lot, IsConsumable = consumable, RequiresCaseReturn = caseReturn, SerialPolicyCode = SerialPolicies.DefaultFor(mode),
        };

        Assert.Equal(expectedViolations, itemType.GetTrackingRuleViolations().Count);
    }

    [Theory]
    [InlineData(TrackingModes.Serialized, SerialPolicies.Required, 0)]
    [InlineData(TrackingModes.Serialized, SerialPolicies.Optional, 0)]
    [InlineData(TrackingModes.Quantity, SerialPolicies.None, 0)]
    [InlineData(TrackingModes.Serialized, SerialPolicies.None, 1)]
    [InlineData(TrackingModes.Quantity, SerialPolicies.Required, 1)]
    [InlineData(TrackingModes.Quantity, SerialPolicies.Optional, 1)]
    [InlineData(TrackingModes.Serialized, "SOMETIMES", 1)]
    public void Serial_policy_must_agree_with_the_tracking_mode(string mode, string policy, int expectedViolations)
    {
        var itemType = new ItemType { ItemCode = "X", Nomenclature = "X", TrackingModeCode = mode, SerialPolicyCode = policy };

        Assert.Equal(expectedViolations, itemType.GetTrackingRuleViolations().Count);
    }

    [Theory]
    [InlineData(TrackingModes.Serialized, SerialPolicies.Required, SerialPolicies.Required)]
    [InlineData(TrackingModes.Serialized, SerialPolicies.Optional, SerialPolicies.Optional)]
    [InlineData(TrackingModes.Quantity, SerialPolicies.Required, SerialPolicies.None)]
    public void A_quantity_tracked_item_never_has_serial_numbers_whatever_the_stored_policy(string mode, string stored, string effective)
    {
        var itemType = new ItemType { ItemCode = "X", Nomenclature = "X", TrackingModeCode = mode, SerialPolicyCode = stored };

        Assert.Equal(effective, itemType.EffectiveSerialPolicy);
    }

    [Fact]
    public void Valid_holdings_have_no_facet_violations()
    {
        var quantityRow = new Holding { PresenceCode = HoldingPresences.InStore, CustodianAppointmentId = A, Quantity = 40 };
        var serializedRow = new Holding { PresenceCode = HoldingPresences.OutOnDuty, SerializedItemId = B, CustodianPersonId = C, AssignedPersonId = C, Quantity = 1 };

        Assert.Empty(quantityRow.GetFacetRuleViolations());
        Assert.Empty(serializedRow.GetFacetRuleViolations());
    }

    [Fact]
    public void Serialized_holding_must_be_quantity_one_without_lot()
    {
        var row = new Holding { PresenceCode = HoldingPresences.InStore, SerializedItemId = A, LotId = B, CustodianAppointmentId = C, Quantity = 1 };

        Assert.Single(row.GetFacetRuleViolations());
    }

    [Fact]
    public void Role_grant_is_valid_inclusively_between_its_dates()
    {
        var grant = new UserRole { ValidFrom = new DateOnly(2026, 1, 1), ValidTo = new DateOnly(2026, 1, 31) };

        Assert.False(grant.IsValidOn(new DateOnly(2025, 12, 31)));
        Assert.True(grant.IsValidOn(new DateOnly(2026, 1, 1)));
        Assert.True(grant.IsValidOn(new DateOnly(2026, 1, 31)));
        Assert.False(grant.IsValidOn(new DateOnly(2026, 2, 1)));
        Assert.True(new UserRole { ValidFrom = new DateOnly(2026, 1, 1) }.IsValidOn(new DateOnly(2099, 1, 1)));
    }

    [Theory]
    [InlineData(1, 10, 10, null, true)]
    [InlineData(1, 10, 11, null, false)]
    [InlineData(5, null, 1, 4, false)]
    [InlineData(5, null, 1, 5, true)]
    [InlineData(5, null, 100, null, true)]
    public void Authorization_periods_overlap_when_they_share_a_day(int from, int? to, int otherFrom, int? otherTo, bool expected)
    {
        static DateOnly D(int day) => new DateOnly(2026, 1, 1).AddDays(day);
        var authorization = new ItemAuthorization { EffectiveFrom = D(from), EffectiveTo = to is null ? null : D(to.Value) };

        Assert.Equal(expected, authorization.Overlaps(D(otherFrom), otherTo is null ? null : D(otherTo.Value)));
    }
}
