using Microsoft.AspNetCore.HttpOverrides;
using NickSpaghetti.ServiceDefaults;
using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.Endpoints;
using NickSpaghetti.Web.Extensions;

WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddBuildTimeOpenApi();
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
    options.HeaderName = HttpHeaderNames.RequestVerificationToken;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});
builder.Services.AddDataAccess(builder.Configuration);
builder.Services.AddApplicationServices(builder.Configuration, builder.Environment);

WebApplication app = builder.Build();

await app.InitializeDevDatabaseIfNeededAsync().ConfigureAwait(false);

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
app.MapBuildTimeOpenApi();

app.Run();
