using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Models.Results;

public union ProjectResult(Project, ProjectValidationException, ProjectDependencyException);
public union ProjectListResult(IReadOnlyList<Project>, ProjectValidationException, ProjectDependencyException);
public union PagedProjectListResult(PagedProjects, ProjectValidationException, ProjectDependencyException);
public union DeleteProjectResult(DeletedResult, ProjectValidationException, ProjectDependencyException);
