using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Services.Orchestrations;

public interface IAdminOrchestrationService
{
    ValueTask<AdminPostsTableViewModel> GetPostsTableAsync(string csrfToken, string? q, string? status, int? page, CancellationToken cancellationToken = default);
    ValueTask<AdminViewModel> GetDashboardAsync(string adminSubject, string csrfToken, string? q, string? status, int? page, AdminTab activeTab = AdminTab.Posts, CancellationToken cancellationToken = default);
    ValueTask<AdminEditPostResult> GetEditPostAsync(string id, string adminSubject, string csrfToken, CancellationToken cancellationToken = default);
    ValueTask<AdminPostMutationResult> CreatePostWithTagsAsync(CreatePostRequest request, string? tagsCsv, CancellationToken cancellationToken = default);
    ValueTask<AdminPostMutationResult> UpdatePostWithTagsAsync(string id, CreatePostRequest request, string? tagsCsv, CancellationToken cancellationToken = default);
    ValueTask<DeletePostResult> DeletePostConfirmedAsync(string id, string confirmTitle, CancellationToken cancellationToken = default);
    ValueTask<AdminEditProjectResult> GetEditProjectAsync(string id, string csrfToken, CancellationToken cancellationToken = default);
}
