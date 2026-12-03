using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Services;

public static class ProjectCategories
{
    public static readonly (string Slug, string Label)[] All =
    [
        (ProjectCategory.Software.ToSlug(), ProjectCategory.Software.ToLabel()),
        (ProjectCategory.Games.ToSlug(), ProjectCategory.Games.ToLabel()),
        (ProjectCategory.Infra.ToSlug(), ProjectCategory.Infra.ToLabel()),
        (ProjectCategory.Hardware.ToSlug(), ProjectCategory.Hardware.ToLabel()),
        (ProjectCategory.ThreeDPrinting.ToSlug(), ProjectCategory.ThreeDPrinting.ToLabel()),
    ];

    public static readonly string AllowedList = string.Join(", ", All.Select(static c => c.Slug));

    public static bool IsValid(ReadOnlySpan<char> category) =>
        EnumExtensions.TryParseProjectCategory(category, out _);

    public static string Label(string slug) =>
        EnumExtensions.TryParseProjectCategory(slug, out ProjectCategory cat) ? cat.ToLabel() : slug;
}
