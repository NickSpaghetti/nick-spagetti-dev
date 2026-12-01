namespace NickSpaghetti.Web.Extensions;

internal static class SecurityHeadersExtensions
{
    private const string ProdContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' https: data:; media-src 'self' https:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

    private const string DevContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' https: http://localhost:9000 data:; media-src 'self' https: http://localhost:9000; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

    public static void UseSecurityHeaders(this WebApplication app)
    {
        string csp = app.Environment.IsDevelopment() ? DevContentSecurityPolicy : ProdContentSecurityPolicy;

        app.Use(async (context, next) =>
        {
            IHeaderDictionary headers = context.Response.Headers;
            headers["Content-Security-Policy"] = csp;
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["X-Frame-Options"] = "DENY";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

            await next(context).ConfigureAwait(false);
        });
    }
}
