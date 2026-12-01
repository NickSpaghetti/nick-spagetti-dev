using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.ViewModels;

namespace NickSpaghetti.Web.Models.Results;

public union PostDetailResult(PostDetailViewModel, PostValidationException, PostDependencyException);
public union ProjectDetailResult(ProjectDetailViewModel, ProjectValidationException, ProjectDependencyException);
public union SitemapXmlResult(string, PostDependencyException, ProjectDependencyException);
public union AdminPostMutationResult(Post, PostValidationException, PostDependencyException, TagValidationException, TagDependencyException);
public union AdminEditPostResult(AdminEditPostViewModel, PostValidationException, PostDependencyException);
public union AdminEditProjectResult(AdminEditProjectViewModel, ProjectValidationException, ProjectDependencyException);
