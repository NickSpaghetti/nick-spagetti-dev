using Microsoft.AspNetCore.HttpOverrides;
using NickSpaghetti.ServiceDefaults;
using NickSpaghetti.Web.Endpoints;
using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Services;

WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);

builder.AddServiceDefaults();
#if GENERATE_OPENAPI
builder.Services.AddOpenApi(options =>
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
                        schema.Enum = [System.Text.Json.Nodes.JsonValue.Create("repo")!, System.Text.Json.Nodes.JsonValue.Create("beastcoast")!];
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
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});
builder.Services.AddDataAccess(builder.Configuration);
builder.Services.AddApplicationServices(builder.Configuration, builder.Environment);

WebApplication app = builder.Build();

#if !GENERATE_OPENAPI
if (app.Environment.IsDevelopment())
{
    DevDatabaseInitializer initializer = app.Services.GetRequiredService<DevDatabaseInitializer>();
    await initializer.InitializeAsync().ConfigureAwait(false);
}
#endif

app.UseForwardedHeaders();
app.UseSecurityHeaders();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = static ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "public, max-age=86400";
    },
});
app.MapDefaultEndpoints();
app.MapHomeEndpoints();
app.MapAdminEndpoints();
#if GENERATE_OPENAPI
app.MapOpenApi("/openapi/{documentName}.yaml");
#endif

app.Run();
