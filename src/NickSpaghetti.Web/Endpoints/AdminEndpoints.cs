using Microsoft.AspNetCore.Antiforgery;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NickSpaghetti.Web.Slices;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Endpoints;

internal static class AdminEndpoints
{
    private const string CfAccessHeader = "Cf-Access-Jwt-Assertion";
    private const long MaxUploadRequestBytes = MediaService.MaxImageBytes + (256 * 1024);
    private static readonly SemaphoreSlim UploadConcurrencyGate = new(2, 2);

    public static void MapAdminEndpoints(this WebApplication app)
    {
        RouteGroupBuilder adminUi = app.MapGroup("/admin")
            .ExcludeFromDescription()
            .AddEndpointFilter(RequireCloudflareAccessAsync);

        adminUi.MapGet("/", async (
            HttpContext httpContext,
            string? q,
            string? status,
            int? page,
            IAntiforgery antiforgery,
            IPostService postService,
            IProjectService projectService,
            ITagService tagService,
            CancellationToken ct) =>
        {
            string subject = httpContext.Items["AdminSubject"] as string ?? "admin";
            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(httpContext);
            int currentPage = Math.Max(1, page ?? 1);
            const int pageSize = 10;
            string activeStatus = status?.Trim().ToLowerInvariant() switch
            {
                "draft" => "draft",
                "published" => "published",
                _ => "all",
            };

            (long allCount, long draftCount, long publishedCount) = await postService.GetAdminStatusCountsAsync(q, ct).ConfigureAwait(false);
            long selectedTotal = activeStatus switch
            {
                "draft" => draftCount,
                "published" => publishedCount,
                _ => allCount,
            };

            PagedPostListResult postResult = await postService.GetAdminPagedAsync(q, activeStatus, currentPage, pageSize, selectedTotal, ct).ConfigureAwait(false);
            IReadOnlyList<Post> items = postResult switch
            {
                PagedPosts p => p.Items,
                PostValidationException => [],
                PostDependencyException => [],
            };

            int totalPages = Math.Max(1, (int)Math.Ceiling(selectedTotal / (double)pageSize));
            AdminPostsTableViewModel tableModel = new(
                tokens.RequestToken ?? string.Empty,
                q,
                activeStatus,
                items,
                currentPage,
                totalPages,
                selectedTotal,
                allCount,
                draftCount,
                publishedCount);

            bool isHtmx = httpContext.Request.Headers.TryGetValue("HX-Request", out Microsoft.Extensions.Primitives.StringValues val)
                && string.Equals(val.ToString(), "true", StringComparison.OrdinalIgnoreCase);

            if (isHtmx)
            {
                return Results.RazorSlice<_AdminPostsTable, AdminPostsTableViewModel>(tableModel);
            }

            ProjectListResult projectResult = await projectService.GetAllAsync(ct).ConfigureAwait(false);
            IReadOnlyList<Project> projects = projectResult switch
            {
                IReadOnlyList<Project> rows => rows,
                ProjectValidationException => [],
                ProjectDependencyException => [],
            };

            TagListResult tagResult = await tagService.GetAllAsync(ct).ConfigureAwait(false);
            IReadOnlyList<Tag> tags = tagResult switch
            {
                IReadOnlyList<Tag> rows => rows,
                TagValidationException => [],
                TagDependencyException => [],
            };

            return Results.RazorSlice<Admin, AdminViewModel>(
                new AdminViewModel(subject, tokens.RequestToken ?? string.Empty, tableModel, projects, tags));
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

            string html = MarkdownService.RenderToHtml(markdown);
            return Results.Content(html, "text/html; charset=utf-8");
        });

        adminUi.MapPost("/media", async (HttpContext httpContext, IAntiforgery antiforgery, IMediaService mediaService, CancellationToken ct) =>
        {
            if (httpContext.Request.ContentLength is > MaxUploadRequestBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature? bodySizeFeature =
                httpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (bodySizeFeature is { IsReadOnly: false })
            {
                bodySizeFeature.MaxRequestBodySize = MaxUploadRequestBytes;
            }

            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            if (!httpContext.Request.HasFormContentType)
            {
                return Results.BadRequest("Multipart form upload is required.");
            }

            await UploadConcurrencyGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
                IFormFile? file = form.Files.GetFile("file");
                if (file is null || file.Length == 0)
                {
                    return Results.BadRequest("Please select an image file.");
                }

                if (file.Length > MediaService.MaxImageBytes)
                {
                    return Results.BadRequest($"Image must be {MediaService.MaxImageBytes / (1024 * 1024)} MiB or smaller.");
                }

                // Single exact-size buffer (no MemoryStream + ToArray() duplicate copy)
                byte[] buffer = new byte[file.Length];
                await using (Stream uploadStream = file.OpenReadStream())
                {
                    await uploadStream.ReadExactlyAsync(buffer, ct).ConfigureAwait(false);
                }

                string? alt = form["alt"].ToString();
                MediaUploadResult result = await mediaService.UploadImageAsync(buffer, alt, ct).ConfigureAwait(false);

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
            finally
            {
                UploadConcurrencyGate.Release();
            }
        });

        adminUi.MapGet("/posts/export", async (IPostExportService exportService, CancellationToken ct) =>
        {
            ExportResult result = await exportService.ExportPostsZipAsync(ct).ConfigureAwait(false);
            return result switch
            {
                ExportedZip zip => Results.File(zip.Bytes, "application/zip", zip.FileName),
                PostDependencyException => Results.Problem("Failed to export posts archive.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/posts", async (HttpContext httpContext, IAntiforgery antiforgery, IPostService postService, ITagService tagService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            string tagsCsv = form["tags"].ToString();
            if (TagService.ValidateTagsCsv(tagsCsv) is { } tagError)
            {
                return Results.BadRequest(tagError.FormatErrors());
            }

            PostResult result = await postService.CreateAsync(ReadPostForm(form), ct).ConfigureAwait(false);
            if (result.Value is Post created)
            {
                TagListResult syncResult = await tagService.SyncPostTagsAsync(created.Id, tagsCsv, ct).ConfigureAwait(false);
                return syncResult switch
                {
                    IReadOnlyList<Tag> => Results.Redirect("/admin"),
                    TagValidationException ex => Results.BadRequest(ex.DetailMessage),
                    TagDependencyException => Results.Problem("Post saved, but failed to sync tags.", statusCode: StatusCodes.Status500InternalServerError),
                };
            }

            return MapPostMutationError(result);
        });

        adminUi.MapGet("/posts/{id}/edit", async (
            string id,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            IPostService postService,
            ITagService tagService,
            CancellationToken ct) =>
        {
            string subject = httpContext.Items["AdminSubject"] as string ?? "admin";
            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(httpContext);
            PostResult result = await postService.GetByIdAsync(id, ct).ConfigureAwait(false);

            if (result.Value is Post post)
            {
                TagListResult tagsResult = await tagService.GetForPostAsync(post.Id, ct).ConfigureAwait(false);
                string tagsCsv = tagsResult switch
                {
                    IReadOnlyList<Tag> rows => string.Join(",", rows.Select(static t => t.Name)),
                    TagValidationException => string.Empty,
                    TagDependencyException => string.Empty,
                };

                TagListResult allTagsResult = await tagService.GetAllAsync(ct).ConfigureAwait(false);
                IReadOnlyList<Tag> allTags = allTagsResult switch
                {
                    IReadOnlyList<Tag> rows => rows,
                    TagValidationException => [],
                    TagDependencyException => [],
                };

                return Results.RazorSlice<AdminEditPost, AdminEditPostViewModel>(
                    new AdminEditPostViewModel(
                        subject,
                        tokens.RequestToken ?? string.Empty,
                        post,
                        tagsCsv,
                        allTags,
                        MarkdownService.RenderToHtml(post.BodyMarkdown)));
            }

            return result switch
            {
                Post => Results.Redirect("/admin"),
                PostValidationException ex when ex.IsNotFound => Results.RazorSlice<NotFound, string>("Post not found.", statusCode: StatusCodes.Status404NotFound),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to load post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/posts/{id}/edit", async (
            string id,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            IPostService postService,
            ITagService tagService,
            CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            string tagsCsv = form["tags"].ToString();
            if (TagService.ValidateTagsCsv(tagsCsv) is { } tagError)
            {
                return Results.BadRequest(tagError.FormatErrors());
            }

            PostResult result = await postService.UpdateAsync(id, ReadPostForm(form), ct).ConfigureAwait(false);
            if (result.Value is Post updated)
            {
                TagListResult syncResult = await tagService.SyncPostTagsAsync(updated.Id, tagsCsv, ct).ConfigureAwait(false);
                return syncResult switch
                {
                    IReadOnlyList<Tag> => Results.Redirect("/admin"),
                    TagValidationException ex => Results.BadRequest(ex.DetailMessage),
                    TagDependencyException => Results.Problem("Post updated, but failed to sync tags.", statusCode: StatusCodes.Status500InternalServerError),
                };
            }

            return MapPostMutationError(result);
        });

        adminUi.MapPost("/tags", async (HttpContext httpContext, IAntiforgery antiforgery, ITagService tagService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            TagResult result = await tagService.CreateAsync(form["name"].ToString(), ct).ConfigureAwait(false);
            return result switch
            {
                Tag => Results.Redirect("/admin"),
                TagValidationException ex when ex.IsNotFound => Results.NotFound(),
                TagValidationException ex => Results.BadRequest(ex.DetailMessage),
                TagDependencyException => Results.Problem("Failed to create tag.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/tags/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, ITagService tagService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            TagResult result = await tagService.UpdateAsync(id, form["name"].ToString(), ct).ConfigureAwait(false);
            return result switch
            {
                Tag => Results.Redirect("/admin"),
                TagValidationException ex when ex.IsNotFound => Results.NotFound(),
                TagValidationException ex => Results.BadRequest(ex.DetailMessage),
                TagDependencyException => Results.Problem("Failed to update tag.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/tags/{id}/delete", async (string id, HttpContext httpContext, IAntiforgery antiforgery, ITagService tagService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            DeleteTagResult result = await tagService.DeleteAsync(id, ct).ConfigureAwait(false);
            return result switch
            {
                DeletedResult => Results.Redirect("/admin"),
                TagValidationException ex when ex.IsNotFound => Results.NotFound(),
                TagValidationException ex => Results.BadRequest(ex.DetailMessage),
                TagDependencyException => Results.Problem("Failed to delete tag.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/posts/{id}/delete", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IPostService postService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            string confirmTitle = form["confirmTitle"].ToString();

            PostResult existingResult = await postService.GetByIdAsync(id, ct).ConfigureAwait(false);
            if (existingResult.Value is not Post existingPost)
            {
                return Results.NotFound();
            }

            if (!string.Equals(confirmTitle, existingPost.Title, StringComparison.Ordinal))
            {
                return Results.BadRequest("Confirmation title did not match the post title.");
            }

            DeletePostResult result = await postService.DeleteAsync(id, ct).ConfigureAwait(false);
            return result switch
            {
                DeletedResult => Results.Redirect("/admin"),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to delete post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        adminUi.MapPost("/projects", async (HttpContext httpContext, IAntiforgery antiforgery, IProjectService projectService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            ProjectResult result = await projectService.CreateAsync(ReadProjectForm(form), ct).ConfigureAwait(false);
            return MapProjectMutationError(result);
        });

        adminUi.MapGet("/projects/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IProjectService projectService, CancellationToken ct) =>
        {
            ProjectResult result = await projectService.GetByIdAsync(id, ct).ConfigureAwait(false);
            if (result.Value is not Project project)
            {
                return MapProjectMutationError(result);
            }

            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(httpContext);
            string techTagsCsv = string.Join(", ", ProjectDto.ParseTechTags(project.TechTagsJson));
            string initialPreview = MarkdownService.RenderToHtml(project.DescriptionMarkdown);
            return Results.RazorSlice<AdminEditProject, AdminEditProjectViewModel>(
                new AdminEditProjectViewModel(tokens.RequestToken ?? string.Empty, project, techTagsCsv, initialPreview));
        });

        adminUi.MapPost("/projects/{id}/edit", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IProjectService projectService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            IFormCollection form = await httpContext.Request.ReadFormAsync(ct).ConfigureAwait(false);
            ProjectResult result = await projectService.UpdateAsync(id, ReadProjectForm(form), ct).ConfigureAwait(false);
            return MapProjectMutationError(result);
        });

        adminUi.MapPost("/projects/{id}/delete", async (string id, HttpContext httpContext, IAntiforgery antiforgery, IProjectService projectService, CancellationToken ct) =>
        {
            if (!await ValidateCsrfAsync(httpContext, antiforgery).ConfigureAwait(false))
            {
                return Results.BadRequest("Invalid CSRF token.");
            }

            DeleteProjectResult result = await projectService.DeleteAsync(id, ct).ConfigureAwait(false);
            return result switch
            {
                DeletedResult => Results.Redirect("/admin"),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to delete project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        });

        // CLI / API publishing endpoints (Bearer token auth, no CSRF cookie needed)
        RouteGroupBuilder adminApi = app.MapGroup("/api/admin")
            .AddEndpointFilter(RequireBearerTokenAsync);

        adminApi.MapPost("/posts", async (CreatePostRequest request, IPostService postService, CancellationToken ct) =>
        {
            PostResult result = await postService.CreateAsync(request, ct).ConfigureAwait(false);
            return result switch
            {
                Post post => Results.Created($"/posts/{post.Slug}", PostDto.FromModel(post)),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to create post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapPut("/posts/{id}", async (string id, CreatePostRequest request, IPostService postService, CancellationToken ct) =>
        {
            PostResult result = await postService.UpdateAsync(id, request, ct).ConfigureAwait(false);
            return result switch
            {
                Post post => Results.Json(PostDto.FromModel(post), AppJsonContext.Default.PostDto),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to update post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapDelete("/posts/{id}", async (string id, IPostService postService, CancellationToken ct) =>
        {
            DeletePostResult result = await postService.DeleteAsync(id, ct).ConfigureAwait(false);
            return result switch
            {
                DeletedResult deleted => Results.Json(deleted, AppJsonContext.Default.DeletedResult),
                PostValidationException ex when ex.IsNotFound => Results.NotFound(),
                PostValidationException ex => Results.BadRequest(ex.DetailMessage),
                PostDependencyException => Results.Problem("Failed to delete post.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapPost("/projects", async (CreateProjectRequest request, IProjectService projectService, CancellationToken ct) =>
        {
            ProjectResult result = await projectService.CreateAsync(request, ct).ConfigureAwait(false);
            return result switch
            {
                Project project => Results.Created($"/projects/{project.Slug}", ProjectDto.FromModel(project)),
                ProjectValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to create project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapPut("/projects/{id}", async (string id, CreateProjectRequest request, IProjectService projectService, CancellationToken ct) =>
        {
            ProjectResult result = await projectService.UpdateAsync(id, request, ct).ConfigureAwait(false);
            return result switch
            {
                Project project => Results.Json(ProjectDto.FromModel(project), AppJsonContext.Default.ProjectDto),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to update project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);

        adminApi.MapDelete("/projects/{id}", async (string id, IProjectService projectService, CancellationToken ct) =>
        {
            DeleteProjectResult result = await projectService.DeleteAsync(id, ct).ConfigureAwait(false);
            return result switch
            {
                DeletedResult deleted => Results.Json(deleted, AppJsonContext.Default.DeletedResult),
                ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
                ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
                ProjectDependencyException => Results.Problem("Failed to delete project.", statusCode: StatusCodes.Status500InternalServerError),
            };
        }).Produces(StatusCodes.Status401Unauthorized);
    }

    private static async ValueTask<object?> RequireCloudflareAccessAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        IAdminAuthService authService = context.HttpContext.RequestServices.GetRequiredService<IAdminAuthService>();
        string? assertion = context.HttpContext.Request.Headers[CfAccessHeader].FirstOrDefault();

        AuthResult result = await authService.VerifyCloudflareAccessAsync(assertion, context.HttpContext.RequestAborted).ConfigureAwait(false);
        return result switch
        {
            AuthenticatedAdmin admin => await InvokeAuthorizedAsync(context, next, admin).ConfigureAwait(false),
            UnauthorizedError => Results.Unauthorized(),
        };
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
        context.HttpContext.Items["AdminSubject"] = admin.Subject;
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

    private static IResult MapProjectMutationError(ProjectResult result) =>
        result switch
        {
            Project => Results.Redirect("/admin"),
            ProjectValidationException ex when ex.IsNotFound => Results.NotFound(),
            ProjectValidationException ex when ex.IsConflict => Results.Conflict(ex.DetailMessage),
            ProjectValidationException ex => Results.BadRequest(ex.DetailMessage),
            ProjectDependencyException => Results.Problem("Project operation failed.", statusCode: StatusCodes.Status500InternalServerError),
        };

    private static IResult MapPostMutationError(PostResult result) =>
        result switch
        {
            Post => Results.Redirect("/admin"),
            PostValidationException ex when ex.IsNotFound => Results.NotFound(),
            PostValidationException ex => Results.BadRequest(ex.DetailMessage),
            PostDependencyException => Results.Problem("Post operation failed.", statusCode: StatusCodes.Status500InternalServerError),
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
