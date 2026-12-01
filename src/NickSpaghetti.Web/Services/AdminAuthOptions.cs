namespace NickSpaghetti.Web.Services;

public sealed class AdminAuthOptions
{
    public string? TeamDomain { get; set; }
    public string? Audience { get; set; }
    public string? AllowedEmail { get; set; }
    public string? ApiToken { get; set; }
    public string? StaticJwksJson { get; set; }
    public bool AllowDevBypass { get; set; }
}
