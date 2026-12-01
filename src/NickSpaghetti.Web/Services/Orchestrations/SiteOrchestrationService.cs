using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Services.Orchestrations;

public sealed class SiteOrchestrationService(
    IPostService postService,
    IProjectService projectService,
    ITagService tagService) : ISiteOrchestrationService
{
    private const int SitemapPageSize = 50;
    private const int MaxSitemapPages = 20;

    public async ValueTask<HomeViewModel> GetHomeViewModelAsync(CancellationToken cancellationToken = default)
    {
        Task<PagedProjectListResult> projectTask = projectService.GetPublishedPagedAsync(null, page: 1, pageSize: 3, cancellationToken).AsTask();
        Task<PagedPostListResult> postTask = postService.GetPublishedPagedAsync(null, null, page: 1, pageSize: 6, cancellationToken: cancellationToken).AsTask();
        await Task.WhenAll(projectTask, postTask).ConfigureAwait(false);

        PagedProjectListResult projectResult = await projectTask.ConfigureAwait(false);
        PagedPostListResult postResult = await postTask.ConfigureAwait(false);

        bool isDegraded = projectResult.Value is not PagedProjects || postResult.Value is not PagedPosts;

        IReadOnlyList<ProjectCardViewModel> projects = projectResult switch
        {
            PagedProjects paged => paged.Items.Select(ProjectCardViewModel.FromModel).ToList(),
            ProjectValidationException => [],
            ProjectDependencyException => [],
        };

        IReadOnlyList<PostSummaryViewModel> posts = postResult switch
        {
            PagedPosts paged => paged.Items.Select(PostSummaryViewModel.FromModel).ToList(),
            PostValidationException => [],
            PostDependencyException => [],
        };

        return new HomeViewModel(
            new ProjectGridViewModel(projects, null, Page: 1, HasMore: false, ShowEmptySlots: true),
            new PostGridViewModel(posts, null, null, Page: 1, HasMore: false, ShowEmptySlots: true),
            IsDegraded: isDegraded);
    }

    public async ValueTask<ProjectDetailResult> GetPublishedProjectDetailAsync(string slug, CancellationToken cancellationToken = default)
    {
        ProjectResult result = await projectService.GetBySlugAsync(slug, cancellationToken).ConfigureAwait(false);

        return result switch
        {
            Project project when project.IsPublished == 1 => new ProjectDetailViewModel(
                project.Slug,
                project.Name,
                project.Tagline,
                project.Category,
                project.RepoUrl,
                project.LiveUrl,
                project.CoverImageUrl,
                ProjectDto.ParseTechTags(project.TechTagsJson),
                MarkdownService.RenderToHtml(project.DescriptionMarkdown)),
            Project => new ProjectValidationException(new NotFoundProjectException(slug)),
            ProjectValidationException ex => ex,
            ProjectDependencyException ex => ex,
        };
    }

    public async ValueTask<PostDetailResult> GetPublishedPostDetailAsync(string slug, CancellationToken cancellationToken = default)
    {
        PostResult result = await postService.GetBySlugAsync(slug, cancellationToken).ConfigureAwait(false);

        if (result.Value is Post post && post.IsPublished == 1)
        {
            TagListResult tagsResult = await tagService.GetForPostAsync(post.Id, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<Tag> tags = tagsResult switch
            {
                IReadOnlyList<Tag> rows => rows,
                TagValidationException => [],
                TagDependencyException => [],
            };

            return new PostDetailViewModel(
                post.Slug,
                post.Title,
                post.Summary,
                post.Category,
                PostSummaryViewModel.FormatDate(post.PublishedAt ?? post.UpdatedAt),
                MarkdownService.EstimateReadMinutes(post.BodyMarkdown),
                tags,
                MarkdownService.RenderToHtml(post.BodyMarkdown),
                post.CoverImageUrl);
        }

        return result switch
        {
            Post => new PostValidationException(new NotFoundPostException(slug)),
            PostValidationException ex => ex,
            PostDependencyException ex => ex,
        };
    }

    public async ValueTask<SitemapXmlResult> BuildSitemapXmlAsync(string origin, CancellationToken cancellationToken = default)
    {
        List<Post> allPosts = [];
        for (int page = 1; page <= MaxSitemapPages; page++)
        {
            PagedPostListResult postsResult = await postService.GetPublishedPagedAsync(null, null, page, SitemapPageSize, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (postsResult.Value is not PagedPosts pagedPosts)
            {
                return postsResult.Value is PostDependencyException postDep
                    ? postDep
                    : new PostDependencyException(new InvalidOperationException("Failed to load posts for sitemap."));
            }

            allPosts.AddRange(pagedPosts.Items);
            if (!pagedPosts.HasMore)
            {
                break;
            }
        }

        List<Project> allProjects = [];
        for (int page = 1; page <= MaxSitemapPages; page++)
        {
            PagedProjectListResult projectsResult = await projectService.GetPublishedPagedAsync(null, page, SitemapPageSize, cancellationToken).ConfigureAwait(false);
            if (projectsResult.Value is not PagedProjects pagedProjects)
            {
                return projectsResult.Value is ProjectDependencyException projDep
                    ? projDep
                    : new ProjectDependencyException(new InvalidOperationException("Failed to load projects for sitemap."));
            }

            allProjects.AddRange(pagedProjects.Items);
            if (!pagedProjects.HasMore)
            {
                break;
            }
        }

        return SitemapService.BuildSitemap(origin, allPosts, allProjects);
    }
}
