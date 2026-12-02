using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Models;

public sealed record ImportTagPreview(
    string Name,
    string Slug,
    ImportItemStatus Status,
    IReadOnlyList<string> Errors);
