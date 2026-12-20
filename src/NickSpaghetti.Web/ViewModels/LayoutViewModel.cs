using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.ViewModels;

public readonly record struct LayoutViewModel(
    string Title,
    string Description,
    NavSection ActiveNav,
    bool LoadHtmx = false,
    string? OgImageUrl = null,
    string OgType = "website",
    bool LoadCodeHighlight = false,
    bool LoadAdminEditLink = false);
