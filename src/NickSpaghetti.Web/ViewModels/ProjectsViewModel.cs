namespace NickSpaghetti.Web.ViewModels;

public readonly record struct ProjectsViewModel(
    string? ActiveCategory,
    ProjectGridViewModel Grid);
