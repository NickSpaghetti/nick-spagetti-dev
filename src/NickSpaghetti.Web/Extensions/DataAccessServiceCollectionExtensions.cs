using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.DataAccess;

namespace NickSpaghetti.Web.Extensions;

public static class DataAccessServiceCollectionExtensions
{
    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        string databaseUrl = configuration[ConfigurationKeys.TursoDatabaseUrl]
            ?? (OpenApiExtensions.IsOpenApiGenerationBuild
                ? "http://localhost:8081"
                : throw new InvalidOperationException($"{ConfigurationKeys.TursoDatabaseUrl} is required."));

        services.AddHttpClient(HttpClientNames.LibSql);
        services.AddHttpClient(HttpClientNames.CloudflareJwks);
        services.AddHttpClient(HttpClientNames.MediaStorage);

        services.AddOptions<DatabaseOptions>().Configure(options =>
        {
            options.DatabaseUrl = databaseUrl;
            options.AuthToken = configuration[ConfigurationKeys.TursoAuthToken];
        });

        services.AddOptions<MediaStorageOptions>().Configure(options =>
        {
            options.EndpointUrl = configuration[ConfigurationKeys.R2EndpointUrl];
            options.BucketName = configuration[ConfigurationKeys.R2BucketName];
            options.AccessKeyId = configuration[ConfigurationKeys.R2AccessKeyId];
            options.SecretAccessKey = configuration[ConfigurationKeys.R2SecretAccessKey];
            options.PublicBaseUrl = configuration[ConfigurationKeys.R2PublicBaseUrl];
            options.Region = configuration[ConfigurationKeys.R2Region] ?? "auto";
        });

        services.AddSingleton<IDbConnectionFactory, LibSqlConnectionFactory>();
        services.AddSingleton<ICloudflareJwksDataAccess, CloudflareJwksDataAccess>();
        services.AddSingleton<IMediaStorageDataAccess, S3MediaStorageDataAccess>();
        services.AddSingleton<IPostDataAccess, PostDataAccess>();
        services.AddSingleton<IProjectDataAccess, ProjectDataAccess>();
        services.AddSingleton<ITagDataAccess, TagDataAccess>();
        services.AddSingleton<IMigrationDataAccess, MigrationDataAccess>();

        return services;
    }
}
