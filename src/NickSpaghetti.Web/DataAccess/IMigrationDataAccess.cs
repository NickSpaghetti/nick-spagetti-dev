namespace NickSpaghetti.Web.DataAccess;

public interface IMigrationDataAccess
{
    ValueTask<long> SelectTableExistsAsync(string tableName, CancellationToken cancellationToken = default);
    ValueTask ExecuteRawSqlAsync(string sql, CancellationToken cancellationToken = default);
}
