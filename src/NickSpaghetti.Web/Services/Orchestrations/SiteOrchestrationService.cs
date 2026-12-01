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
    public async ValueTask<HomeViewModel> GetHomeViewModelAsync(CancellationToken cancellationToken = default)
    {
        PagedProjectListResult projectResult = await projectService.GetPublishedPagedAsync(null, page: 1, pageSize: 3, cancellationToken).ConfigureAwait(false);
        PagedPostListResult postResult = await postService.GetPublishedPagedAsync(null, null, page: 1, pageSize: 6, cancellationToken: cancellationToken).ConfigureAwait(false);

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
            new PostGridViewModel(posts, null, null, Page: 1, HasMore: false, ShowEmptySlots: true));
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
        PagedPostListResult postsResult = await postService.GetPublishedPagedAsync(null, null, page: 1, pageSize: 50, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (postsResult.Value is not PagedPosts pagedPosts)
        {
            return postsResult.Value is PostDependencyException postDep
                ? postDep
                : new PostDependencyException(new InvalidOperationException("Failed to load posts for sitemap."));
        }

        PagedProjectListResult projectsResult = await projectService.GetPublishedPagedAsync(null, page: 1, pageSize: 50, cancellationToken).ConfigureAwait(false);
        if (projectsResult.Value is not PagedProjects pagedProjects)
        {
            return projectsResult.Value is ProjectDependencyException projDep
                ? projDep
                : new ProjectDependencyException(new InvalidOperationException("Failed to load projects for sitemap."));
        }

        return SitemapService.BuildSitemap(origin, pagedPosts.Items, pagedProjects.Items);
    }
}
