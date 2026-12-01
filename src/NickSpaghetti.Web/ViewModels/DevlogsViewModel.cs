namespace NickSpaghetti.Web.ViewModels;

public readonly record struct DevlogsViewModel(
    string? ActiveCategory,
    string? SearchQuery,
    PostGridViewModel Grid,
    string? ActiveTag = null);
