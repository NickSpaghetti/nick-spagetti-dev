using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IAdminAuthService
{
    AuthResult VerifyApiBearerToken(ReadOnlySpan<char> authorizationHeader);
    ValueTask<AuthResult> VerifyCloudflareAccessAsync(string? jwtAssertion, CancellationToken cancellationToken = default);
}
