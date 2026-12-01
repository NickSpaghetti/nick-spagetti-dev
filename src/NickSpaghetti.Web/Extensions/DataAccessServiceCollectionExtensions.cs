using NickSpaghetti.Web.DataAccess;

namespace NickSpaghetti.Web.Extensions;

public static class DataAccessServiceCollectionExtensions
{
    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        string databaseUrl = configuration["TURSO_DATABASE_URL"]
#if GENERATE_OPENAPI
            ?? "http://localhost:8081";
#else
            ?? throw new InvalidOperationException("TURSO_DATABASE_URL is required.");
#endif
        string? authToken = configuration["TURSO_AUTH_TOKEN"];

        services.AddHttpClient("libsql");
        services.AddHttpClient("cf-jwks");
        services.AddHttpClient("media-storage");

        services.AddSingleton(_ => new MediaStorageOptions(
            EndpointUrl: configuration["R2_ENDPOINT_URL"],
            BucketName: configuration["R2_BUCKET_NAME"],
            AccessKeyId: configuration["R2_ACCESS_KEY_ID"],
            SecretAccessKey: configuration["R2_SECRET_ACCESS_KEY"],
            PublicBaseUrl: configuration["R2_PUBLIC_BASE_URL"],
            Region: configuration["R2_REGION"] ?? "auto"));

        services.AddSingleton<IDbConnectionFactory>(sp =>
            new LibSqlConnectionFactory(sp.GetRequiredService<IHttpClientFactory>(), databaseUrl, authToken));
        services.AddSingleton<ICloudflareJwksDataAccess, CloudflareJwksDataAccess>();
        services.AddSingleton<IMediaStorageDataAccess, S3MediaStorageDataAccess>();
        services.AddSingleton<IPostDataAccess, PostDataAccess>();
        services.AddSingleton<IProjectDataAccess, ProjectDataAccess>();
        services.AddSingleton<ITagDataAccess, TagDataAccess>();
        services.AddSingleton<IMigrationDataAccess, MigrationDataAccess>();

        return services;
    }
}
