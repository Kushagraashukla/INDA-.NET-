using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Application.Workflows;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Inventory.IntegrationTests.Persistence;

/// <summary>
/// Database-level rules of the W3 return request tables (<c>dmd_return_request</c>, <c>dmd_return_line</c>) on a real, migrated
/// SQLite file in a throw-away directory. ENGINEERING DRAFT: the schema is not approved (T1-P1 pending). These tests prove the
/// constraints hold even when application validation is bypassed; they assert nothing about workflow or policy.
/// </summary>
public sealed class ReturnSchemaTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Fixture(WorkflowWorld w, Guid issueLine1, Guid issueLine2, Guid issueLine3, Guid returnLine1, Guid returnLine2)
    {
        public WorkflowWorld W { get; } = w;
        public Guid IssueLine1 { get; } = issueLine1;
        public Guid IssueLine2 { get; } = issueLine2;
        public Guid IssueLine3 { get; } = issueLine3;
        public Guid ReturnLine1 { get; } = returnLine1;
        public Guid ReturnLine2 { get; } = returnLine2;
        public DateTime T0 => W.Now;

        public ReturnRequest Request(string? number = null, Action<ReturnRequest>? change = null)
        {
            var r = new ReturnRequest
            {
                ReturnNumber = number ?? $"RET-2026-{Guid.NewGuid():N}"[..17],
                UnitId = W.Core.Battalion.Id,
                PersonId = W.Core.Rifleman.Id,
                ReasonValueId = W.Core.Rank.Id, // any lookup value: the FK does not restrict the list (the service must)
                RequestedByUserId = W.AdminUserId,
                RequestedAt = T0,
            };
            change?.Invoke(r);
            return r;
        }

        public ReturnLine Line(Guid requestId, Guid issueLineId, Action<ReturnLine>? change = null)
        {
            var l = new ReturnLine { RequestId = requestId, IssueLineId = issueLineId, ExpectedQuantity = 1 };
            change?.Invoke(l);
            return l;
        }

        public async Task SaveAsync(params object[] entities)
        {
            await using var context = W.Host.NewContext();
            context.AddRange(entities);
            await context.SaveChangesAsync(Ct);
        }

        public async Task<SqliteException> FailsAsync(params object[] entities)
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => SaveAsync(entities));
            return ex as SqliteException ?? Assert.IsType<SqliteException>(ex.InnerException);
        }

        public async Task<SqliteException> SqlFailsAsync(string sql)
        {
            await using var context = W.Host.NewContext();
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => context.Database.ExecuteSqlRawAsync(sql, Ct));
            return ex as SqliteException ?? Assert.IsType<SqliteException>(ex.InnerException);
        }

        public async Task<List<Dictionary<string, object?>>> QueryAsync(string sql)
        {
            await using var context = W.Host.NewContext();
            await context.Database.OpenConnectionAsync(Ct);
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = sql;
            var rows = new List<Dictionary<string, object?>>();
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                var row = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] = await reader.IsDBNullAsync(i, Ct) ? null : reader.GetValue(i);
                }

                rows.Add(row);
            }

            return rows;
        }
    }

    private static async Task<Fixture> CreateAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(10));
        var a = await w.IssueToRiflemanAsync(w.Helmets(1));
        var b = await w.IssueToRiflemanAsync(w.Helmets(1));
        var c = await w.IssueToRiflemanAsync(w.Helmets(1));
        var la = Assert.Single(await w.LinesAsync(a.IssueDocumentId));
        var lb = Assert.Single(await w.LinesAsync(b.IssueDocumentId));
        var lc = Assert.Single(await w.LinesAsync(c.IssueDocumentId));
        var ret = await w.Run<DocumentService, DocumentCreated>(s => s.CreateAsync(
            new CreateDocument(DocumentKinds.Return, w.Core.Battalion.Id, w.Earlier,
                [new(la.ItemTypeId, 1, RelatedLineId: la.Id), new(lb.ItemTypeId, 1, RelatedLineId: lb.Id)]), Ct));
        var rl = await w.LinesAsync(ret.DocumentId);
        return new Fixture(w, la.Id, lb.Id, lc.Id, rl[0].Id, rl[1].Id);
    }

    private static void Violates(SqliteException ex, int code, string name)
    {
        Assert.Equal(code, ex.SqliteExtendedErrorCode);
        Assert.Contains(name, ex.Message, StringComparison.Ordinal);
    }

    // ---------- shape ----------

    [Fact]
    public async Task Tables_have_exactly_the_reviewed_columns_and_no_policy_columns()
    {
        using var f = await Wrap(await CreateAsync());
        var request = (await f.F.QueryAsync("SELECT name FROM pragma_table_info('dmd_return_request')")).Select(r => (string)r["name"]!).ToHashSet();
        var line = (await f.F.QueryAsync("SELECT name FROM pragma_table_info('dmd_return_line')")).Select(r => (string)r["name"]!).ToHashSet();

        Assert.Equal(21, request.Count);
        Assert.Equal(10, line.Count);
        string[] absentOnRequest = ["assignment_id", "return_document_id", "soldier_acknowledgement_id", "kote_acknowledged_by_user_id", "kote_acknowledged_at", "cc_informed_at"];
        Assert.All(absentOnRequest, c => Assert.DoesNotContain(c, request));
        string[] absentOnLine = ["item_type_id", "serialized_item_id", "lot_id", "return_document_id"];
        Assert.All(absentOnLine, c => Assert.DoesNotContain(c, line));
        Assert.Contains("return_document_line_id", line);
    }

    [Fact]
    public async Task Every_foreign_key_is_restrict_and_points_at_the_reviewed_table()
    {
        using var f = await Wrap(await CreateAsync());
        var fks = await f.F.QueryAsync(
            "SELECT m.name AS tbl, p.\"from\" AS col, p.\"table\" AS target, p.on_delete AS on_delete " +
            "FROM sqlite_master m, pragma_foreign_key_list(m.name) p WHERE m.name IN ('dmd_return_request','dmd_return_line')");

        Assert.Equal(11, fks.Count);
        Assert.All(fks, r => Assert.Equal("RESTRICT", (string)r["on_delete"]!));
        var map = fks.ToDictionary(r => $"{r["tbl"]}.{r["col"]}", r => (string)r["target"]!);
        Assert.Equal("org_unit", map["dmd_return_request.unit_id"]);
        Assert.Equal("per_person", map["dmd_return_request.person_id"]);
        Assert.Equal("adm_lookup_value", map["dmd_return_request.reason_value_id"]);
        Assert.Equal("idn_user", map["dmd_return_request.requested_by_user_id"]);
        Assert.Equal("idn_user", map["dmd_return_request.received_by_user_id"]);
        Assert.Equal("idn_user", map["dmd_return_request.verified_by_user_id"]);
        Assert.Equal("idn_user", map["dmd_return_request.accounted_by_user_id"]);
        Assert.Equal("dmd_return_request", map["dmd_return_line.request_id"]);
        Assert.Equal("trx_document_line", map["dmd_return_line.issue_line_id"]);
        Assert.Equal("trx_document_line", map["dmd_return_line.return_document_line_id"]);
        Assert.Equal("adm_lookup_value", map["dmd_return_line.condition_value_id"]);
    }

    private sealed class Holder(Fixture f) : IDisposable
    {
        public Fixture F { get; } = f;
        public void Dispose() => F.W.Dispose();
    }

    private static Task<Holder> Wrap(Fixture f) => Task.FromResult(new Holder(f));

    // ---------- request CHECKs ----------

    [Fact]
    public async Task A_valid_request_and_line_are_stored_with_defaults()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var r = f.Request();
        await f.SaveAsync(r, f.Line(r.Id, f.IssueLine1));

        var row = Assert.Single(await f.QueryAsync($"SELECT status_code, row_version FROM dmd_return_request WHERE lower(id) = '{r.Id}'"));
        Assert.Equal("REQUESTED", row["status_code"]);
        Assert.Equal(1L, row["row_version"]);
        var line = Assert.Single(await f.QueryAsync($"SELECT line_status_code, received_quantity FROM dmd_return_line WHERE lower(request_id) = '{r.Id}'"));
        Assert.Equal("EXPECTED", line["line_status_code"]);
        Assert.Equal(0L, line["received_quantity"]);
    }

    [Fact]
    public async Task An_unknown_request_status_is_refused_and_every_p1_status_with_its_time_is_accepted()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        Violates(await f.FailsAsync(f.Request(change: r => r.StatusCode = "ASSESSED")), SqliteConstraint.Check, "ck_dmd_return_request_status_code");
        Violates(await f.FailsAsync(f.Request(change: r => r.StatusCode = "UNRETURNED")), SqliteConstraint.Check, "ck_dmd_return_request_cancelled_has_reason"); // a valid status, but it needs its reason

        var t = f.T0;
        var other = f.W.CheckerUserId;
        await f.SaveAsync(
            f.Request(change: r => r.StatusCode = "REQUESTED"),
            f.Request(change: r => { r.StatusCode = "PRESENTED"; r.PresentedAt = t; }),
            f.Request(change: r => { r.StatusCode = "RECEIVED"; r.PresentedAt = t; r.ReceivedAt = t; r.ReceivedByUserId = f.W.AdminUserId; }),
            f.Request(change: r => { r.StatusCode = "VERIFIED"; r.PresentedAt = t; r.ReceivedAt = t; r.ReceivedByUserId = f.W.AdminUserId; r.VerifiedAt = t; r.VerifiedByUserId = other; }),
            f.Request(change: r => r.StatusCode = "ACKNOWLEDGED"), // no column carries its meaning (D9 pending): nothing is invented
            f.Request(change: r => { r.StatusCode = "ACCOUNTED"; r.AccountedAt = t; r.AccountedByUserId = other; }),
            f.Request(change: r => { r.StatusCode = "CLOSED"; r.ClosedAt = t; }),
            f.Request(change: r => { r.StatusCode = "CANCELLED"; r.CancelReason = "test"; }));
    }

    [Fact]
    public async Task Number_and_cancellation_rules_hold()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        Violates(await f.FailsAsync(f.Request(change: r => r.ReturnNumber = "   ")), SqliteConstraint.Check, "ck_dmd_return_request_return_number_not_blank");
        Violates(await f.FailsAsync(f.Request(change: r => r.StatusCode = "CANCELLED")), SqliteConstraint.Check, "ck_dmd_return_request_cancelled_has_reason");

        var a = f.Request("RET-2026-0001");
        await f.SaveAsync(a);
        Violates(await f.FailsAsync(f.Request("RET-2026-0001")), SqliteConstraint.Unique, "dmd_return_request.return_number");
    }

    [Fact]
    public async Task A_step_user_and_time_must_be_set_together()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var t = f.T0;
        Violates(await f.FailsAsync(f.Request(change: r => { r.PresentedAt = t; r.ReceivedByUserId = f.W.AdminUserId; })), SqliteConstraint.Check, "ck_dmd_return_request_received_pair");
        Violates(await f.FailsAsync(f.Request(change: r => { r.PresentedAt = t; r.ReceivedAt = t; })), SqliteConstraint.Check, "ck_dmd_return_request_received_pair");
        Violates(await f.FailsAsync(f.Request(change: r => { r.PresentedAt = t; r.ReceivedAt = t; r.ReceivedByUserId = f.W.AdminUserId; r.VerifiedAt = t; })), SqliteConstraint.Check, "ck_dmd_return_request_verified_pair");
        Violates(await f.FailsAsync(f.Request(change: r => r.AccountedByUserId = f.W.AdminUserId)), SqliteConstraint.Check, "ck_dmd_return_request_accounted_pair");
    }

    [Fact]
    public async Task The_receiver_cannot_be_the_verifier_but_either_side_may_be_unset()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var t = f.T0;
        var kn = f.W.AdminUserId;
        Violates(await f.FailsAsync(f.Request(change: r => { r.PresentedAt = t; r.ReceivedAt = t; r.ReceivedByUserId = kn; r.VerifiedAt = t; r.VerifiedByUserId = kn; })),
            SqliteConstraint.Check, "ck_dmd_return_request_receiver_not_verifier");

        await f.SaveAsync(
            f.Request(change: r => { r.PresentedAt = t; r.ReceivedAt = t; r.ReceivedByUserId = kn; r.VerifiedAt = t; r.VerifiedByUserId = f.W.CheckerUserId; }),
            f.Request(change: r => { r.PresentedAt = t; r.ReceivedAt = t; r.ReceivedByUserId = kn; }));
    }

    [Fact]
    public async Task Timestamp_order_needs_every_predecessor_and_a_null_predecessor_does_not_slip_through()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var t = f.T0;
        var kn = f.W.AdminUserId;
        var kj = f.W.CheckerUserId;

        // presented before the request was raised
        Violates(await f.FailsAsync(f.Request(change: r => r.PresentedAt = t.AddMinutes(-1))), SqliteConstraint.Check, "ck_dmd_return_request_presented_order");
        // received with no presentation (NULL predecessor), and received before presentation
        Violates(await f.FailsAsync(f.Request(change: r => { r.ReceivedAt = t; r.ReceivedByUserId = kn; })), SqliteConstraint.Check, "ck_dmd_return_request_received_order");
        Violates(await f.FailsAsync(f.Request(change: r => { r.PresentedAt = t.AddMinutes(5); r.ReceivedAt = t; r.ReceivedByUserId = kn; })), SqliteConstraint.Check, "ck_dmd_return_request_received_order");
        // verified with no receipt (NULL predecessor), and verified before receipt
        Violates(await f.FailsAsync(f.Request(change: r => { r.VerifiedAt = t; r.VerifiedByUserId = kj; })), SqliteConstraint.Check, "ck_dmd_return_request_verified_order");
        Violates(await f.FailsAsync(f.Request(change: r => { r.PresentedAt = t; r.ReceivedAt = t.AddMinutes(5); r.ReceivedByUserId = kn; r.VerifiedAt = t.AddMinutes(1); r.VerifiedByUserId = kj; })),
            SqliteConstraint.Check, "ck_dmd_return_request_verified_order");

        // a correct chain, including equal timestamps, is accepted
        await f.SaveAsync(
            f.Request(change: r => { r.PresentedAt = t; r.ReceivedAt = t; r.ReceivedByUserId = kn; r.VerifiedAt = t; r.VerifiedByUserId = kj; }),
            f.Request(change: r => { r.PresentedAt = t.AddMinutes(1); r.ReceivedAt = t.AddMinutes(2); r.ReceivedByUserId = kn; r.VerifiedAt = t.AddMinutes(3); r.VerifiedByUserId = kj; }));
    }

    [Theory]
    [InlineData("PRESENTED", "ck_dmd_return_request_presented_status_time")]
    [InlineData("RECEIVED", "ck_dmd_return_request_received_status_time")]
    [InlineData("VERIFIED", "ck_dmd_return_request_verified_status_time")]
    [InlineData("ACCOUNTED", "ck_dmd_return_request_accounted_status_time")]
    [InlineData("CLOSED", "ck_dmd_return_request_closed_status_time")]
    public async Task A_status_that_implies_a_time_is_refused_without_it(string status, string constraint)
    {
        using var h = await Wrap(await CreateAsync());
        Violates(await h.F.FailsAsync(h.F.Request(change: r => r.StatusCode = status)), SqliteConstraint.Check, constraint);
    }

    // ---------- foreign keys ----------

    [Fact]
    public async Task Foreign_keys_refuse_unknown_parents_and_restrict_deleting_a_referenced_request()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Request(change: r => r.UnitId = Guid.NewGuid()))).SqliteExtendedErrorCode);
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Request(change: r => r.PersonId = Guid.NewGuid()))).SqliteExtendedErrorCode);
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Request(change: r => r.ReasonValueId = Guid.NewGuid()))).SqliteExtendedErrorCode);
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Request(change: r => r.RequestedByUserId = Guid.NewGuid()))).SqliteExtendedErrorCode);

        var r = f.Request();
        await f.SaveAsync(r);
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Line(r.Id, Guid.NewGuid()))).SqliteExtendedErrorCode);
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Line(Guid.NewGuid(), f.IssueLine1))).SqliteExtendedErrorCode);
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => l.ConditionValueId = Guid.NewGuid()))).SqliteExtendedErrorCode);
        Assert.Equal(SqliteConstraint.ForeignKey, (await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => l.ReturnDocumentLineId = Guid.NewGuid()))).SqliteExtendedErrorCode);

        await f.SaveAsync(f.Line(r.Id, f.IssueLine1));
        var delete = await f.SqlFailsAsync($"DELETE FROM dmd_return_request WHERE lower(id) = '{r.Id}'");
        Assert.Equal(SqliteConstraint.ForeignKeyRestrict, delete.SqliteExtendedErrorCode);
        Assert.Single(await f.QueryAsync($"SELECT id FROM dmd_return_request WHERE lower(id) = '{r.Id}'"));
    }

    // ---------- line CHECKs ----------

    [Fact]
    public async Task Line_status_and_quantity_rules_hold()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var r = f.Request();
        await f.SaveAsync(r);

        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => l.LineStatusCode = "DAMAGED")), SqliteConstraint.Check, "ck_dmd_return_line_line_status_code");
        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => l.ExpectedQuantity = 0)), SqliteConstraint.Check, "ck_dmd_return_line_expected_quantity_positive");
        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => { l.ExpectedQuantity = 2; l.ReceivedQuantity = 3; l.LineStatusCode = "RECEIVED"; })), SqliteConstraint.Check, "ck_dmd_return_line_received_quantity_range");
        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => { l.LineStatusCode = "CANCELLED"; l.ReceivedQuantity = -1; })), SqliteConstraint.Check, "ck_dmd_return_line_received_quantity_range");
        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => { l.ReceivedQuantity = 1; })), SqliteConstraint.Check, "ck_dmd_return_line_expected_has_none_received");
        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => l.LineStatusCode = "RECEIVED")), SqliteConstraint.Check, "ck_dmd_return_line_received_or_posted_has_quantity");
        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => { l.LineStatusCode = "POSTED"; l.ReceivedQuantity = 1; })), SqliteConstraint.Check, "ck_dmd_return_line_posted_has_return_line");

        await f.SaveAsync(
            f.Line(r.Id, f.IssueLine1, l => { l.LineStatusCode = "RECEIVED"; l.ReceivedQuantity = 1; l.ReceivedSerialNumber = "X"; }),
            f.Line(r.Id, f.IssueLine2, l => { l.LineStatusCode = "POSTED"; l.ReceivedQuantity = 1; l.ReturnDocumentLineId = f.ReturnLine2; }),
            f.Line(r.Id, f.IssueLine3, l => l.LineStatusCode = "CANCELLED"));
    }

    // ---------- unique indexes ----------

    [Fact]
    public async Task One_issue_line_appears_once_per_request()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var r = f.Request();
        await f.SaveAsync(r, f.Line(r.Id, f.IssueLine1, l => l.LineStatusCode = "CANCELLED"));
        Violates(await f.FailsAsync(f.Line(r.Id, f.IssueLine1, l => l.LineStatusCode = "CANCELLED")), SqliteConstraint.Unique, "dmd_return_line.request_id, dmd_return_line.issue_line_id");
    }

    [Fact]
    public async Task Only_one_open_line_may_claim_an_issue_line_and_closed_lines_release_it()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var r1 = f.Request();
        var r2 = f.Request();
        var first = f.Line(r1.Id, f.IssueLine1);
        await f.SaveAsync(r1, r2, first);

        // a second EXPECTED line, and a second RECEIVED line, for the same issue line are refused
        Violates(await f.FailsAsync(f.Line(r2.Id, f.IssueLine1)), SqliteConstraint.Unique, "dmd_return_line.issue_line_id");
        Violates(await f.FailsAsync(f.Line(r2.Id, f.IssueLine1, l => { l.LineStatusCode = "RECEIVED"; l.ReceivedQuantity = 1; })), SqliteConstraint.Unique, "dmd_return_line.issue_line_id");

        // POSTED and CANCELLED lines do not hold the slot: any number of them, and then one open line
        await using (var context = f.W.Host.NewContext())
        {
            await context.Database.ExecuteSqlAsync($"UPDATE dmd_return_line SET line_status_code = 'CANCELLED' WHERE id = {first.Id}", Ct);
        }

        await f.SaveAsync(f.Line(r2.Id, f.IssueLine1)); // open again, now allowed
        var r3 = f.Request();
        await f.SaveAsync(r3, f.Line(r3.Id, f.IssueLine1, l => l.LineStatusCode = "CANCELLED")); // another closed one is allowed
        var r4 = f.Request();
        await f.SaveAsync(r4);
        Violates(await f.FailsAsync(f.Line(r4.Id, f.IssueLine1)), SqliteConstraint.Unique, "dmd_return_line.issue_line_id");
    }

    [Fact]
    public async Task Many_lines_may_have_no_return_document_line_but_a_document_line_belongs_to_at_most_one()
    {
        using var h = await Wrap(await CreateAsync());
        var f = h.F;
        var r = f.Request();
        await f.SaveAsync(
            r,
            f.Line(r.Id, f.IssueLine1),
            f.Line(r.Id, f.IssueLine2),
            f.Line(r.Id, f.IssueLine3)); // three NULL return_document_line_id values: allowed

        var r2 = f.Request();
        await f.SaveAsync(r2, f.Line(r2.Id, f.IssueLine1, l => { l.LineStatusCode = "CANCELLED"; l.ReturnDocumentLineId = f.ReturnLine1; }));
        var r3 = f.Request();
        await f.SaveAsync(r3);
        Violates(await f.FailsAsync(f.Line(r3.Id, f.IssueLine2, l => { l.LineStatusCode = "CANCELLED"; l.ReturnDocumentLineId = f.ReturnLine1; })),
            SqliteConstraint.Unique, "dmd_return_line.return_document_line_id");
        await f.SaveAsync(f.Line(r3.Id, f.IssueLine2, l => { l.LineStatusCode = "CANCELLED"; l.ReturnDocumentLineId = f.ReturnLine2; }));
    }

    // ---------- migration ----------

    [Fact]
    public async Task The_migration_rolls_back_to_the_previous_schema_and_forward_again_without_touching_other_tables()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        long Count(IEnumerable<Dictionary<string, object?>> rows) => (long)rows.Single()["n"]!;
        const string tables = "SELECT count(*) AS n FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' AND name NOT LIKE '\\_\\_%' ESCAPE '\\'";
        Assert.Equal(132L, Count(await db.QueryAsync(tables, Ct)));

        await using (var context = db.NewContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("20261216104246_DutyIssueReturn", Ct);
        }

        Assert.Equal(88L, Count(await db.QueryAsync(tables, Ct)));
        Assert.Empty(await db.QueryAsync("SELECT name FROM sqlite_master WHERE name LIKE 'dmd_return_%'", Ct));
        Assert.Equal(5L, Count(await db.QueryAsync("SELECT count(*) AS n FROM sqlite_master WHERE type = 'table' AND name LIKE 'dmd_duty_%'", Ct)));

        await using (var context = db.NewContext())
        {
            await context.Database.MigrateAsync(Ct);
        }

        Assert.Equal(132L, Count(await db.QueryAsync(tables, Ct)));
        Assert.Equal(2L, Count(await db.QueryAsync("SELECT count(*) AS n FROM sqlite_master WHERE type = 'table' AND name LIKE 'dmd_return_%'", Ct)));
        Assert.Equal(7L, Count(await db.QueryAsync("SELECT count(*) AS n FROM sqlite_master WHERE type = 'index' AND name LIKE '%dmd_return_%' AND name NOT LIKE 'sqlite_autoindex%'", Ct)));
    }
}
