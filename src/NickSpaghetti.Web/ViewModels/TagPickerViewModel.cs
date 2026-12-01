using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public readonly record struct TagPickerViewModel(
    string InitialCsv,
    IReadOnlyList<Tag> ExistingTags);
