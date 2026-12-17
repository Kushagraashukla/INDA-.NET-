using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Demands;

namespace Inventory.UnitTests.Application;

public sealed class ReturnReceivingRulesTests
{
    private static readonly Guid Battalion = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid OtherCompany = Guid.NewGuid();

    private static ReturnRequestState Request(string status = "PRESENTED") => new(Guid.NewGuid(), status, Company);

    private static ReturnLineState SerialLine(string serial = "RIF-100", string status = "EXPECTED", int received = 0) =>
        new(Guid.NewGuid(), status, new ReturnLineFacts(Guid.NewGuid(), Guid.NewGuid(), serial, null, 1, received, null));

    private static ReturnLineState LotLine(Guid? lot = null, int expected = 10, string status = "EXPECTED", int received = 0) =>
        new(Guid.NewGuid(), status, new ReturnLineFacts(Guid.NewGuid(), Guid.NewGuid(), null, lot ?? Guid.NewGuid(), expected, received, null));

    private static string CodeOf(Action act) => Assert.Throws<BusinessRuleException>(act).Code;

    private static ReceiptDecision Receive(ReturnLineState line, PresentedItem item, ReturnRequestState? request = null, Guid? unit = null, int outstanding = 100) =>
        ReturnReceivingRules.ValidateReceipt(request ?? Request(), [line], item, unit ?? Company, [Battalion], outstanding);

    private static string ReceiveCode(ReturnLineState line, PresentedItem item, ReturnRequestState? request = null, Guid? unit = null, int outstanding = 100) =>
        CodeOf(() => Receive(line, item, request, unit, outstanding));

    // ---------- presentation ----------

    [Fact]
    public void A_requested_request_is_presented_with_all_its_expected_lines()
    {
        var a = SerialLine();
        var b = LotLine();
        ReturnReceivingRules.ValidatePresentation(Request("REQUESTED"), [a, b], [a.LineId, b.LineId]);
    }

    [Theory]
    [InlineData("CANCELLED", "ret.present.cancelled")]
    [InlineData("CLOSED", "ret.present.closed")]
    [InlineData("PRESENTED", "ret.present.already_presented")]
    [InlineData("RECEIVED", "ret.present.already_presented")]
    [InlineData("ACCOUNTED", "ret.present.already_presented")]
    [InlineData("BOGUS", "ret.request.status_invalid")]
    public void A_request_that_is_not_waiting_to_be_presented_is_refused(string status, string code)
    {
        var line = SerialLine();
        Assert.Equal(code, CodeOf(() => ReturnReceivingRules.ValidatePresentation(Request(status), [line], [line.LineId])));
    }

    [Fact]
    public void An_unknown_request_or_line_is_refused()
    {
        var line = SerialLine();
        Assert.Equal("ret.request.not_found", CodeOf(() => ReturnReceivingRules.ValidatePresentation(null, [line], [line.LineId])));
        Assert.Equal("ret.line.not_found", CodeOf(() => ReturnReceivingRules.ValidatePresentation(Request("REQUESTED"), [line], [Guid.NewGuid()])));
    }

    [Fact]
    public void A_line_cannot_be_presented_twice_and_cancelled_lines_are_not_presentable()
    {
        var line = SerialLine();
        var cancelled = SerialLine("RIF-2", "CANCELLED");
        Assert.Equal("ret.present.duplicate_line", CodeOf(() => ReturnReceivingRules.ValidatePresentation(Request("REQUESTED"), [line], [line.LineId, line.LineId])));
        Assert.Equal("ret.present.line_not_open", CodeOf(() => ReturnReceivingRules.ValidatePresentation(Request("REQUESTED"), [line, cancelled], [line.LineId, cancelled.LineId])));
        Assert.Equal("ret.present.no_lines", CodeOf(() => ReturnReceivingRules.ValidatePresentation(Request("REQUESTED"), [line], [])));
    }

    [Fact]
    public void Presentation_must_cover_every_expected_line_and_changes_no_quantity()
    {
        var a = SerialLine();
        var b = LotLine();
        var cancelled = SerialLine("RIF-3", "CANCELLED");
        Assert.Equal("ret.present.incomplete", CodeOf(() => ReturnReceivingRules.ValidatePresentation(Request("REQUESTED"), [a, b], [a.LineId])));
        ReturnReceivingRules.ValidatePresentation(Request("REQUESTED"), [a, cancelled], [a.LineId]); // a cancelled line need not be presented
        Assert.Equal(1, a.Facts.ExpectedQuantity);
        Assert.Equal(10, b.Facts.ExpectedQuantity);
    }

    // ---------- receiving: request and line state ----------

    [Theory]
    [InlineData("REQUESTED", "ret.receive.not_presented")]
    [InlineData("CANCELLED", "ret.receive.request_cancelled")]
    [InlineData("CLOSED", "ret.receive.request_closed")]
    [InlineData("RECEIVED", "ret.receive.wrong_status")]
    [InlineData("VERIFIED", "ret.receive.wrong_status")]
    public void Receiving_needs_a_presented_request(string status, string code)
    {
        var line = SerialLine();
        Assert.Equal(code, ReceiveCode(line, new PresentedItem(line.LineId, 1, "RIF-100", null), Request(status)));
    }

    [Fact]
    public void Unknown_request_line_or_item_is_refused()
    {
        var line = SerialLine();
        Assert.Equal("ret.request.not_found", CodeOf(() => ReturnReceivingRules.ValidateReceipt(null, [line], new PresentedItem(line.LineId, 1, "RIF-100", null), Company, [], 1)));
        Assert.Equal("ret.line.not_found", ReceiveCode(line, new PresentedItem(Guid.NewGuid(), 1, "RIF-100", null)));
        Assert.Equal("ret.receive.item_required", CodeOf(() => ReturnReceivingRules.ValidateReceipt(Request(), [line], null, Company, [], 1)));
    }

    [Fact]
    public void A_line_that_was_already_received_or_cancelled_is_refused()
    {
        var received = SerialLine(status: "RECEIVED", received: 1);
        var posted = LotLine(status: "POSTED", received: 10);
        var cancelled = SerialLine(status: "CANCELLED");
        Assert.Equal("ret.receive.duplicate", ReceiveCode(received, new PresentedItem(received.LineId, 1, "RIF-100", null)));
        Assert.Equal("ret.receive.duplicate", ReceiveCode(posted, new PresentedItem(posted.LineId, 1, null, posted.Facts.LotId)));
        Assert.Equal("ret.receive.line_cancelled", ReceiveCode(cancelled, new PresentedItem(cancelled.LineId, 1, "RIF-100", null)));
    }

    // ---------- quantities ----------

    [Fact]
    public void A_full_receipt_has_no_shortfall_and_a_partial_one_reports_it()
    {
        var lot = LotLine(expected: 10);
        var full = Receive(lot, new PresentedItem(lot.LineId, 10, null, lot.Facts.LotId));
        var partial = Receive(lot, new PresentedItem(lot.LineId, 6, null, lot.Facts.LotId));
        Assert.Equal(new ReceiptDecision(lot.LineId, 10, null, 0), full);
        Assert.Equal(new ReceiptDecision(lot.LineId, 6, null, 4), partial);
        Assert.Equal(10, lot.Facts.ExpectedQuantity); // the expected quantity is never changed
    }

    [Theory]
    [InlineData(0, "ret.line.quantity")]
    [InlineData(-3, "ret.line.quantity")]
    [InlineData(11, "ret.line.over_return")]
    public void Zero_negative_and_excessive_quantities_are_refused(int quantity, string code)
    {
        var lot = LotLine(expected: 10);
        Assert.Equal(code, ReceiveCode(lot, new PresentedItem(lot.LineId, quantity, null, lot.Facts.LotId)));
    }

    [Fact]
    public void The_quantity_may_not_exceed_what_is_still_outstanding_on_the_issue_line()
    {
        var lot = LotLine(expected: 10);
        var item = new PresentedItem(lot.LineId, 8, null, lot.Facts.LotId);
        Assert.Equal("ret.line.exceeds_outstanding", ReceiveCode(lot, item, outstanding: 7));
        Assert.Equal("ret.line.exceeds_outstanding", ReceiveCode(lot, item, outstanding: -1));
        Assert.Equal(8, Receive(lot, item, outstanding: 8).ReceivedQuantity);
    }

    // ---------- serial ----------

    [Theory]
    [InlineData("RIF-100")]
    [InlineData("rif-100")]
    [InlineData("  RIF-100  ")]
    [InlineData("\tRif-100\n")]
    public void A_matching_serial_is_accepted_ignoring_case_and_surrounding_whitespace(string typed)
    {
        var line = SerialLine("RIF-100");
        var decision = Receive(line, new PresentedItem(line.LineId, 1, typed, null));
        Assert.Equal("RIF-100", decision.ReceivedSerial); // recorded as on the issue, not as typed
    }

    [Theory]
    [InlineData("RIF-101", "ret.line.wrong_serial")]
    [InlineData("RIF 100", "ret.line.wrong_serial")]
    [InlineData("", "ret.line.serial_required")]
    [InlineData("   ", "ret.line.serial_required")]
    [InlineData(null, "ret.line.serial_required")]
    public void A_different_or_missing_serial_is_refused(string? typed, string code)
    {
        var line = SerialLine("RIF-100");
        Assert.Equal(code, ReceiveCode(line, new PresentedItem(line.LineId, 1, typed, null)));
    }

    [Fact]
    public void A_serial_given_for_a_lot_line_is_refused()
    {
        var lot = LotLine();
        Assert.Equal("ret.line.serial_not_expected", ReceiveCode(lot, new PresentedItem(lot.LineId, 1, "RIF-1", null)));
    }

    // ---------- lot ----------

    [Fact]
    public void The_lot_must_match_the_issue_record()
    {
        var lot = LotLine();
        Receive(lot, new PresentedItem(lot.LineId, 5, null, lot.Facts.LotId));
        Assert.Equal("ret.line.wrong_lot", ReceiveCode(lot, new PresentedItem(lot.LineId, 5, null, Guid.NewGuid())));
        Assert.Equal("ret.line.lot_required", ReceiveCode(lot, new PresentedItem(lot.LineId, 5, null, null)));
        Assert.Equal("ret.line.lot_required", ReceiveCode(lot, new PresentedItem(lot.LineId, 5, null, Guid.Empty)));
    }

    [Fact]
    public void A_lot_given_for_a_serial_line_is_refused()
    {
        var line = SerialLine();
        // a lot alone on a serial line: the serial is checked first, so the missing serial is what is reported
        Assert.Equal("ret.line.serial_required", ReceiveCode(line, new PresentedItem(line.LineId, 1, null, Guid.NewGuid())));
        // the lot rule itself, for a line that has no lot
        Assert.Equal("ret.line.lot_not_expected", CodeOf(() => ReturnReceivingRules.RequireLotMatches(line.Facts, Guid.NewGuid())));
        ReturnReceivingRules.RequireLotMatches(line.Facts, null);
    }

    [Fact]
    public void Serial_and_lot_together_are_refused_before_any_matching()
    {
        var line = SerialLine();
        var lot = LotLine();
        Assert.Equal("ret.receive.serial_and_lot", ReceiveCode(line, new PresentedItem(line.LineId, 1, "RIF-100", Guid.NewGuid())));
        Assert.Equal("ret.receive.serial_and_lot", ReceiveCode(lot, new PresentedItem(lot.LineId, 1, "RIF-100", lot.Facts.LotId)));
    }

    // ---------- unit scope ----------

    [Fact]
    public void Receiving_is_allowed_for_the_own_unit_and_a_unit_above_but_not_sideways_or_below()
    {
        var line = SerialLine();
        var item = new PresentedItem(line.LineId, 1, "RIF-100", null);
        Receive(line, item, unit: Company);
        Receive(line, item, unit: Battalion);
        Assert.Equal("ret.receive.cross_unit", ReceiveCode(line, item, unit: OtherCompany));
        Assert.Equal("ret.receive.unit_required", ReceiveCode(line, item, unit: Guid.Empty));
    }

    // ---------- separation of duties (existing rule, pinned for the receiving step) ----------

    [Fact]
    public void The_receiver_cannot_be_the_verifier()
    {
        var receiver = Guid.NewGuid();
        Assert.Equal("ret.verify.same_person", CodeOf(() => ReturnRequestRules.RequireIndependentVerifier(receiver, receiver)));
        ReturnRequestRules.RequireIndependentVerifier(receiver, Guid.NewGuid());
    }

    // ---------- determinism ----------

    [Fact]
    public void The_same_wrong_input_always_gives_the_same_code()
    {
        var line = SerialLine();
        var item = new PresentedItem(line.LineId, 0, "WRONG", Guid.NewGuid());
        var codes = Enumerable.Range(0, 5).Select(_ => ReceiveCode(line, item, Request("PRESENTED"), OtherCompany)).Distinct().ToList();
        Assert.Equal(["ret.receive.cross_unit"], codes); // scope is checked before the item is examined
    }
}
