namespace NickSpaghetti.Web.ViewModels;

public readonly record struct HomeViewModel(
    ProjectGridViewModel FeaturedProjects,
    PostGridViewModel LatestPosts,
    bool IsDegraded = false);
