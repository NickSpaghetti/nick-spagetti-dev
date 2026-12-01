namespace NickSpaghetti.Web.ViewModels;

public readonly record struct LayoutViewModel(
    string Title,
    string Description,
    string ActiveNav,
    bool LoadHtmx = false,
    string? OgImageUrl = null,
    string OgType = "website");
