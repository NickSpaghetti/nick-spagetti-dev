using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Services.Orchestrations;

public sealed class AdminOrchestrationService(
    IPostService postService,
    IProjectService projectService,
    ITagService tagService) : IAdminOrchestrationService
{
    private const int AdminPageSize = 10;

    public async ValueTask<AdminPostsTableViewModel> GetPostsTableAsync(
        string csrfToken,
        string? q,
        string? status,
        int? page,
        CancellationToken cancellationToken = default)
    {
        int currentPage = Math.Max(1, page ?? 1);
        PostStatusFilter activeStatus = EnumExtensions.TryParsePostStatusFilter(status, out PostStatusFilter parsedStatus)
            ? parsedStatus
            : PostStatusFilter.All;

        (long allCount, long draftCount, long publishedCount) = await postService.GetAdminStatusCountsAsync(q, cancellationToken).ConfigureAwait(false);
        long selectedTotal = activeStatus switch
        {
            PostStatusFilter.Draft => draftCount,
            PostStatusFilter.Published => publishedCount,
            _ => allCount,
        };

        PagedPostListResult postResult = await postService.GetAdminPagedAsync(q, activeStatus.ToQueryValue(), currentPage, AdminPageSize, selectedTotal, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<Post> items = postResult switch
        {
            PagedPosts p => p.Items,
            PostValidationException => [],
            PostDependencyException => [],
        };

        int totalPages = Math.Max(1, (int)Math.Ceiling(selectedTotal / (double)AdminPageSize));
        return new AdminPostsTableViewModel(
            csrfToken,
            q,
            activeStatus,
            items,
            currentPage,
            totalPages,
            selectedTotal,
            allCount,
            draftCount,
            publishedCount);
    }

    public async ValueTask<AdminViewModel> GetDashboardAsync(
        string adminSubject,
        string csrfToken,
        string? q,
        string? status,
        int? page,
        AdminTab activeTab = AdminTab.Posts,
        CancellationToken cancellationToken = default)
    {
        Task<AdminPostsTableViewModel> tableTask = GetPostsTableAsync(csrfToken, q, status, page, cancellationToken).AsTask();
        Task<ProjectListResult> projectTask = projectService.GetAllAsync(cancellationToken).AsTask();
        Task<TagListResult> tagTask = tagService.GetAllAsync(cancellationToken).AsTask();

        await Task.WhenAll(tableTask, projectTask, tagTask).ConfigureAwait(false);

        AdminPostsTableViewModel tableModel = await tableTask.ConfigureAwait(false);
        ProjectListResult projectResult = await projectTask.ConfigureAwait(false);
        IReadOnlyList<Project> projects = projectResult switch
        {
            IReadOnlyList<Project> rows => rows,
            ProjectValidationException => [],
            ProjectDependencyException => [],
        };

        TagListResult tagResult = await tagTask.ConfigureAwait(false);
        IReadOnlyList<Tag> tags = tagResult switch
        {
            IReadOnlyList<Tag> rows => rows,
            TagValidationException => [],
            TagDependencyException => [],
        };

        return new AdminViewModel(adminSubject, csrfToken, tableModel, projects, tags, activeTab);
    }

    public async ValueTask<AdminEditPostResult> GetEditPostAsync(
        string id,
        string adminSubject,
        string csrfToken,
        CancellationToken cancellationToken = default)
    {
        PostResult result = await postService.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (result.Value is not Post post)
        {
            return result switch
            {
                PostValidationException ex => ex,
                PostDependencyException ex => ex,
                _ => new PostDependencyException(new InvalidOperationException("Unexpected post result.")),
            };
        }

        TagListResult tagsResult = await tagService.GetForPostAsync(post.Id, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<Tag> postTags = tagsResult.Value is IReadOnlyList<Tag> t ? t : [];

        TagListResult allTagsResult = await tagService.GetAllAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<Tag> allTags = allTagsResult.Value is IReadOnlyList<Tag> all ? all : [];

        string tagsCsv = string.Join(", ", postTags.Select(static tag => tag.Name));
        string initialPreview = MarkdownService.RenderToHtml(post.BodyMarkdown);
        return new AdminEditPostViewModel(adminSubject, csrfToken, post, tagsCsv, allTags, initialPreview);
    }

    public async ValueTask<AdminPostMutationResult> CreatePostWithTagsAsync(
        CreatePostRequest request,
        string? tagsCsv,
        CancellationToken cancellationToken = default)
    {
        if (TagService.ValidateTagsCsv(tagsCsv) is { } tagError)
        {
            return new TagValidationException(tagError);
        }

        PostResult result = await postService.CreateAsync(request, cancellationToken).ConfigureAwait(false);
        if (result.Value is not Post created)
        {
            return result switch
            {
                PostValidationException ex => ex,
                PostDependencyException ex => ex,
                _ => new PostDependencyException(new InvalidOperationException("Unexpected post result.")),
            };
        }

        TagListResult syncResult = await tagService.SyncPostTagsAsync(created.Id, tagsCsv, cancellationToken).ConfigureAwait(false);
        return syncResult switch
        {
            IReadOnlyList<Tag> => created,
            TagValidationException ex => ex,
            TagDependencyException ex => ex,
        };
    }

    public async ValueTask<AdminPostMutationResult> UpdatePostWithTagsAsync(
        string id,
        CreatePostRequest request,
        string? tagsCsv,
        CancellationToken cancellationToken = default)
    {
        if (TagService.ValidateTagsCsv(tagsCsv) is { } tagError)
        {
            return new TagValidationException(tagError);
        }

        PostResult result = await postService.UpdateAsync(id, request, cancellationToken).ConfigureAwait(false);
        if (result.Value is not Post updated)
        {
            return result switch
            {
                PostValidationException ex => ex,
                PostDependencyException ex => ex,
                _ => new PostDependencyException(new InvalidOperationException("Unexpected post result.")),
            };
        }

        TagListResult syncResult = await tagService.SyncPostTagsAsync(updated.Id, tagsCsv, cancellationToken).ConfigureAwait(false);
        return syncResult switch
        {
            IReadOnlyList<Tag> => updated,
            TagValidationException ex => ex,
            TagDependencyException ex => ex,
        };
    }

    public async ValueTask<DeletePostResult> DeletePostConfirmedAsync(
        string id,
        string confirmTitle,
        CancellationToken cancellationToken = default)
    {
        PostResult existingResult = await postService.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (existingResult.Value is not Post existingPost)
        {
            return existingResult switch
            {
                PostValidationException ex => ex,
                PostDependencyException ex => ex,
                _ => new PostDependencyException(new InvalidOperationException("Unexpected post result.")),
            };
        }

        if (!string.Equals(confirmTitle, existingPost.Title, StringComparison.Ordinal))
        {
            InvalidPostException mismatch = new();
            mismatch.UpsertError("confirmTitle", "Confirmation title did not match the post title.");
            return new PostValidationException(mismatch);
        }

        return await postService.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<AdminEditProjectResult> GetEditProjectAsync(
        string id,
        string csrfToken,
        CancellationToken cancellationToken = default)
    {
        ProjectResult result = await projectService.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (result.Value is not Project project)
        {
            return result switch
            {
                ProjectValidationException ex => ex,
                ProjectDependencyException ex => ex,
                _ => new ProjectDependencyException(new InvalidOperationException("Unexpected project result.")),
            };
        }

        string techTagsCsv = string.Join(", ", ProjectDto.ParseTechTags(project.TechTagsJson));
        string initialPreview = MarkdownService.RenderToHtml(project.DescriptionMarkdown);
        return new AdminEditProjectViewModel(csrfToken, project, techTagsCsv, initialPreview);
    }
}
