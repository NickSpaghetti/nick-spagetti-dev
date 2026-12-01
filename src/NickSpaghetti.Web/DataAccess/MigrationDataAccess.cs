using System.Data.Common;
using Dapper;

namespace NickSpaghetti.Web.DataAccess;

public interface IMigrationDataAccess
{
    ValueTask<int> ExecuteRawSqlAsync(string sql, CancellationToken cancellationToken = default);
    ValueTask<long> SelectTableExistsAsync(string tableName, CancellationToken cancellationToken = default);
}

public sealed class MigrationDataAccess(IDbConnectionFactory connectionFactory) : IMigrationDataAccess
{
    public async ValueTask<int> ExecuteRawSqlAsync(string sql, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<long> SelectTableExistsAsync(string tableName, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = @TableName";
        return await connection.ExecuteScalarAsync<long>(sql, new { TableName = tableName }).ConfigureAwait(false);
    }
}
