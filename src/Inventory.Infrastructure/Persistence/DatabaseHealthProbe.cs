using System.Data.Common;
using Inventory.Application.Common.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Opens the same read-write connection the application uses (pragmas included) and runs a
/// trivial query. EF Core's <c>CanConnectAsync</c> is not used: for SQLite it reported false for
/// an existing, healthy database once the pragma interceptor was attached, and it does not
/// exercise the runtime read-write connection anyway.
/// </summary>
internal sealed class DatabaseHealthProbe(InventoryDbContext dbContext) : IDatabaseHealthProbe
{
    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var command = dbContext.Database.GetDbConnection().CreateCommand();
                await using (command.ConfigureAwait(false))
                {
                    command.CommandText = "SELECT 1;";
                    await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                }

                return true;
            }
            finally
            {
                await dbContext.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
        catch (DbException)
        {
            return false;
        }
    }
}
