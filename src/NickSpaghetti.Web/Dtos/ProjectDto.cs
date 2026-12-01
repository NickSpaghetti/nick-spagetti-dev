using System.Text.Json;
using System.Text.Json.Serialization;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.Dtos;

[JsonSerializable(typeof(string[]))]
internal sealed partial class TechTagsJsonContext : JsonSerializerContext;

public sealed record ProjectDto(
    string Id,
    string Slug,
    string Name,
    string Tagline,
    string DescriptionMarkdown,
    string? RepoUrl,
    string? LiveUrl,
    string Category,
    IReadOnlyList<string> TechTags,
    long FeaturedOrder,
    string? CoverImageUrl,
    string CreatedAt,
    string UpdatedAt,
    bool IsPublished)
{
    public static ProjectDto FromModel(Project project) =>
        new(
            project.Id,
            project.Slug,
            project.Name,
            project.Tagline,
            project.DescriptionMarkdown ?? string.Empty,
            project.RepoUrl,
            project.LiveUrl,
            project.Category,
            ParseTechTags(project.TechTagsJson),
            project.FeaturedOrder,
            project.CoverImageUrl,
            project.CreatedAt,
            project.UpdatedAt,
            project.IsPublished == 1);

    public static IReadOnlyList<string> ParseTechTags(string? techTagsJson)
    {
        if (string.IsNullOrWhiteSpace(techTagsJson))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(techTagsJson, TechTagsJsonContext.Default.StringArray) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
