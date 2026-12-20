using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NickSpaghetti.Web.Services.Orchestrations;
using NickSpaghetti.Web.Slices;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Endpoints;

internal static partial class AdminEndpoints
{
    private const string AdminUiHintCookieName = "ns_admin_ui";
    private const string AdminUiHintSecureCookieName = "__Host-ns_admin_ui";
    private const int MaxClientErrorReportBytes = 2048;
    private static readonly TimeSpan AdminUiHintCookieMaxAge = TimeSpan.FromHours(24);

    public static void MapAdminEndpoints(this WebApplication app)
    {
        RouteGroupBuilder adminUi = app.MapGroup("/admin")
            .ExcludeFromDescription()
            .AddEndpointFilter(RequireCloudflareAccessAsync);

        adminUi.MapGet("/ui/posts/{slug}/edit-link", async (
            string slug,
            IPostService postService,
            CancellationToken ct) =>
        {
            PostResult result = await postService.GetBySlugAsync(slug, ct).ConfigureAwait(false);
            return result switch
            {
                Post post => Results.Json(
                    new AdminEditLinkDto(post.Id),
                    AppJsonContext.Default.AdminEditLinkDto),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to resolve post edit link.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapGet("/ui/projects/{slug}/edit-link", async (
            string slug,
            IProjectService projectService,
            CancellationToken ct) =>
        {
            ProjectResult result = await projectService.GetBySlugAsync(slug, ct).ConfigureAwait(false);
            return result switch
            {
                Project project => Results.Json(
                    new AdminEditLinkDto(project.Id),
                    AppJsonContext.Default.AdminEditLinkDto),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to resolve project edit link.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/ui/client-errors", async (
            HttpContext httpContext,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!string.Equals(httpContext.Request.Headers["X-Requested-With"].FirstOrDefault(), "fetch", StringComparison.Ordinal))
            {
                return Results.BadRequest("Missing X-Requested-With header.");
            }

            if (httpContext.Request.ContentLength is > MaxClientErrorReportBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            IHttpMaxRequestBodySizeFeature? bodySizeFeature = httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
            {
                bodySizeFeature.MaxRequestBodySize = MaxClientErrorReportBytes;
            }

            ClientErrorReport? report;
            try
            {
                report = await JsonSerializer.DeserializeAsync(
                    httpContext.Request.Body,
                    AppJsonContext.Default.ClientErrorReport,
                    ct).ConfigureAwait(false);
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }
            catch (JsonException)
            {
                return Results.BadRequest("Invalid client error payload.");
            }

            if (report is null || string.IsNullOrWhiteSpace(report.Message))
            {
                return Results.BadRequest("Message is required.");
            }

            string source = SanitizeLogField(report.Source, maxLength: 64, fallback: "unknown");
            string path = SanitizeLogField(report.Path, maxLength: 128, fallback: "/");
            string message = SanitizeLogField(report.Message, maxLength: 256, fallback: "Unknown error");
            int statusCode = report.Status is >= 0 and <= 999 ? report.Status.Value : 0;

            ILogger logger = loggerFactory.CreateLogger("NickSpaghetti.Web.AdminClientErrors");
            LogAdminClientError(logger, source, path, statusCode, message);

            return Results.NoContent();
        });

        adminUi.MapGet("/", async (
            HttpContext httpContext,
            string? q,
            string? status,
            int? page,
            string? tab,
            IAntiforgery antiforgery,
            IAdminOrchestrationService adminService,
            CancellationToken ct) =>
        {
            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(httpContext);
            string csrf = tokens.RequestToken ?? string.Empty;

            if (IsHtmxRequest(httpContext.Request))
            {
                AdminPostsTableViewModel table = await adminService.GetPostsTableAsync(csrf, q, status, page, ct).ConfigureAwait(false);
                return Results.RazorSlice<_AdminPostsTable, AdminPostsTableViewModel>(table);
            }

            AdminTab activeTab = EnumExtensions.ParseAdminTabOrDefault(tab);

            string subject = httpContext.Items[HttpContextItemKeys.AdminSubject] as string ?? "admin";
            AdminViewModel dashboard = await adminService.GetDashboardAsync(subject, csrf, q, status, page, activeTab, ct).ConfigureAwait(false);
            return Results.RazorSlice<Admin, AdminViewModel>(dashboard);
        });

        adminUi.MapPost("/preview", async (HttpContext httpContext, IAntiforgery antiforgery, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            string markdown = form["bodyMarkdown"].ToString();
            if (string.IsNullOrEmpty(markdown))
            {
                markdown = form["descriptionMarkdown"].ToString();
            }

            return Results.Content(MarkdownService.RenderToHtml(markdown), "text/html; charset=utf-8");
        });

        adminUi.MapPost("/media", async (HttpContext httpContext, IAntiforgery antiforgery, IMediaService mediaService, CancellationToken ct) =>
        {
            if (httpContext.Request.ContentLength is > MediaService.MaxUploadRequestBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            IHttpMaxRequestBodySizeFeature? bodySizeFeature = httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
            {
                bodySizeFeature.MaxRequestBodySize = MediaService.MaxUploadRequestBytes;
            }

            using IDisposable uploadSlot = await mediaService.AcquireUploadSlotAsync(ct).ConfigureAwait(false);

            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            if (!httpContext.Request.HasFormContentType)
            {
                return Results.BadRequest("Multipart form upload is required.");
            }

            try
            {
                IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
                MediaUploadResult result = await mediaService.UploadFormFileAsync(
                    form.Files.GetFile("file"),
                    form["alt"].ToString(),
                    ct).ConfigureAwait(false);

                return result switch
                {
                    UploadedMedia media => Results.Json(media, AppJsonContext.Default.UploadedMedia),
                    MediaValidationException ex => Results.BadRequest(ex.DetailMessage),
                    MediaDependencyException ex when ex.InnerException is MediaStorageNotConfiguredException =>
                        Results.Problem("Media storage is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable),
                    MediaDependencyException ex when IsTimeoutException(ex) =>
                        Results.Problem("Media storage timed out.", statusCode: StatusCodes.Status504GatewayTimeout),
                    MediaDependencyException =>
                        Results.Problem("Failed to upload image.", statusCode: StatusCodes.Status500InternalServerError),
                };
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }
        });

        adminUi.MapGet("/export", async (HttpResponse response, IPostExportService exportService, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            ExportResult result = await exportService.ExportPostsZipAsync(ct).ConfigureAwait(false);
            return result switch
            {
                ExportedZip zip => Results.File(zip.Content, "application/zip", zip.FileName),
                PostDependencyException => Results.Problem("Failed to export backup archive.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/import/preview", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            IBackupImportService importService,
            CancellationToken ct) =>
        {
            string subject = httpContext.Items[HttpContextItemKeys.AdminSubject] as string ?? "admin";

            long maxRequestBytes = BackupImportService.MaxUploadBytes + BackupImportService.MultipartFormOverheadBytes;
            if (httpContext.Request.ContentLength is long contentLength && contentLength > maxRequestBytes)
            {
                AntiforgeryTokenSet errTokens = antiforgery.GetAndStoreTokens(httpContext);
                BackupImportPreview tooLarge = new(
                    NanoId.NewId(),
                    "(upload too large)",
                    null,
                    [$"Uploaded file exceeds the maximum allowed size of {BackupImportService.MaxUploadBytes / ByteSize.BytesPerMegabyte} MB."],
                    [], [], []);
                return Results.RazorSlice<AdminImportReconcile, AdminImportReconcileViewModel>(
                    new AdminImportReconcileViewModel(subject, errTokens.RequestToken ?? string.Empty, tooLarge));
            }

            IHttpMaxRequestBodySizeFeature? bodySizeFeature = httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
            {
                bodySizeFeature.MaxRequestBodySize = maxRequestBytes;
            }

            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            if (!httpContext.Request.HasFormContentType)
            {
                return Results.BadRequest("Multipart form upload is required.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            IFormFile? file = form.Files.GetFile("file");
            if (file is null || file.Length == 0)
            {
                return Results.BadRequest("Please select a .zip or .md file to import.");
            }

            string fileName = Path.GetFileName(file.FileName);
            MarkdownImportKind kind = EnumExtensions.ParseMarkdownImportKindOrDefault(form["kind"].ToString());
            BackupImportPreview preview;

            await using Stream fileStream = file.OpenReadStream();
            if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                preview = await importService.PreviewZipAsync(subject, fileStream, fileName, ct).ConfigureAwait(false);
            }
            else if (fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                preview = await importService.PreviewMarkdownAsync(subject, fileStream, fileName, kind, ct).ConfigureAwait(false);
            }
            else
            {
                preview = new BackupImportPreview(
                    NanoId.NewId(),
                    fileName,
                    null,
                    [$"Unsupported file extension for '{fileName}'. Upload a .zip backup or a .md file."],
                    [], [], []);
            }

            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(httpContext);
            return Results.RazorSlice<AdminImportReconcile, AdminImportReconcileViewModel>(
                new AdminImportReconcileViewModel(subject, tokens.RequestToken ?? string.Empty, preview));
        });

        adminUi.MapPost("/import/apply", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            IBackupImportService importService,
            IEdgeCachePurger edgeCachePurger,
            CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            string importId = form["importId"].ToString().Trim();

            HashSet<string> selectedTags = new(form["includeTag"].Select(v => v ?? string.Empty).Where(v => !string.IsNullOrEmpty(v)), StringComparer.OrdinalIgnoreCase);
            HashSet<string> selectedProjects = new(form["includeProject"].Select(v => v ?? string.Empty).Where(v => !string.IsNullOrEmpty(v)), StringComparer.Ordinal);
            HashSet<string> selectedPosts = new(form["includePost"].Select(v => v ?? string.Empty).Where(v => !string.IsNullOrEmpty(v)), StringComparer.Ordinal);

            Dictionary<string, DuplicateResolution> projectResolutions = new(StringComparer.Ordinal);
            Dictionary<string, DuplicateResolution> postResolutions = new(StringComparer.Ordinal);

            foreach (string key in form.Keys)
            {
                if (key.StartsWith("projectAction:", StringComparison.Ordinal))
                {
                    projectResolutions[key["projectAction:".Length..]] = EnumExtensions.ParseDuplicateResolutionOrDefault(form[key].ToString());
                }
                else if (key.StartsWith("postAction:", StringComparison.Ordinal))
                {
                    postResolutions[key["postAction:".Length..]] = EnumExtensions.ParseDuplicateResolutionOrDefault(form[key].ToString());
                }
            }

            string subject = httpContext.Items[HttpContextItemKeys.AdminSubject] as string ?? "admin";
            ImportApplySelection selection = new(selectedTags, selectedProjects, projectResolutions, selectedPosts, postResolutions);
            BackupImportApplyResult result = await importService.ApplyAsync(subject, importId, selection, ct).ConfigureAwait(false);

            if (result.PostsCreated > 0 || result.PostsOverwritten > 0 || result.ProjectsCreated > 0 || result.ProjectsOverwritten > 0 || result.TagsCreated > 0)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return Results.RazorSlice<AdminImportResult, AdminImportResultViewModel>(
                new AdminImportResultViewModel(subject, result));
        });

        adminUi.MapPost("/posts", async (HttpContext httpContext, IAntiforgery antiforgery, IAdminOrchestrationService adminService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            AdminPostMutationResult result = await adminService.CreatePostWithTagsAsync(ReadPostForm(form), form["tags"].ToString(), ct).ConfigureAwait(false);
            if (result.Value is Post created)
            {
                await PurgePostCacheAsync(edgeCachePurger, created, ct).ConfigureAwait(false);
            }

            return MapAdminPostMutation(result);
        });

        adminUi.MapGet("/posts/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IAdminOrchestrationService adminService, CancellationToken ct) =>
        {
            string subject = httpContext.Items[HttpContextItemKeys.AdminSubject] as string ?? "admin";
            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(httpContext);
            AdminEditPostResult result = await adminService.GetEditPostAsync(id, subject, tokens.RequestToken ?? string.Empty, ct).ConfigureAwait(false);
            return result switch
            {
                AdminEditPostViewModel model => Results.RazorSlice<AdminEditPost, AdminEditPostViewModel>(model),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to load post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/posts/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IAdminOrchestrationService adminService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            AdminPostMutationResult result = await adminService.UpdatePostWithTagsAsync(id, ReadPostForm(form), form["tags"].ToString(), ct).ConfigureAwait(false);
            if (result.Value is Post updated)
            {
                await PurgePostCacheAsync(edgeCachePurger, updated, ct).ConfigureAwait(false);
            }

            return MapAdminPostMutation(result);
        });

        adminUi.MapPost("/posts/{id}/delete", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IAdminOrchestrationService adminService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            DeletePostResult result = await adminService.DeletePostConfirmedAsync(id, form["confirmTitle"].ToString(), ct).ConfigureAwait(false);
            if (result.Value is DeletedResult)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return result switch
            {
                DeletedResult => Results.Redirect("/admin"),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to delete post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/tags", async (HttpContext httpContext, IAntiforgery antiforgery, ITagService tagService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            TagResult result = await tagService.CreateAsync(form["name"].ToString(), ct).ConfigureAwait(false);
            if (result.Value is Tag)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return MapTagMutation(result);
        });

        adminUi.MapPost("/tags/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, ITagService tagService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            TagResult result = await tagService.UpdateAsync(id, form["name"].ToString(), ct).ConfigureAwait(false);
            if (result.Value is Tag)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return MapTagMutation(result);
        });

        adminUi.MapPost("/tags/{id}/delete", async (string id, HttpContext httpContext, IAntiforgery antiforgery, ITagService tagService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            DeleteTagResult result = await tagService.DeleteAsync(id, ct).ConfigureAwait(false);
            if (result.Value is DeletedResult)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return result switch
            {
                DeletedResult => Results.Redirect("/admin?tab=tags"),
                TagValidationException ex when ex.IsNotFound => Results.NotFound(),
                TagValidationException ex => Results.BadRequest(ex.DetailMessage),
                TagDependencyException => Results.Problem("Failed to delete tag.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/projects", async (HttpContext httpContext, IAntiforgery antiforgery, IProjectService projectService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            ProjectResult result = await projectService.CreateAsync(ReadProjectForm(form), ct).ConfigureAwait(false);
            if (result.Value is Project created)
            {
                await PurgeProjectCacheAsync(edgeCachePurger, created, ct).ConfigureAwait(false);
            }

            return MapProjectMutation(result);
        });

        adminUi.MapGet("/projects/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IAdminOrchestrationService adminService, CancellationToken ct) =>
        {
            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(httpContext);
            AdminEditProjectResult result = await adminService.GetEditProjectAsync(id, tokens.RequestToken ?? string.Empty, ct).ConfigureAwait(false);
            return result switch
            {
                AdminEditProjectViewModel model => Results.RazorSlice<AdminEditProject, AdminEditProjectViewModel>(model),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to load project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/projects/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IProjectService projectService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            ProjectResult result = await projectService.UpdateAsync(id, ReadProjectForm(form), ct).ConfigureAwait(false);
            if (result.Value is Project updated)
            {
                await PurgeProjectCacheAsync(edgeCachePurger, updated, ct).ConfigureAwait(false);
            }

            return MapProjectMutation(result);
        });

        adminUi.MapPost("/projects/{id}/delete", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IProjectService projectService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            DeleteProjectResult result = await projectService.DeleteAsync(id, ct).ConfigureAwait(false);
            if (result.Value is DeletedResult)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return result switch
            {
                DeletedResult => Results.Redirect("/admin?tab=projects"),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to delete project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        // CLI / API publishing endpoints (Bearer token auth, no CSRF cookie needed)
        RouteGroupBuilder adminApi = app.MapGroup("/api/admin")
            .AddEndpointFilter(RequireBearerTokenAsync);

        adminApi.MapPost("/posts", async (CreatePostRequest request, IPostService postService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            PostResult result = await postService.CreateAsync(request, ct).ConfigureAwait(false);
            if (result.Value is Post created)
            {
                await PurgePostCacheAsync(edgeCachePurger, created, ct).ConfigureAwait(false);
            }

            return result switch
            {
                Post post => Results.Created($"/posts/{post.Slug}", PostDto.FromModel(post)),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to create post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapPut("/posts/{id}", async (string id, CreatePostRequest request, IPostService postService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            PostResult result = await postService.UpdateAsync(id, request, ct).ConfigureAwait(false);
            if (result.Value is Post updated)
            {
                await PurgePostCacheAsync(edgeCachePurger, updated, ct).ConfigureAwait(false);
            }

            return result switch
            {
                Post post => Results.Json(PostDto.FromModel(post), AppJsonContext.Default.PostDto),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to update post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapDelete("/posts/{id}", async (string id, IPostService postService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            DeletePostResult result = await postService.DeleteAsync(id, ct).ConfigureAwait(false);
            if (result.Value is DeletedResult)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return result switch
            {
                DeletedResult deleted => Results.Json(deleted, AppJsonContext.Default.DeletedResult),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to delete post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapPost("/projects", async (CreateProjectRequest request, IProjectService projectService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            ProjectResult result = await projectService.CreateAsync(request, ct).ConfigureAwait(false);
            if (result.Value is Project created)
            {
                await PurgeProjectCacheAsync(edgeCachePurger, created, ct).ConfigureAwait(false);
            }

            return result switch
            {
                Project project => Results.Created($"/projects/{project.Slug}", ProjectDto.FromModel(project)),
                ProjectValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to create project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapPut("/projects/{id}", async (string id, CreateProjectRequest request, IProjectService projectService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            ProjectResult result = await projectService.UpdateAsync(id, request, ct).ConfigureAwait(false);
            if (result.Value is Project updated)
            {
                await PurgeProjectCacheAsync(edgeCachePurger, updated, ct).ConfigureAwait(false);
            }

            return result switch
            {
                Project project => Results.Json(ProjectDto.FromModel(project), AppJsonContext.Default.ProjectDto),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to update project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapDelete("/projects/{id}", async (string id, IProjectService projectService, IEdgeCachePurger edgeCachePurger, CancellationToken ct) =>
        {
            DeleteProjectResult result = await projectService.DeleteAsync(id, ct).ConfigureAwait(false);
            if (result.Value is DeletedResult)
            {
                await edgeCachePurger.PurgeHostAsync(ct).ConfigureAwait(false);
            }

            return result switch
            {
                DeletedResult deleted => Results.Json(deleted, AppJsonContext.Default.DeletedResult),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to delete project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);
    }

    private static ValueTask PurgePostCacheAsync(IEdgeCachePurger purger, Post post, CancellationToken ct)
    {
        List<string> paths =
        [
            "/",
            "/devlogs",
            $"/posts/{post.Slug}",
            "/rss.xml",
            "/sitemap.xml",
            "/api/posts",
        ];

        foreach (PostCategory category in PostCategoryExtensions.GetValues())
        {
            paths.Add($"/devlogs?category={category.ToSlug()}");
        }

        return purger.PurgePathsAsync(paths, ct);
    }

    private static ValueTask PurgeProjectCacheAsync(IEdgeCachePurger purger, Project project, CancellationToken ct)
    {
        List<string> paths =
        [
            "/",
            "/projects",
            $"/projects/{project.Slug}",
            "/sitemap.xml",
            "/api/projects",
        ];

        foreach ((string slug, _) in ProjectCategories.All)
        {
            paths.Add($"/projects?category={slug}");
        }

        return purger.PurgePathsAsync(paths, ct);
    }

    private static bool IsHtmxRequest(HttpRequest request) =>
        request.Headers.TryGetValue(HttpHeaderNames.HxRequest, out Microsoft.Extensions.Primitives.StringValues val)
        && string.Equals(val.ToString(), "true", StringComparison.OrdinalIgnoreCase);

    private static async ValueTask<object?> RequireCloudflareAccessAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "private, no-store";

        IAdminAuthService authService = context.HttpContext.RequestServices.GetRequiredService<IAdminAuthService>();
        string? assertion = context.HttpContext.Request.Headers[HttpHeaderNames.CfAccessJwtAssertion].FirstOrDefault();

        AuthResult result = await authService.VerifyCloudflareAccessAsync(assertion, context.HttpContext.RequestAborted).ConfigureAwait(false);
        if (result.Value is AuthenticatedAdmin admin)
        {
            bool isHttps = context.HttpContext.Request.IsHttps;
            string cookieName = isHttps ? AdminUiHintSecureCookieName : AdminUiHintCookieName;
            context.HttpContext.Response.Cookies.Append(cookieName, "1", new CookieOptions
            {
                Path = "/",
                HttpOnly = false,
                SameSite = SameSiteMode.Lax,
                Secure = isHttps,
                MaxAge = AdminUiHintCookieMaxAge,
            });
            return await InvokeAuthorizedAsync(context, next, admin).ConfigureAwait(false);
        }

        return Results.Unauthorized();
    }

    private static ValueTask<object?> RequireBearerTokenAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        IAdminAuthService authService = context.HttpContext.RequestServices.GetRequiredService<IAdminAuthService>();
        string authHeader = context.HttpContext.Request.Headers.Authorization.ToString();

        AuthResult result = authService.VerifyApiBearerToken(authHeader);
        return result switch
        {
            AuthenticatedAdmin admin => InvokeAuthorizedAsync(context, next, admin),
            UnauthorizedError => ValueTask.FromResult<object?>(Results.Unauthorized()),
        };
    }

    private static async ValueTask<object?> InvokeAuthorizedAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next,
        AuthenticatedAdmin admin)
    {
        context.HttpContext.Items[HttpContextItemKeys.AdminSubject] = admin.Subject;
        return await next(context).ConfigureAwait(false);
    }

    private static CreatePostRequest ReadPostForm(IFormCollection form) =>
        new(
            form["slug"].ToString(),
            form["title"].ToString(),
            form["summary"].ToString(),
            form["bodyMarkdown"].ToString(),
            form["category"].ToString(),
            form["coverImageUrl"].ToString(),
            !string.Equals(form["saveAsDraft"].ToString(), "true", StringComparison.OrdinalIgnoreCase));

    private static CreateProjectRequest ReadProjectForm(IFormCollection form)
    {
        long featuredOrder = long.TryParse(form["featuredOrder"].ToString(), out long parsedOrder) ? parsedOrder : 10;
        return new CreateProjectRequest(
            form["slug"].ToString(),
            form["name"].ToString(),
            form["tagline"].ToString(),
            form["descriptionMarkdown"].ToString(),
            form["category"].ToString(),
            form["repoUrl"].ToString(),
            form["liveUrl"].ToString(),
            form["techTags"].ToString(),
            featuredOrder,
            form["coverImageUrl"].ToString(),
            !string.Equals(form["saveAsDraft"].ToString(), "true", StringComparison.OrdinalIgnoreCase));
    }

    private static IResult MapAdminPostMutation(AdminPostMutationResult result) =>
        result switch
        {
            Post => Results.Redirect("/admin"),
            PostValidationException ex when ex.IsNotFound => Results.NotFound(),
            PostValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
            PostValidationException ex => Results.BadRequest(ex.DetailMessage),
            TagValidationException ex => Results.BadRequest(ex.DetailMessage),
            PostDependencyException => Results.Problem("Post operation failed.", statusCode: StatusCodes.Status500InternalServerError),
            TagDependencyException => Results.Problem("Post saved, but failed to sync tags.", statusCode: StatusCodes.Status500InternalServerError),
        };

    private static IResult MapTagMutation(TagResult result) =>
        result switch
        {
            Tag => Results.Redirect("/admin?tab=tags"),
            TagValidationException ex when ex.IsNotFound => Results.NotFound(),
            TagValidationException ex => Results.BadRequest(ex.DetailMessage),
            TagDependencyException => Results.Problem("Tag operation failed.", statusCode: StatusCodes.Status500InternalServerError),
        };

    private static IResult MapProjectMutation(ProjectResult result) =>
        result switch
        {
            Project => Results.Redirect("/admin?tab=projects"),
            ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
            ProjectValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
            ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
            ProjectDependencyException => Results.Problem("Project operation failed.", statusCode: StatusCodes.Status500InternalServerError),
        };

    private static bool IsTimeoutException(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException || current.GetType().Name.Contains("Timeout", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string SanitizeLogField(string? value, int maxLength, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        string trimmed = value.Trim();
        int len = Math.Min(trimmed.Length, maxLength);
        return string.Create(len, trimmed, static (span, src) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char ch = src[i];
                span[i] = char.IsControl(ch) ? ' ' : ch;
            }
        });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin UI client error from {Source} on {Path} (HTTP {StatusCode}): {Message}")]
    private static partial void LogAdminClientError(ILogger logger, string source, string path, int statusCode, string message);

    private static async ValueTask<bool> ValidateCsrfAsync(HttpContext httpContext, IAntiforgery antiforgery)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(httpContext).ConfigureAwait(false);
            return true;
        }
        catch (AntiforgeryValidationException)
        {
            return false;
        }
    }
}
