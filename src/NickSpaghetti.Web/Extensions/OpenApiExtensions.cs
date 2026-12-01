using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Services;

namespace NickSpaghetti.Web.Extensions;

internal static class OpenApiExtensions
{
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
                if (operation.Parameters is not null)
                {
                    foreach (Microsoft.OpenApi.IOpenApiParameter param in operation.Parameters)
                    {
                        if (param is not Microsoft.OpenApi.OpenApiParameter concrete || concrete.Schema is not Microsoft.OpenApi.OpenApiSchema schema)
                        {
                            continue;
                        }

                        if (param.Name == "category")
                        {
                            string? path = context.Description.RelativePath;
                            if (path is not null && path.Contains("posts", StringComparison.Ordinal))
                            {
                                schema.Enum = [.. PostCategories.All.Select(static c => (System.Text.Json.Nodes.JsonNode)System.Text.Json.Nodes.JsonValue.Create(c.Slug)!)];
                            }
                            else if (path is not null && path.Contains("projects", StringComparison.Ordinal))
                            {
                                schema.Enum =
                                [
                                    System.Text.Json.Nodes.JsonValue.Create(ProjectCategory.Repo.ToSlug())!,
                                    System.Text.Json.Nodes.JsonValue.Create(ProjectCategory.BeastCoast.ToSlug())!,
                                ];
                            }
                        }
                        else if (param.Name is "page" or "pageSize")
                        {
                            schema.AnyOf = null;
                            schema.Pattern = null;
                            schema.Type = Microsoft.OpenApi.JsonSchemaType.Integer;
                            schema.Format = "int32";
                            schema.Minimum = "1";
                            schema.Maximum = param.Name == "pageSize" ? "50" : "10000";
                        }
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
        app.MapOpenApi("/openapi/{documentName}.yaml");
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
}
