using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Models;

public sealed record ImportApplySelection(
    IReadOnlySet<string> SelectedNewTagSlugs,
    IReadOnlySet<string> SelectedNewProjectKeys,
    IReadOnlyDictionary<string, DuplicateResolution> ProjectDuplicateResolutions,
    IReadOnlySet<string> SelectedNewPostKeys,
    IReadOnlyDictionary<string, DuplicateResolution> PostDuplicateResolutions);
