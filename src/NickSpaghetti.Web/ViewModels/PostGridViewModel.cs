namespace NickSpaghetti.Web.ViewModels;

public sealed record PostGridViewModel(
    IReadOnlyList<PostSummaryViewModel> Posts,
    string? ActiveCategory,
    string? SearchQuery,
    int Page,
    bool HasMore,
    bool ShowEmptySlots = true,
    string? ActiveTag = null);
