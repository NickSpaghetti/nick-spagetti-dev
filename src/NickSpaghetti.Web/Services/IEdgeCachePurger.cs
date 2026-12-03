namespace NickSpaghetti.Web.Services;

public interface IEdgeCachePurger
{
    ValueTask PurgePathsAsync(IReadOnlyCollection<string> relativePaths, CancellationToken cancellationToken = default);
    ValueTask PurgeHostAsync(CancellationToken cancellationToken = default);
}
