namespace NickSpaghetti.Web.ViewModels;

public sealed record ProjectGridViewModel(
    IReadOnlyList<ProjectCardViewModel> Projects,
    string? ActiveCategory,
    int Page,
    bool HasMore,
    bool ShowEmptySlots = true);
