using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NickSpaghetti.Web.Services.Orchestrations;
using NickSpaghetti.Web.Slices;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Endpoints;

internal static class HomeEndpoints
{
    private const string PublicEdgeCacheControl = "public, max-age=0, s-maxage=300";

    private static bool IsHtmxRequest(HttpRequest request) =>
        request.Headers.TryGetValue(HttpHeaderNames.HxRequest, out Microsoft.Extensions.Primitives.StringValues val)
        && string.Equals(val.ToString(), "true", StringComparison.OrdinalIgnoreCase);

    private static void ApplyPublicCacheHeaders(HttpResponse response, bool isHtmxFragment = false)
    {
        if (isHtmxFragment)
        {
            response.Headers.CacheControl = "private, no-store";
            response.Headers.Append(HttpHeaderNames.Vary, HttpHeaderNames.HxRequest);
            return;
        }

        response.Headers.CacheControl = PublicEdgeCacheControl;
    }

    public static void MapHomeEndpoints(this WebApplication app)
    {
        app.MapGet("/", async (HttpResponse response, ISiteOrchestrationService siteService, CancellationToken ct) =>
        {
            HomeViewModel model = await siteService.GetHomeViewModelAsync(ct).ConfigureAwait(false);
            ApplyPublicCacheHeaders(response);
            return Results.RazorSlice<Home, HomeViewModel>(model);
        }).ExcludeFromDescription();

        app.MapGet("/projects", async (HttpRequest request, HttpResponse response, string? category, int? page, IProjectService projectService, CancellationToken ct) =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            PagedProjectListResult result = await projectService.GetPublishedPagedAsync(normalizedCategory, Math.Max(1, page ?? 1), pageSize: 9, ct).ConfigureAwait(false);

            if (result.Value is PagedProjects paged)
            {
                bool isHtmx = IsHtmxRequest(request);
                ApplyPublicCacheHeaders(response, isHtmxFragment: isHtmx);
                if (!isHtmx)
                {
                    response.Headers.Append(HttpHeaderNames.Vary, HttpHeaderNames.HxRequest);
                }

                return RenderProjects(request, normalizedCategory, paged);
            }

            return result switch
            {
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load projects.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/projects/{slug}", async (HttpResponse response, string slug, ISiteOrchestrationService siteService, CancellationToken ct) =>
        {
            ProjectDetailResult result = await siteService.GetPublishedProjectDetailAsync(slug, ct).ConfigureAwait(false);

            if (result.Value is ProjectDetailViewModel model)
            {
                ApplyPublicCacheHeaders(response);
                return Results.RazorSlice<ProjectDetail, ProjectDetailViewModel>(model);
            }

            return result switch
            {
                ProjectValidationException ex when ex.IsNotFound => Results.RazorSlice<NotFound, string>($"No project found at '/projects/{slug}'.", statusCode: StatusCodes.Status404NotFound),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/devlogs", async (HttpRequest request, HttpResponse response, string? category, string? q, string? tag, int? page, IPostService postService, CancellationToken ct) =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            string? normalizedTag = string.IsNullOrWhiteSpace(tag) ? null : TagService.ToSlug(tag);
            PagedPostListResult result = await postService.GetPublishedPagedAsync(normalizedCategory, q, Math.Max(1, page ?? 1), pageSize: 9, normalizedTag, ct).ConfigureAwait(false);

            if (result.Value is PagedPosts paged)
            {
                bool isHtmx = IsHtmxRequest(request);
                ApplyPublicCacheHeaders(response, isHtmxFragment: isHtmx);
                if (!isHtmx)
                {
                    response.Headers.Append(HttpHeaderNames.Vary, HttpHeaderNames.HxRequest);
                }

                return RenderDevlogs(request, normalizedCategory, q, normalizedTag, paged);
            }

            return result switch
            {
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load posts.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/posts/{slug}", async (HttpResponse response, string slug, ISiteOrchestrationService siteService, CancellationToken ct) =>
        {
            PostDetailResult result = await siteService.GetPublishedPostDetailAsync(slug, ct).ConfigureAwait(false);

            if (result.Value is PostDetailViewModel model)
            {
                ApplyPublicCacheHeaders(response);
                return Results.RazorSlice<PostDetail, PostDetailViewModel>(model);
            }

            return result switch
            {
                PostValidationException ex when ex.IsNotFound => Results.RazorSlice<NotFound, string>($"No post found at '/posts/{slug}'.", statusCode: StatusCodes.Status404NotFound),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/rss.xml", async (HttpRequest request, HttpResponse response, IPostService postService, CancellationToken ct) =>
        {
            PagedPostListResult result = await postService.GetPublishedPagedAsync(null, null, page: 1, pageSize: 25, cancellationToken: ct).ConfigureAwait(false);
            if (result.Value is PagedPosts paged)
            {
                string origin = $"{request.Scheme}://{request.Host}";
                ApplyPublicCacheHeaders(response);
                return Results.Text(RssService.BuildFeed(origin, paged.Items), "application/rss+xml; charset=utf-8");
            }

            return result switch
            {
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                _ => Results.Problem("Failed to load feed.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).ExcludeFromDescription();

        app.MapGet("/sitemap.xml", async (HttpRequest request, HttpResponse response, ISiteOrchestrationService siteService, CancellationToken ct) =>
        {
            string origin = $"{request.Scheme}://{request.Host}";
            SitemapXmlResult result = await siteService.BuildSitemapXmlAsync(origin, ct).ConfigureAwait(false);
            if (result.Value is string xml)
            {
                ApplyPublicCacheHeaders(response);
                return Results.Text(xml, "application/xml; charset=utf-8");
            }

            return Results.Problem("Failed to build sitemap.", statusCode: StatusCodes.Status500InternalServerError);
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

        app.MapFallback((HttpRequest request) =>
        {
            string path = request.Path.Value ?? "/";
            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/openapi/", StringComparison.OrdinalIgnoreCase))
            {
                return Results.NotFound();
            }

            return Results.RazorSlice<NotFound, string>($"No page found at '{path}'.", statusCode: StatusCodes.Status404NotFound);
        }).ExcludeFromDescription();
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
