using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.DataAccess;

public interface IProjectDataAccess
{
    ValueTask<IReadOnlyList<Project>> SelectAllAsync(CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Project>> SelectAllForExportAsync(CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Project>> SelectPublishedAsync(CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Project>> SelectPublishedByCategoryAsync(string category, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Project>> SelectPublishedPagedAsync(int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Project>> SelectPublishedByCategoryPagedAsync(string category, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<Project?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<Project?> SelectByIdAsync(string id, CancellationToken cancellationToken = default);
    ValueTask<int> InsertAsync(Project project, CancellationToken cancellationToken = default);
    ValueTask<int> UpdateAsync(Project project, CancellationToken cancellationToken = default);
    ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default);
}
