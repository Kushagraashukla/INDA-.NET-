using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Demands;

namespace Inventory.UnitTests.Application;

public sealed class ReturnDocumentPlannerTests
{
    private static ReturnPlanLine L(Guid doc, bool ammo = false) => new(Guid.NewGuid(), doc, ammo);

    [Fact]
    public void Lines_of_one_issue_document_share_one_return_document()
    {
        var d = Guid.NewGuid();
        var a = L(d);
        var b = L(d);
        var plan = ReturnDocumentPlanner.Plan([a, b], true);
        var one = Assert.Single(plan);
        Assert.Equal([a.IssueLineId, b.IssueLineId], one.IssueLineIds);
    }

    [Fact]
    public void Different_issue_documents_get_different_return_documents_in_input_order()
    {
        var d1 = Guid.NewGuid();
        var d2 = Guid.NewGuid();
        var plan = ReturnDocumentPlanner.Plan([L(d1), L(d2), L(d1)], true);
        Assert.Equal(2, plan.Count);
        Assert.Equal(d1, plan[0].IssueDocumentId);
        Assert.Equal(2, plan[0].IssueLineIds.Count);
        Assert.Equal(d2, plan[1].IssueDocumentId);
    }

    [Fact]
    public void Ammunition_is_kept_apart_when_the_setting_is_on()
    {
        var d = Guid.NewGuid();
        var plan = ReturnDocumentPlanner.Plan([L(d), L(d, ammo: true)], separateAmmunition: true);
        Assert.Equal(2, plan.Count);
        Assert.Single(plan, p => p.IsAmmunition);
    }

    [Fact]
    public void Ammunition_stays_with_the_rest_when_the_setting_is_off()
    {
        var d = Guid.NewGuid();
        var plan = ReturnDocumentPlanner.Plan([L(d), L(d, ammo: true)], separateAmmunition: false);
        var one = Assert.Single(plan);
        Assert.False(one.IsAmmunition);
        Assert.Equal(2, one.IssueLineIds.Count);
    }

    [Fact]
    public void Empty_duplicate_and_unreferenced_input_is_refused()
    {
        var d = Guid.NewGuid();
        var x = L(d);
        Assert.Equal("ret.plan.no_lines", Assert.Throws<BusinessRuleException>(() => ReturnDocumentPlanner.Plan([], true)).Code);
        Assert.Equal("ret.line.duplicate", Assert.Throws<BusinessRuleException>(() => ReturnDocumentPlanner.Plan([x, x], true)).Code);
        Assert.Equal("ret.plan.bad_reference", Assert.Throws<BusinessRuleException>(() => ReturnDocumentPlanner.Plan([new(Guid.Empty, d, false)], true)).Code);
        Assert.Equal("ret.plan.bad_reference", Assert.Throws<BusinessRuleException>(() => ReturnDocumentPlanner.Plan([new(Guid.NewGuid(), Guid.Empty, false)], true)).Code);
    }
}
