namespace NickSpaghetti.Web.Configuration;

public static class ConfigurationKeys
{
    public const string TursoDatabaseUrl = "TURSO_DATABASE_URL";
    public const string TursoAuthToken = "TURSO_AUTH_TOKEN";

    public const string R2EndpointUrl = "R2_ENDPOINT_URL";
    public const string R2BucketName = "R2_BUCKET_NAME";
    public const string R2AccessKeyId = "R2_ACCESS_KEY_ID";
    public const string R2SecretAccessKey = "R2_SECRET_ACCESS_KEY";
    public const string R2PublicBaseUrl = "R2_PUBLIC_BASE_URL";
    public const string R2Region = "R2_REGION";

    public const string CfAccessTeamDomain = "CF_ACCESS_TEAM_DOMAIN";
    public const string CfAccessAud = "CF_ACCESS_AUD";
    public const string CfAccessAllowedEmail = "CF_ACCESS_ALLOWED_EMAIL";
    public const string CfAccessJwksJson = "CF_ACCESS_JWKS_JSON";
    public const string AdminApiToken = "ADMIN_API_TOKEN";
    public const string AdminDevBypass = "ADMIN_DEV_BYPASS";

    public const string MigrationsSqlPath = "MIGRATIONS_SQL_PATH";
    public const string SiteUrl = "SITE_URL";

    public const string CloudflareZoneId = "CLOUDFLARE_ZONE_ID";
    public const string CloudflareCachePurgeToken = "CLOUDFLARE_CACHE_PURGE_TOKEN";
}
