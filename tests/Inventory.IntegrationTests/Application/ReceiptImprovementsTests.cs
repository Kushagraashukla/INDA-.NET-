using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Personnel;
using Inventory.Domain.Modules.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Workflow 5 improvements: serial policy rules, supporting documents, restricted catalogue creation and configurable board checks.</summary>
public sealed class ReceiptImprovementsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Today = new(2026, 1, 1);
    private static readonly byte[] Pdf = [.. "%PDF-1.4\n%test\n"u8];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    private static async Task<(ServiceTestHost Host, Guid Qm, Guid Jco)> StartAsync()
    {
        var host = await ServiceTestHost.CreateAsync();
        var qm = await host.CreateUserWithGrantAsync("qm", host.World.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptRegister]);
        var jco = await host.CreateUserWithGrantAsync("jco", host.World.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptCustody]);
        return (host, qm, jco);
    }

    private static CreateExpectedReceipt Receipt(ServiceTestHost host, params ExpectedReceiptLineInput[] lines) =>
        new(host.World.Battalion.Id, host.World.Store.Id, ReceiptTypes.SupplyOrder, Today, null, "Depot", "SO/1", Today, null, lines);

    private static async Task<string> CodeOf(Func<Task> action) => (await Assert.ThrowsAsync<BusinessRuleException>(action)).Code;

    private static Task<string> CreateCode(ServiceTestHost host, params ExpectedReceiptLineInput[] lines) =>
        CodeOf(() => host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host, lines), Ct)));

    [Fact]
    public async Task Serial_rules_follow_the_item_policy_one_serial_per_item()
    {
        var (host, qm, _) = await StartAsync();
        using var _h = host;
        host.CurrentUser.UserId = qm;
        var rifle = host.World.Rifle.Id;

        Assert.Equal("rcp.lines.serial_missing", await CreateCode(host, new ExpectedReceiptLineInput(rifle, 2, null, null, ["A1"])));
        Assert.Equal("rcp.lines.serial_blank", await CreateCode(host, new ExpectedReceiptLineInput(rifle, 2, null, null, ["A1", " "])));
        Assert.Equal("rcp.lines.serial_format", await CreateCode(host, new ExpectedReceiptLineInput(rifle, 2, null, null, ["A1, A2", "A3"])));
        Assert.Equal("rcp.lines.serial_duplicate", await CreateCode(host, new ExpectedReceiptLineInput(rifle, 2, null, null, ["A1", "a1"])));
        Assert.Equal("rcp.lines.serial_extra", await CreateCode(host, new ExpectedReceiptLineInput(rifle, 1, null, null, ["A1", "A2"])));
        Assert.Equal("rcp.lines.serials_none", await CreateCode(host, new ExpectedReceiptLineInput(host.World.Helmet.Id, 3, null, null, ["H1", "H2", "H3"])));

        var id = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host,
            new ExpectedReceiptLineInput(rifle, 2, null, null, ["A1", "A2"]), new ExpectedReceiptLineInput(host.World.Helmet.Id, 5, null, null, null)), Ct));
        var detail = await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(id, Ct));
        Assert.Equal(["A1", "A2"], detail.Lines.Single(l => l.ItemTypeId == rifle).Serials);
        Assert.Empty(detail.Lines.Single(l => l.ItemTypeId == host.World.Helmet.Id).Serials ?? []);
        Assert.Equal(SerialPolicies.None, detail.Lines.Single(l => l.ItemTypeId == host.World.Helmet.Id).SerialPolicyCode);
    }

    [Fact]
    public async Task Optional_policy_accepts_fewer_serials_than_the_quantity()
    {
        var (host, qm, _) = await StartAsync();
        using var _h = host;
        await using (var context = host.NewContext())
        {
            (await context.ItemTypes.SingleAsync(t => t.Id == host.World.Rifle.Id, Ct)).SerialPolicyCode = SerialPolicies.Optional;
            await context.SaveChangesAsync(Ct);
        }

        host.CurrentUser.UserId = qm;
        var id = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host, new ExpectedReceiptLineInput(host.World.Rifle.Id, 3, null, null, ["A1", "", ""])), Ct));
        Assert.Equal(["A1"], (await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(id, Ct))).Lines.Single().Serials);
        Assert.Equal("rcp.lines.serial_extra", await CreateCode(host, new ExpectedReceiptLineInput(host.World.Rifle.Id, 1, null, null, ["A1", "A2"])));
    }

    [Fact]
    public async Task Documents_are_checked_by_content_size_and_permission_and_can_be_downloaded_and_removed()
    {
        var (host, qm, jco) = await StartAsync();
        using var _h = host;
        host.CurrentUser.UserId = qm;
        var receipt = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host, new ExpectedReceiptLineInput(host.World.Helmet.Id, 2, null, null, null)), Ct));

        Assert.Equal("rcp.attachment.type", await CodeOf(() => host.RunAsync<ReceiptDocumentService, Guid>(s => s.UploadAsync(receipt, "fake.pdf", "just text"u8.ToArray(), Ct))));
        Assert.Equal("rcp.attachment.empty", await CodeOf(() => host.RunAsync<ReceiptDocumentService, Guid>(s => s.UploadAsync(receipt, "a.pdf", [], Ct))));
        var big = new byte[ReceiptAttachmentRules.MaxBytes + 1];
        Pdf.CopyTo(big, 0);
        Assert.Equal("rcp.attachment.size", await CodeOf(() => host.RunAsync<ReceiptDocumentService, Guid>(s => s.UploadAsync(receipt, "big.pdf", big, Ct))));

        var pdf = await host.RunAsync<ReceiptDocumentService, Guid>(s => s.UploadAsync(receipt, "challan.pdf", Pdf, Ct));
        var png = await host.RunAsync<ReceiptDocumentService, Guid>(s => s.UploadAsync(receipt, "photo.png", Png, Ct));
        var file = await host.RunAsync<ReceiptQueries, ReceiptAttachmentFile>(q => q.GetAttachmentAsync(receipt, pdf, Ct));
        Assert.Equal(Pdf, file.Content);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Pdf)), file.Sha256.ToLowerInvariant());
        Assert.Equal(2, (await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct))).Attachments!.Count);

        // A user without the register permission cannot attach or remove.
        host.CurrentUser.UserId = jco;
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<ReceiptDocumentService, Guid>(s => s.UploadAsync(receipt, "x.pdf", Pdf, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<ReceiptDocumentService>(s => s.RemoveAsync(receipt, png, null, Ct)));

        host.CurrentUser.UserId = qm;
        await host.RunAsync<ReceiptDocumentService>(s => s.RemoveAsync(receipt, png, "wrong file", Ct));
        var left = (await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(receipt, Ct))).Attachments;
        Assert.Equal(["challan.pdf"], left!.Select(a => a.FileName));
        Assert.Equal("rcp.attachment.removed", await CodeOf(() => host.RunAsync<ReceiptQueries, ReceiptAttachmentFile>(q => q.GetAttachmentAsync(receipt, png, Ct))));
    }

    [Fact]
    public async Task Catalogue_items_can_be_created_from_a_receipt_only_with_the_narrow_permission_and_only_once()
    {
        var (host, qm, _) = await StartAsync();
        using var _h = host;
        var narrow = await host.CreateUserWithGrantAsync("narrow", host.World.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptCatalogueCreate]);
        var each = host.World.Each.Id;
        CreateReceiptItem Item(string code, string name, string policy, string? prefix = null) =>
            new(host.World.Battalion.Id, host.World.Arms.Id, code, name, null, null, policy, each, false, prefix);

        host.CurrentUser.UserId = qm;
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<ReceiptItemService, ReceiptItemCreated>(s => s.CreateAsync(Item("KNF", "Knife", SerialPolicies.None), Ct)));

        host.CurrentUser.UserId = narrow;
        var created = await host.RunAsync<ReceiptItemService, ReceiptItemCreated>(s => s.CreateAsync(Item("KNF", "Knife", SerialPolicies.None), Ct));
        Assert.Equal((TrackingModes.Quantity, SerialPolicies.None), (created.TrackingModeCode, created.SerialPolicyCode));
        Assert.Equal("inv.item_type.duplicate_nomenclature", await CodeOf(() => host.RunAsync<ReceiptItemService, ReceiptItemCreated>(s => s.CreateAsync(Item("KNF2", "knife", SerialPolicies.None), Ct))));
        Assert.Equal("rcp.item.prefix_needed", await CodeOf(() => host.RunAsync<ReceiptItemService, ReceiptItemCreated>(s => s.CreateAsync(Item("BAY", "Bayonet", SerialPolicies.Optional), Ct))));
        var optional = await host.RunAsync<ReceiptItemService, ReceiptItemCreated>(s => s.CreateAsync(Item("BAY", "Bayonet", SerialPolicies.Optional, "SNP/BAY"), Ct));
        Assert.Equal((TrackingModes.Serialized, SerialPolicies.Optional), (optional.TrackingModeCode, optional.SerialPolicyCode));

        // The narrow permission does not open the rest of catalogue management.
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<CatalogueService, Guid>(s => s.CreateItemTypeAsync(
            new CreateItemType(host.World.Arms.Id, "X1", "Other", null, null, TrackingModes.Quantity, false, false, false, each, false), Ct)));
    }

    [Fact]
    public async Task Board_checks_can_be_reconfigured_and_receipts_already_registered_keep_their_own_copy()
    {
        var (host, qm, _) = await StartAsync();
        using var _h = host;
        var unit = host.World.Battalion.Id;
        host.CurrentUser.UserId = host.AdminUserId;
        var defaults = await host.RunAsync<ReceiptCheckSetupService, IReadOnlyList<CheckDefinitionView>>(s => s.GetAsync(unit, Ct));
        Assert.Equal(3, defaults.Count);

        host.CurrentUser.UserId = qm;
        var before = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host, new ExpectedReceiptLineInput(host.World.Helmet.Id, 1, null, null, null)), Ct));

        host.CurrentUser.UserId = host.AdminUserId;
        Task Set(params CheckDefinitionInput[] c) => host.RunAsync<ReceiptCheckSetupService>(s => s.SetAsync(new SetCheckDefinitions(unit, c), Ct));
        Assert.Equal("validation.required", await CodeOf(() => Set(new CheckDefinitionInput(null, " ", null, true))));
        Assert.Equal("rcp.checks.duplicate", await CodeOf(() => Set(new CheckDefinitionInput(null, "Seals", null, true), new CheckDefinitionInput(null, "seals", null, false))));
        Assert.Equal("rcp.checks.mandatory", await CodeOf(() => Set(new CheckDefinitionInput(null, "Seals", null, false))));
        Assert.Equal("rcp.checks.count", await CodeOf(() => Set()));

        await Set(new CheckDefinitionInput(null, "Seals intact", "Look at every seal", true), new CheckDefinitionInput(null, "Photos taken", null, false));
        host.CurrentUser.UserId = qm;
        var after = await host.RunAsync<ReceiptService, Guid>(s => s.CreateAsync(Receipt(host, new ExpectedReceiptLineInput(host.World.Helmet.Id, 1, null, null, null)), Ct));

        var oldSheet = (await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(before, Ct))).CheckSheet!;
        var newSheet = (await host.RunAsync<ReceiptQueries, ReceiptDetail>(q => q.GetAsync(after, Ct))).CheckSheet!;
        Assert.Equal(3, oldSheet.Count);
        Assert.Equal(["Seals intact", "Photos taken"], newSheet.Select(c => c.Title));
        Assert.Equal([true, false], newSheet.Select(c => c.IsMandatory));

        // Only people with settings.manage may change the list.
        await Assert.ThrowsAsync<AccessDeniedException>(() => Set(new CheckDefinitionInput(null, "Any", null, true)));
    }
}
