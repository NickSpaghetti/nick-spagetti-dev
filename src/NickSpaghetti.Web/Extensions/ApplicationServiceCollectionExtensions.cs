using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.Services;
using NickSpaghetti.Web.Services.Orchestrations;

namespace NickSpaghetti.Web.Extensions;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddOptions<SiteOptions>().Configure(options =>
        {
            string? configured = configuration[ConfigurationKeys.SiteUrl];
            if (!string.IsNullOrWhiteSpace(configured)
                && Uri.TryCreate(configured.Trim(), UriKind.Absolute, out Uri? uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                options.CanonicalOrigin = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            }
        });

        services.AddOptions<AdminAuthOptions>().Configure(options =>
        {
            options.TeamDomain = configuration[ConfigurationKeys.CfAccessTeamDomain];
            options.Audience = configuration[ConfigurationKeys.CfAccessAud];
            options.AllowedEmail = configuration[ConfigurationKeys.CfAccessAllowedEmail];
            options.ApiToken = configuration[ConfigurationKeys.AdminApiToken];
            options.StaticJwksJson = configuration[ConfigurationKeys.CfAccessJwksJson];
            options.AllowDevBypass = environment.IsDevelopment()
                && string.Equals(configuration[ConfigurationKeys.AdminDevBypass], "true", StringComparison.OrdinalIgnoreCase);
        });

        services.AddOptions<EdgeCachePurgeOptions>().Configure(options =>
        {
            options.ZoneId = configuration[ConfigurationKeys.CloudflareZoneId];
            options.ApiToken = configuration[ConfigurationKeys.CloudflareCachePurgeToken];
            string? configuredSite = configuration[ConfigurationKeys.SiteUrl];
            if (!string.IsNullOrWhiteSpace(configuredSite)
                && Uri.TryCreate(configuredSite.Trim(), UriKind.Absolute, out Uri? uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                options.CanonicalOrigin = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            }
        });

        services.AddHttpClient<IEdgeCachePurger, CloudflareEdgeCachePurger>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        });

        services.AddOptions<BackupImportStoreOptions>();
        services.AddSingleton<IAdminAuthService, AdminAuthService>();
        services.AddSingleton<BackupImportStore>();
        services.AddScoped<IPostService, PostService>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<IPostExportService, PostExportService>();
        services.AddScoped<IBackupImportService, BackupImportService>();
        services.AddScoped<IMediaService, MediaService>();
        services.AddScoped<ISiteOrchestrationService, SiteOrchestrationService>();
        services.AddScoped<IAdminOrchestrationService, AdminOrchestrationService>();
        services.AddTransient<DevDatabaseInitializer>();

        return services;
    }
}
