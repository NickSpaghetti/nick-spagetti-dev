using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Services.Orchestrations;

public interface ISiteOrchestrationService
{
    ValueTask<HomeViewModel> GetHomeViewModelAsync(CancellationToken cancellationToken = default);
    ValueTask<ProjectDetailResult> GetPublishedProjectDetailAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<PostDetailResult> GetPublishedPostDetailAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<SitemapXmlResult> BuildSitemapXmlAsync(string origin, CancellationToken cancellationToken = default);
}
