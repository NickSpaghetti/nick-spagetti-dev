IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

string repoRoot = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", ".."));

IResourceBuilder<ContainerResource> sqld = builder.AddContainer("sqld", "ghcr.io/tursodatabase/libsql-server", "latest")
    .WithEnvironment("SQLD_NODE", "primary")
    .WithHttpEndpoint(port: 8081, targetPort: 8080, name: "http")
    .WithVolume("nick-spaghetti-sqld-data", "/var/lib/sqld")
    .WithHttpHealthCheck("/health");

IResourceBuilder<ContainerResource> rustfs = builder.AddContainer("rustfs", "rustfs/rustfs", "latest")
    .WithEnvironment("RUSTFS_ACCESS_KEY", "rustfsadmin")
    .WithEnvironment("RUSTFS_SECRET_KEY", "rustfsadmin")
    .WithEnvironment("RUSTFS_CONSOLE_ENABLE", "true")
    .WithHttpEndpoint(port: 9000, targetPort: 9000, name: "s3")
    .WithHttpEndpoint(port: 9001, targetPort: 9001, name: "console")
    .WithVolume("nick-spaghetti-rustfs-data", "/data");

builder.AddDockerfile("web", repoRoot, "src/NickSpaghetti.Web/Dockerfile", stage: "dev")
    .WithHttpEndpoint(port: 8080, targetPort: 8080, name: "http")
    .WithHttpHealthCheck("/healthz")
    .WithBindMount(Path.Combine(repoRoot, "src", "NickSpaghetti.Web"), "/src/src/NickSpaghetti.Web")
    .WithBindMount(Path.Combine(repoRoot, "src", "NickSpaghetti.ServiceDefaults"), "/src/src/NickSpaghetti.ServiceDefaults")
    .WithBindMount(Path.Combine(repoRoot, "src", "NickSpaghetti.Migrations", "sql"), "/src/migrations", isReadOnly: true)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("TURSO_DATABASE_URL", sqld.GetEndpoint("http"))
    .WithEnvironment("R2_ENDPOINT_URL", rustfs.GetEndpoint("s3"))
    .WithEnvironment("R2_BUCKET_NAME", "nick-spaghetti-media")
    .WithEnvironment("R2_ACCESS_KEY_ID", "rustfsadmin")
    .WithEnvironment("R2_SECRET_ACCESS_KEY", "rustfsadmin")
    .WithEnvironment("R2_PUBLIC_BASE_URL", "http://localhost:9000/nick-spaghetti-media")
    .WithEnvironment("R2_REGION", "us-east-1")
    .WithEnvironment("MIGRATIONS_SQL_PATH", "/src/migrations/migrations.sql")
    .WithEnvironment("ADMIN_DEV_BYPASS", "true")
    .WithEnvironment("ADMIN_API_TOKEN", "dev-local-admin-token")
    .WaitFor(sqld)
    .WaitFor(rustfs);

builder.Build().Run();
