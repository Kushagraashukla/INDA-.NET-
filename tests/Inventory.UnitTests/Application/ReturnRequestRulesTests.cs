using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Demands;

namespace Inventory.UnitTests.Application;

public sealed class ReturnRequestRulesTests
{
    private static ReturnLineFacts Serial(string serial = "SN-1", Guid? issueLine = null) =>
        new(issueLine ?? Guid.NewGuid(), Guid.NewGuid(), serial, null, 1, 0, null);

    private static ReturnLineFacts Lot(int qty = 10) => new(Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(), qty, 0, null);

    private static string CodeOf(Action act) => Assert.Throws<BusinessRuleException>(act).Code;

    [Fact]
    public void The_status_vocabulary_has_unreturned_but_no_assessment_status()
    {
        Assert.Equal(["EXPECTED", "RECEIVED", "POSTED", "CANCELLED"], ReturnLineStatuses.All);
        Assert.DoesNotContain("ASSESSED", ReturnRequestStatuses.All);
        Assert.Contains("UNRETURNED", ReturnRequestStatuses.All);
        Assert.True(ReturnRequestRules.CanMoveRequest("REQUESTED", "UNRETURNED"));
        Assert.True(ReturnRequestRules.CanMoveRequest("PRESENTED", "UNRETURNED"));
        Assert.False(ReturnRequestRules.CanMoveRequest("RECEIVED", "UNRETURNED"));
    }

    [Fact]
    public void Requests_follow_the_brief_order_and_cannot_skip_steps()
    {
        string[] order = ["REQUESTED", "PRESENTED", "RECEIVED", "VERIFIED", "ACKNOWLEDGED", "ACCOUNTED", "CLOSED"];
        for (var i = 0; i < order.Length - 1; i++)
        {
            Assert.True(ReturnRequestRules.CanMoveRequest(order[i], order[i + 1]));
        }

        Assert.False(ReturnRequestRules.CanMoveRequest("REQUESTED", "VERIFIED"));
        Assert.False(ReturnRequestRules.CanMoveRequest("VERIFIED", "ACCOUNTED"));
        Assert.Equal("ret.request.bad_transition", CodeOf(() => ReturnRequestRules.RequireRequestMove("RECEIVED", "ACCOUNTED")));
    }

    [Theory]
    [InlineData("PRESENTED")]
    [InlineData("RECEIVED")]
    [InlineData("VERIFIED")]
    [InlineData("ACCOUNTED")]
    [InlineData("CLOSED")]
    public void Cancelling_after_presentation_is_not_allowed_until_authority_defines_it(string from) =>
        Assert.False(ReturnRequestRules.CanMoveRequest(from, "CANCELLED"));

    [Fact]
    public void Terminal_states_do_not_move()
    {
        foreach (var to in ReturnRequestStatuses.All)
        {
            Assert.False(ReturnRequestRules.CanMoveRequest("CLOSED", to));
            Assert.False(ReturnRequestRules.CanMoveRequest("CANCELLED", to));
        }

        foreach (var to in ReturnLineStatuses.All)
        {
            Assert.False(ReturnRequestRules.CanMoveLine("POSTED", to));
            Assert.False(ReturnRequestRules.CanMoveLine("CANCELLED", to));
        }
    }

    [Fact]
    public void Lines_go_expected_received_posted_and_can_be_released()
    {
        Assert.True(ReturnRequestRules.CanMoveLine("EXPECTED", "RECEIVED"));
        Assert.True(ReturnRequestRules.CanMoveLine("RECEIVED", "POSTED"));
        Assert.True(ReturnRequestRules.CanMoveLine("EXPECTED", "CANCELLED"));
        Assert.True(ReturnRequestRules.CanMoveLine("RECEIVED", "CANCELLED"));
        Assert.False(ReturnRequestRules.CanMoveLine("EXPECTED", "POSTED"));
        Assert.Equal("ret.line.bad_transition", CodeOf(() => ReturnRequestRules.RequireLineMove("EXPECTED", "POSTED")));
    }

    [Fact]
    public void Only_expected_and_received_lines_are_open()
    {
        Assert.True(ReturnLineStatuses.IsOpen("EXPECTED"));
        Assert.True(ReturnLineStatuses.IsOpen("RECEIVED"));
        Assert.False(ReturnLineStatuses.IsOpen("POSTED"));
        Assert.False(ReturnLineStatuses.IsOpen("CANCELLED"));
    }

    [Fact]
    public void A_valid_request_with_serial_and_lot_lines_passes() =>
        ReturnRequestRules.ValidateNewLines([Serial(), Lot()]);

    [Fact]
    public void A_request_without_lines_is_refused() =>
        Assert.Equal("ret.request.no_lines", CodeOf(() => ReturnRequestRules.ValidateNewLines([])));

    [Fact]
    public void The_same_issue_line_twice_in_one_request_is_refused()
    {
        var id = Guid.NewGuid();
        Assert.Equal("ret.line.duplicate", CodeOf(() => ReturnRequestRules.ValidateNewLines([Serial("A", id), Serial("B", id)])));
    }

    [Fact]
    public void Bad_line_shapes_are_refused()
    {
        var id = Guid.NewGuid();
        Assert.Equal("ret.line.quantity", CodeOf(() => ReturnRequestRules.ValidateNewLines([Lot(0)])));
        Assert.Equal("ret.line.serial_and_lot", CodeOf(() => ReturnRequestRules.ValidateNewLines([new(id, Guid.NewGuid(), "S", Guid.NewGuid(), 1, 0, null)])));
        Assert.Equal("ret.line.serial_quantity", CodeOf(() => ReturnRequestRules.ValidateNewLines([new(id, Guid.NewGuid(), "S", null, 2, 0, null)])));
        Assert.Equal("ret.line.already_received", CodeOf(() => ReturnRequestRules.ValidateNewLines([new(id, Guid.NewGuid(), null, Guid.NewGuid(), 5, 1, null)])));
    }

    [Fact]
    public void A_second_open_return_for_the_same_issue_line_is_refused()
    {
        var open = Guid.NewGuid();
        Assert.Equal("ret.line.open_return_exists", CodeOf(() => ReturnRequestRules.RequireNoOpenDuplicate([Guid.NewGuid(), open], new HashSet<Guid> { open })));
        ReturnRequestRules.RequireNoOpenDuplicate([Guid.NewGuid()], new HashSet<Guid> { open });
    }

    [Fact]
    public void A_wrong_serial_is_refused_and_a_correct_one_accepted()
    {
        var line = Serial("RIF-1001");
        ReturnRequestRules.RequireSerialMatches(line, " RIF-1001 ");
        Assert.Equal("ret.line.wrong_serial", CodeOf(() => ReturnRequestRules.RequireSerialMatches(line, "RIF-1002")));
        ReturnRequestRules.RequireSerialMatches(line, "rif-1001"); // same item: the inventory serial column is case-insensitive
        Assert.Equal("ret.line.wrong_serial", CodeOf(() => ReturnRequestRules.RequireSerialMatches(line, "RIF-1001X")));
        Assert.Equal("ret.line.serial_required", CodeOf(() => ReturnRequestRules.RequireSerialMatches(line, "  ")));
        Assert.Equal("ret.line.serial_not_expected", CodeOf(() => ReturnRequestRules.RequireSerialMatches(Lot(), "X")));
        ReturnRequestRules.RequireSerialMatches(Lot(), null);
    }

    [Fact]
    public void Partial_quantity_is_allowed_but_not_more_than_expected_or_zero()
    {
        var line = Lot(10);
        ReturnRequestRules.RequireReceivableQuantity(line, 4);
        ReturnRequestRules.RequireReceivableQuantity(line, 10);
        Assert.Equal("ret.line.over_return", CodeOf(() => ReturnRequestRules.RequireReceivableQuantity(line, 11)));
        Assert.Equal("ret.line.quantity", CodeOf(() => ReturnRequestRules.RequireReceivableQuantity(line, 0)));
    }

    [Fact]
    public void The_receiver_cannot_verify_their_own_receipt()
    {
        var kn = Guid.NewGuid();
        Assert.Equal("ret.verify.same_person", CodeOf(() => ReturnRequestRules.RequireIndependentVerifier(kn, kn)));
        ReturnRequestRules.RequireIndependentVerifier(kn, Guid.NewGuid());
    }

    [Fact]
    public void A_request_needs_unit_soldier_reason_and_lines()
    {
        var u = Guid.NewGuid();
        var p = Guid.NewGuid();
        var r = Guid.NewGuid();
        ReturnRequestRules.ValidateNewRequest(u, p, r, [Serial()]);
        Assert.Equal("ret.request.unit_required", CodeOf(() => ReturnRequestRules.ValidateNewRequest(Guid.Empty, p, r, [Serial()])));
        Assert.Equal("ret.request.person_required", CodeOf(() => ReturnRequestRules.ValidateNewRequest(u, Guid.Empty, r, [Serial()])));
        Assert.Equal("ret.request.reason_required", CodeOf(() => ReturnRequestRules.ValidateNewRequest(u, p, Guid.Empty, [Serial()])));
        Assert.Equal("ret.request.no_lines", CodeOf(() => ReturnRequestRules.ValidateNewRequest(u, p, r, [])));
    }

    [Fact]
    public void Empty_or_invalid_references_are_refused()
    {
        Assert.Equal("ret.line.issue_line_required", CodeOf(() => ReturnRequestRules.ValidateNewLines([new(Guid.Empty, Guid.NewGuid(), "S", null, 1, 0, null)])));
        Assert.Equal("ret.line.item_type_required", CodeOf(() => ReturnRequestRules.ValidateNewLines([new(Guid.NewGuid(), Guid.Empty, "S", null, 1, 0, null)])));
        Assert.Equal("ret.line.lot_invalid", CodeOf(() => ReturnRequestRules.ValidateNewLines([new(Guid.NewGuid(), Guid.NewGuid(), null, Guid.Empty, 5, 0, null)])));
        Assert.Equal("ret.line.serial_invalid", CodeOf(() => ReturnRequestRules.ValidateNewLines([new(Guid.NewGuid(), Guid.NewGuid(), "  ", null, 1, 0, null)])));
    }

    [Theory]
    [InlineData(-1, "ret.line.quantity")]
    [InlineData(0, "ret.line.quantity")]
    public void Expected_quantity_below_one_is_refused(int qty, string code) =>
        Assert.Equal(code, CodeOf(() => ReturnRequestRules.ValidateNewLines([Lot(qty)])));

    [Theory]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void Expected_quantity_boundaries_that_are_valid_pass(int qty) => ReturnRequestRules.ValidateNewLines([Lot(qty)]);

    [Fact]
    public void Receiving_exactly_the_expected_quantity_passes_and_one_more_fails()
    {
        var line = Lot(3);
        ReturnRequestRules.RequireReceivableQuantity(line, 1);
        ReturnRequestRules.RequireReceivableQuantity(line, 3);
        Assert.Equal("ret.line.over_return", CodeOf(() => ReturnRequestRules.RequireReceivableQuantity(line, 4)));
        Assert.Equal("ret.line.quantity", CodeOf(() => ReturnRequestRules.RequireReceivableQuantity(line, -1)));
    }

    [Theory]
    [InlineData("XYZ", "REQUESTED")]
    [InlineData("REQUESTED", "XYZ")]
    [InlineData("", "")]
    public void Unknown_statuses_never_move(string from, string to)
    {
        Assert.False(ReturnRequestRules.CanMoveRequest(from, to));
        Assert.False(ReturnRequestRules.CanMoveLine(from, to));
    }

    [Fact]
    public void No_status_moves_to_itself_or_backwards()
    {
        foreach (var s in ReturnRequestStatuses.All)
        {
            Assert.False(ReturnRequestRules.CanMoveRequest(s, s));
        }

        Assert.False(ReturnRequestRules.CanMoveRequest("VERIFIED", "RECEIVED"));
        Assert.False(ReturnRequestRules.CanMoveLine("RECEIVED", "EXPECTED"));
    }

    [Fact]
    public void Several_open_duplicates_are_all_detected_and_empty_sets_pass()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        Assert.Equal("ret.line.open_return_exists", CodeOf(() => ReturnRequestRules.RequireNoOpenDuplicate([a, b], new HashSet<Guid> { b })));
        ReturnRequestRules.RequireNoOpenDuplicate([a, b], new HashSet<Guid>());
        ReturnRequestRules.RequireNoOpenDuplicate([], new HashSet<Guid> { a });
    }

    [Fact]
    public void A_soldier_of_another_unit_is_refused()
    {
        var unit = Guid.NewGuid();
        ReturnRequestRules.RequireSameUnit(unit, unit);
        Assert.Equal("ret.request.cross_unit", CodeOf(() => ReturnRequestRules.RequireSameUnit(unit, Guid.NewGuid())));
    }

    [Fact]
    public void A_quantity_beyond_what_is_outstanding_or_not_positive_is_refused()
    {
        ReturnRequestRules.RequireWithinOutstanding(1, 1);
        ReturnRequestRules.RequireWithinOutstanding(3, 5);
        Assert.Equal("ret.line.exceeds_outstanding", CodeOf(() => ReturnRequestRules.RequireWithinOutstanding(6, 5)));
        Assert.Equal("ret.line.quantity", CodeOf(() => ReturnRequestRules.RequireWithinOutstanding(0, 5)));
        Assert.Equal("ret.line.quantity", CodeOf(() => ReturnRequestRules.RequireWithinOutstanding(-1, 5)));
    }
}
