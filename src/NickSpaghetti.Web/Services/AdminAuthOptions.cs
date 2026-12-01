namespace NickSpaghetti.Web.Services;

public sealed record AdminAuthOptions(
    string? TeamDomain,
    string? Audience,
    string? AllowedEmail,
    string? ApiToken,
    string? StaticJwksJson,
    bool AllowDevBypass);
