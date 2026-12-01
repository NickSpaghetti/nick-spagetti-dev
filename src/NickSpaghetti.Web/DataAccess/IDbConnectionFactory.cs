using System.Data.Common;

namespace NickSpaghetti.Web.DataAccess;

public interface IDbConnectionFactory
{
    ValueTask<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);
}
