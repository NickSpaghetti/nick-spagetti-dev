using System.Data.Common;
using Dapper;

namespace NickSpaghetti.Web.DataAccess;

public sealed class MigrationDataAccess(IDbConnectionFactory connectionFactory) : IMigrationDataAccess
{
    public async ValueTask<long> SelectTableExistsAsync(string tableName, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        const string sql = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @Name";
        return await connection.ExecuteScalarAsync<long>(sql, new { Name = tableName }).ConfigureAwait(false);
    }

    public async ValueTask ExecuteRawSqlAsync(string sql, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using DbCommand cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
