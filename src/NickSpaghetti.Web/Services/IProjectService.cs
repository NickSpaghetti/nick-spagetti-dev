using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IProjectService
{
    ValueTask<PagedProjectListResult> GetPublishedPagedAsync(string? category, int page = 1, int pageSize = 9, CancellationToken cancellationToken = default);
    ValueTask<ProjectListResult> GetAllAsync(CancellationToken cancellationToken = default);
    ValueTask<ProjectListResult> GetPublishedAsync(string? category, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> GetBySlugAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> UpdateAsync(string id, CreateProjectRequest request, CancellationToken cancellationToken = default);
    ValueTask<DeleteProjectResult> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
