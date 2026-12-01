using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Models.Results;

public sealed record DeletedResult(string Id);

public union PostResult(Post, PostValidationException, PostDependencyException);
public union PostListResult(IReadOnlyList<Post>, PostValidationException, PostDependencyException);
public union PagedPostListResult(PagedPosts, PostValidationException, PostDependencyException);
public union DeletePostResult(DeletedResult, PostValidationException, PostDependencyException);
public union ExportResult(ExportedZip, PostDependencyException);
