using System.Globalization;
using System.Text.Json.Nodes;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Services;

namespace NickSpaghetti.Web.Extensions;

internal static class OpenApiExtensions
{
#if GENERATE_OPENAPI
    private const string CategoryParameter = "category";
    private const string PageParameter = "page";
    private const string PageSizeParameter = "pageSize";
    private const string PostsPathSegment = "posts";
    private const string ProjectsPathSegment = "projects";
    private const string Int32Format = "int32";
    private const string OpenApiYamlRoute = "/openapi/{documentName}.yaml";
    private const int MinPage = 1;
    private const int MaxPageSize = 50;
    private const int MaxPage = 10_000;
#endif

    public static bool IsOpenApiGenerationBuild =>
#if GENERATE_OPENAPI
        true;
#else
        false;
#endif

    public static IServiceCollection AddBuildTimeOpenApi(this IServiceCollection services)
    {
#if GENERATE_OPENAPI
        services.AddOpenApi(options =>
        {
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (operation.Parameters is null)
                {
                    return Task.CompletedTask;
                }

                string? path = context.Description.RelativePath;
                foreach (Microsoft.OpenApi.IOpenApiParameter param in operation.Parameters)
                {
                    if (param is not Microsoft.OpenApi.OpenApiParameter concrete
                        || concrete.Schema is not Microsoft.OpenApi.OpenApiSchema schema)
                    {
                        continue;
                    }

                    if (string.Equals(param.Name, CategoryParameter, StringComparison.Ordinal))
                    {
                        ApplyCategoryEnumSchema(schema, path);
                    }
                    else if (string.Equals(param.Name, PageParameter, StringComparison.Ordinal)
                        || string.Equals(param.Name, PageSizeParameter, StringComparison.Ordinal))
                    {
                        ApplyPaginationSchema(schema, isPageSize: string.Equals(param.Name, PageSizeParameter, StringComparison.Ordinal));
                    }
                }

                return Task.CompletedTask;
            });
        });
#endif
        return services;
    }

    public static WebApplication MapBuildTimeOpenApi(this WebApplication app)
    {
#if GENERATE_OPENAPI
        app.MapOpenApi(OpenApiYamlRoute);
#endif
        return app;
    }

    public static async ValueTask InitializeDevDatabaseIfNeededAsync(this WebApplication app)
    {
        if (!IsOpenApiGenerationBuild && app.Environment.IsDevelopment())
        {
            DevDatabaseInitializer initializer = app.Services.GetRequiredService<DevDatabaseInitializer>();
            await initializer.InitializeAsync().ConfigureAwait(false);
        }
    }

#if GENERATE_OPENAPI
    private static void ApplyCategoryEnumSchema(Microsoft.OpenApi.OpenApiSchema schema, string? path)
    {
        if (path is null)
        {
            return;
        }

        if (path.Contains(PostsPathSegment, StringComparison.Ordinal))
        {
            schema.Enum = [.. PostCategoryExtensions.GetValues().Select(static c => (JsonNode)JsonValue.Create(c.ToSlug())!)];
        }
        else if (path.Contains(ProjectsPathSegment, StringComparison.Ordinal))
        {
            schema.Enum = [.. ProjectCategoryExtensions.GetValues().Select(static c => (JsonNode)JsonValue.Create(c.ToSlug())!)];
        }
    }

    private static void ApplyPaginationSchema(Microsoft.OpenApi.OpenApiSchema schema, bool isPageSize)
    {
        schema.AnyOf = null;
        schema.Pattern = null;
        schema.Type = Microsoft.OpenApi.JsonSchemaType.Integer;
        schema.Format = Int32Format;
        schema.Minimum = MinPage.ToString(CultureInfo.InvariantCulture);
        schema.Maximum = (isPageSize ? MaxPageSize : MaxPage).ToString(CultureInfo.InvariantCulture);
    }
#endif
}
