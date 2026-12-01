using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record ProjectCardViewModel(
    string Slug,
    string Name,
    string Tagline,
    string Category,
    string? RepoUrl,
    string? LiveUrl,
    string? CoverImageUrl,
    IReadOnlyList<string> TechTags)
{
    public static ProjectCardViewModel FromModel(Project project) =>
        new(
            project.Slug,
            project.Name,
            project.Tagline,
            project.Category,
            project.RepoUrl,
            project.LiveUrl,
            project.CoverImageUrl,
            ProjectDto.ParseTechTags(project.TechTagsJson));
}
