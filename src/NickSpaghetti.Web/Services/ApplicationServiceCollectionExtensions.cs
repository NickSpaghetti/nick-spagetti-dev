namespace NickSpaghetti.Web.Services;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new AdminAuthOptions(
            TeamDomain: configuration["CF_ACCESS_TEAM_DOMAIN"],
            Audience: configuration["CF_ACCESS_AUD"],
            AllowedEmail: configuration["CF_ACCESS_ALLOWED_EMAIL"],
            ApiToken: configuration["ADMIN_API_TOKEN"],
            StaticJwksJson: configuration["CF_ACCESS_JWKS_JSON"],
            AllowDevBypass: environment.IsDevelopment()
                && string.Equals(configuration["ADMIN_DEV_BYPASS"], "true", StringComparison.OrdinalIgnoreCase)));

        services.AddSingleton<IAdminAuthService, AdminAuthService>();
        services.AddScoped<IPostService, PostService>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<IPostExportService, PostExportService>();
        services.AddScoped<IMediaService, MediaService>();
        services.AddTransient<DevDatabaseInitializer>();

        return services;
    }
}
