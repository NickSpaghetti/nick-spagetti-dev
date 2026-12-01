using System.Text.Json.Serialization;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NickSpaghetti.Web.Slices;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Endpoints;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IReadOnlyList<PostDto>))]
[JsonSerializable(typeof(IReadOnlyList<ProjectDto>))]
[JsonSerializable(typeof(PostDto))]
[JsonSerializable(typeof(ProjectDto))]
[JsonSerializable(typeof(CreatePostRequest))]
[JsonSerializable(typeof(CreateProjectRequest))]
[JsonSerializable(typeof(DeletedResult))]
[JsonSerializable(typeof(UploadedMedia))]
internal sealed partial class AppJsonContext : JsonSerializerContext;

internal static class HomeEndpoints
{
    private const string PublicEdgeCacheControl = "public, max-age=0, s-maxage=300";

    private static bool IsHtmxRequest(HttpRequest request) =>
        request.Headers.TryGetValue("HX-Request", out Microsoft.Extensions.Primitives.StringValues val)
        && string.Equals(val.ToString(), "true", StringComparison.OrdinalIgnoreCase);

    private static void ApplyPublicCacheHeaders(HttpResponse response, bool isHtmxFragment = false)
    {
        if (isHtmxFragment)
        {
            // Never let HTMX partial fragments enter Cloudflare's shared edge cache
            response.Headers.CacheControl = "private, no-store";
            response.Headers.Append("Vary", "HX-Request");
            return;
        }

        response.Headers.CacheControl = PublicEdgeCacheControl;
    }

    public static void MapHomeEndpoints(this WebApplication app)
    {
        app.MapGet("/", async (HttpResponse response, IProjectService projectService, IPostService postService, CancellationToken ct) =>
        {
            PagedProjectListResult projectResult = await projectService.GetPublishedPagedAsync(null, page: 1, pageSize: 3, ct).ConfigureAwait(false);
            PagedPostListResult postResult = await postService.GetPublishedPagedAsync(null, null, page: 1, pageSize: 6, cancellationToken: ct).ConfigureAwait(false);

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

            ApplyPublicCacheHeaders(response);
            return Results.RazorSlice<Home, HomeViewModel>(new HomeViewModel(
                new ProjectGridViewModel(projects, null, Page: 1, HasMore: false, ShowEmptySlots: true),
                new PostGridViewModel(posts, null, null, Page: 1, HasMore: false, ShowEmptySlots: true)));
        }).ExcludeFromDescription();

        app.MapGet("/projects", async (HttpRequest request, HttpResponse response, string? category, int? page, IProjectService projectService, CancellationToken ct) =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            int currentPage = Math.Max(1, page ?? 1);
            PagedProjectListResult result = await projectService.GetPublishedPagedAsync(normalizedCategory, currentPage, pageSize: 9, ct).ConfigureAwait(false);

            if (result.Value is PagedProjects paged)
            {
                bool isHtmx = IsHtmxRequest(request);
                ApplyPublicCacheHeaders(response, isHtmxFragment: isHtmx);
                if (!isHtmx)
                {
                    response.Headers.Append("Vary", "HX-Request");
                }

                return RenderProjects(request, normalizedCategory, paged);
            }

            return result switch
            {
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load projects.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/projects/{slug}", async (HttpResponse response, string slug, IProjectService projectService, CancellationToken ct) =>
        {
            ProjectResult result = await projectService.GetBySlugAsync(slug, ct).ConfigureAwait(false);

            if (result.Value is Project project && project.IsPublished == 1)
            {
                ApplyPublicCacheHeaders(response);
                return Results.RazorSlice<ProjectDetail, ProjectDetailViewModel>(
                    new ProjectDetailViewModel(
                        project.Slug,
                        project.Name,
                        project.Tagline,
                        project.Category,
                        project.RepoUrl,
                        project.LiveUrl,
                        project.CoverImageUrl,
                        ProjectDto.ParseTechTags(project.TechTagsJson),
                        MarkdownService.RenderToHtml(project.DescriptionMarkdown)));
            }

            return result switch
            {
                Project => Results.RazorSlice<NotFound, string>("That project is not published.", statusCode: StatusCodes.Status404NotFound),
                ProjectValidationException ex when ex.IsNotFound => Results.RazorSlice<NotFound, string>($"No project found at '/projects/{slug}'.", statusCode: StatusCodes.Status404NotFound),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to load project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/devlogs", async (HttpRequest request, HttpResponse response, string? category, string? q, string? tag, int? page, IPostService postService, CancellationToken ct) =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            string? normalizedTag = string.IsNullOrWhiteSpace(tag) ? null : TagService.ToSlug(tag);
            int currentPage = Math.Max(1, page ?? 1);
            PagedPostListResult result = await postService.GetPublishedPagedAsync(normalizedCategory, q, currentPage, pageSize: 9, normalizedTag, ct).ConfigureAwait(false);

            if (result.Value is PagedPosts paged)
            {
                bool isHtmx = IsHtmxRequest(request);
                ApplyPublicCacheHeaders(response, isHtmxFragment: isHtmx);
                if (!isHtmx)
                {
                    response.Headers.Append("Vary", "HX-Request");
                }

                return RenderDevlogs(request, normalizedCategory, q, normalizedTag, paged);
            }

            return result switch
            {
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load posts.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/posts/{slug}", async (HttpResponse response, string slug, IPostService postService, ITagService tagService, CancellationToken ct) =>
        {
            PostResult result = await postService.GetBySlugAsync(slug, ct).ConfigureAwait(false);

            if (result.Value is Post post && post.IsPublished == 1)
            {
                TagListResult tagsResult = await tagService.GetForPostAsync(post.Id, ct).ConfigureAwait(false);
                IReadOnlyList<Tag> tags = tagsResult switch
                {
                    IReadOnlyList<Tag> rows => rows,
                    TagValidationException => [],
                    TagDependencyException => [],
                };

                ApplyPublicCacheHeaders(response);
                return Results.RazorSlice<PostDetail, PostDetailViewModel>(
                    new PostDetailViewModel(
                        post.Slug,
                        post.Title,
                        post.Summary,
                        post.Category,
                        PostSummaryViewModel.FormatDate(post.PublishedAt ?? post.UpdatedAt),
                        MarkdownService.EstimateReadMinutes(post.BodyMarkdown),
                        tags,
                        MarkdownService.RenderToHtml(post.BodyMarkdown),
                        post.CoverImageUrl));
            }

            return result switch
            {
                Post => Results.RazorSlice<NotFound, string>("That post is not published.", statusCode: StatusCodes.Status404NotFound),
                PostValidationException ex when ex.IsNotFound => Results.RazorSlice<NotFound, string>($"No post found at '/posts/{slug}'.", statusCode: StatusCodes.Status404NotFound),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to load post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/rss.xml", async (HttpRequest request, HttpResponse response, IPostService postService, CancellationToken ct) =>
        {
            PagedPostListResult result = await postService.GetPublishedPagedAsync(null, null, page: 1, pageSize: 25, cancellationToken: ct).ConfigureAwait(false);
            string origin = $"{request.Scheme}://{request.Host}";

            if (result.Value is PagedPosts paged)
            {
                ApplyPublicCacheHeaders(response);
                return Results.Text(RssService.BuildFeed(origin, paged.Items), "application/rss+xml; charset=utf-8");
            }

            return result switch
            {
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load feed.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/sitemap.xml", async (HttpRequest request, HttpResponse response, IPostService postService, IProjectService projectService, CancellationToken ct) =>
        {
            PagedPostListResult postsResult = await postService.GetPublishedPagedAsync(null, null, page: 1, pageSize: 50, cancellationToken: ct).ConfigureAwait(false);
            PagedProjectListResult projectsResult = await projectService.GetPublishedPagedAsync(null, page: 1, pageSize: 50, ct).ConfigureAwait(false);

            if (postsResult.Value is not PagedPosts p || projectsResult.Value is not PagedProjects pr)
            {
                return Results.Problem("Failed to build sitemap.", statusCode: StatusCodes.Status500InternalServerError);
            }

            string origin = $"{request.Scheme}://{request.Host}";
            ApplyPublicCacheHeaders(response);
            return Results.Text(SitemapService.BuildSitemap(origin, p.Items, pr.Items), "application/xml; charset=utf-8");
        }).ExcludeFromDescription();

        app.MapGet("/robots.txt", (HttpResponse response) =>
        {
            ApplyPublicCacheHeaders(response);
            return Results.Text("User-agent: *\nAllow: /\n", "text/plain");
        }).ExcludeFromDescription();

        app.MapGet("/about", (HttpResponse response) =>
        {
            ApplyPublicCacheHeaders(response);
            return Results.RazorSlice<About>();
        }).ExcludeFromDescription();

        app.MapGet("/api/posts", async (HttpResponse response, string? category, string? q, int? page, int? pageSize, IPostService postService, CancellationToken ct) =>
        {
            PagedPostListResult result = await postService.GetPublishedPagedAsync(category, q, page ?? 1, pageSize ?? 20, cancellationToken: ct).ConfigureAwait(false);
            if (result.Value is PagedPosts paged)
            {
                ApplyPublicCacheHeaders(response);
                return Results.Json<IReadOnlyList<PostDto>>(
                    paged.Items.Select(PostDto.FromModel).ToList(),
                    AppJsonContext.Default.IReadOnlyListPostDto);
            }

            return result switch
            {
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load posts.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces<IReadOnlyList<PostDto>>(StatusCodes.Status200OK);

        app.MapGet("/api/projects", async (HttpResponse response, string? category, int? page, int? pageSize, IProjectService projectService, CancellationToken ct) =>
        {
            PagedProjectListResult result = await projectService.GetPublishedPagedAsync(category, page ?? 1, pageSize ?? 20, ct).ConfigureAwait(false);
            if (result.Value is PagedProjects paged)
            {
                ApplyPublicCacheHeaders(response);
                return Results.Json<IReadOnlyList<ProjectDto>>(
                    paged.Items.Select(ProjectDto.FromModel).ToList(),
                    AppJsonContext.Default.IReadOnlyListProjectDto);
            }

            return result switch
            {
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load projects.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces<IReadOnlyList<ProjectDto>>(StatusCodes.Status200OK);
    }

    private static IResult RenderProjects(HttpRequest request, string? category, PagedProjects paged)
    {
        IReadOnlyList<ProjectCardViewModel> cards = paged.Items.Select(ProjectCardViewModel.FromModel).ToList();
        ProjectGridViewModel grid = new(cards, category, paged.Page, paged.HasMore, ShowEmptySlots: true);
        return IsHtmxRequest(request)
            ? Results.RazorSlice<_ProjectGrid, ProjectGridViewModel>(grid)
            : Results.RazorSlice<Projects, ProjectsViewModel>(new ProjectsViewModel(category, grid));
    }

    private static IResult RenderDevlogs(HttpRequest request, string? category, string? query, string? tag, PagedPosts paged)
    {
        IReadOnlyList<PostSummaryViewModel> summaries = paged.Items.Select(PostSummaryViewModel.FromModel).ToList();
        PostGridViewModel grid = new(summaries, category, query, paged.Page, paged.HasMore, ShowEmptySlots: true, ActiveTag: tag);
        return IsHtmxRequest(request)
            ? Results.RazorSlice<_PostList, PostGridViewModel>(grid)
            : Results.RazorSlice<Devlogs, DevlogsViewModel>(new DevlogsViewModel(category, query, grid, tag));
    }
}
