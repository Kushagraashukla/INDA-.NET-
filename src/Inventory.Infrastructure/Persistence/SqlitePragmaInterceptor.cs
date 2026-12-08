using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Applies the mandatory SQLite pragmas every time a connection is opened (ADR-04):
/// foreign keys enforced, write-ahead logging, full synchronous durability and a busy
/// timeout so a briefly locked database waits instead of failing.
/// </summary>
/// <remarks>
/// EF Core itself opens short-lived <b>read-only</b> connections (for example to check whether
/// the database exists). Setting <c>journal_mode</c> writes to the file and fails on such a
/// connection, so it is skipped there. WAL is a persistent property of the database file, so
/// read-write connections keep it in force.
/// </remarks>
internal sealed class SqlitePragmaInterceptor : DbConnectionInterceptor
{
    internal const string ConnectionPragmas =
        "PRAGMA foreign_keys = ON; " +
        "PRAGMA synchronous = FULL; " +
        "PRAGMA busy_timeout = 5000;";

    internal const string JournalModePragma = "PRAGMA journal_mode = WAL;";

    internal const string PragmaCommandText = ConnectionPragmas + " " + JournalModePragma;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);

        using var command = connection.CreateCommand();
        command.CommandText = CommandTextFor(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var command = connection.CreateCommand();
        await using (command.ConfigureAwait(false))
        {
            command.CommandText = CommandTextFor(connection);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static string CommandTextFor(DbConnection connection) =>
        IsReadOnly(connection) ? ConnectionPragmas : PragmaCommandText;

    private static bool IsReadOnly(DbConnection connection) =>
        new SqliteConnectionStringBuilder(connection.ConnectionString).Mode == SqliteOpenMode.ReadOnly;
}
