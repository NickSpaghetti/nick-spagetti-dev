namespace NickSpaghetti.Web.Models.Results;

public sealed record AuthenticatedAdmin(string Subject, string Method);
public sealed record UnauthorizedError(string Reason);

public union AuthResult(AuthenticatedAdmin, UnauthorizedError);
