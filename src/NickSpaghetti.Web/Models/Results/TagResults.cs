using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Models.Results;

public union TagResult(Tag, TagValidationException, TagDependencyException);
public union TagListResult(IReadOnlyList<Tag>, TagValidationException, TagDependencyException);
public union DeleteTagResult(DeletedResult, TagValidationException, TagDependencyException);
