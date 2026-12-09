using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Inventory.UnitTests.Infrastructure;

public sealed class EfUnitOfWorkTranslationTests
{
    [Theory]
    [InlineData(2067, "UNIQUE constraint failed: idn_user.username", "db.duplicate")]
    [InlineData(1555, "UNIQUE constraint failed: org_level_rule.parent_level_type_id", "db.duplicate")]
    [InlineData(787, "FOREIGN KEY constraint failed", "db.reference")]
    [InlineData(275, "CHECK constraint failed: ck_inv_holding_quantity", "db.check")]
    [InlineData(1811, "FOREIGN KEY constraint failed", "db.in_use")]
    [InlineData(1811, SchemaSql.Messages.PostingSingleOpen, "db.rule")]
    public void Constraint_errors_become_business_rule_errors_without_schema_details(int extendedCode, string sqliteMessage, string expectedCode)
    {
        var error = EfUnitOfWork.Translate(new SqliteException(sqliteMessage, 19, extendedCode));

        Assert.NotNull(error);
        Assert.Equal(expectedCode, error.Code);
        Assert.DoesNotContain("_", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Non_constraint_errors_are_not_translated()
    {
        Assert.Null(EfUnitOfWork.Translate(new SqliteException("database is locked", 5, 5)));
    }
}
