using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Services;

public sealed partial class ProjectService
{
    private static bool IsValidCategory(ReadOnlySpan<char> category) =>
        category.Equals("repo", StringComparison.Ordinal)
        || category.Equals("beastcoast", StringComparison.Ordinal);

    private static void ValidateCategoryFilter(string? category)
    {
        if (category is not null)
        {
            Validate((new ValidationRule(!IsValidCategory(category), "Category must be 'repo' or 'beastcoast'."), "category"));
        }
    }

    private static void ValidateSlugLookup(string slug) =>
        Validate((new ValidationRule(string.IsNullOrWhiteSpace(slug) || slug.Length > 128, "Slug must be between 1 and 128 characters."), "slug"));

    private static void ValidateId(string id) =>
        Validate((new ValidationRule(!NanoId.IsValid(id), "Project ID must be a valid 12-character NanoID."), "id"));

    private static void ValidateCreateOrUpdate(Dtos.CreateProjectRequest request, string normalizedSlug) =>
        Validate(
            (new ValidationRule(string.IsNullOrWhiteSpace(normalizedSlug) || normalizedSlug.Length > 128, "Slug must contain lowercase letters, numbers, or hyphens (1-128 chars)."), "slug"),
            (new ValidationRule(string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120, "Name is required (max 120 chars)."), "name"),
            (new ValidationRule(string.IsNullOrWhiteSpace(request.Tagline) || request.Tagline.Trim().Length > 240, "Tagline is required (max 240 chars)."), "tagline"),
            (new ValidationRule(string.IsNullOrWhiteSpace(request.DescriptionMarkdown), "Description markdown is required."), "descriptionMarkdown"),
            (new ValidationRule(!IsValidCategory(request.Category.Trim()), "Category must be 'repo' or 'beastcoast'."), "category"),
            (new ValidationRule(!IsOptionalHttpUrl(request.RepoUrl), "Repo URL must be a valid http(s) URL."), "repoUrl"),
            (new ValidationRule(!IsOptionalHttpUrl(request.LiveUrl), "Live URL must be a valid http(s) URL."), "liveUrl"),
            (new ValidationRule(!IsOptionalHttpUrl(request.CoverImageUrl), "Cover image URL must be a valid http(s) URL."), "coverImageUrl"));

    private static bool IsOptionalHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? parsed)
            && (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp);
    }

    private static void ValidateProjectFound(Project? project, string identifier)
    {
        if (project is null)
        {
            throw new NotFoundProjectException(identifier);
        }
    }

    private static void Validate(params ReadOnlySpan<(ValidationRule Rule, string Parameter)> validations)
    {
        InvalidProjectException? invalidProjectException = null;

        foreach ((ValidationRule rule, string parameter) in validations)
        {
            if (rule.Condition)
            {
                invalidProjectException ??= new InvalidProjectException();
                invalidProjectException.UpsertError(parameter, rule.Message);
            }
        }

        invalidProjectException?.ThrowIfContainsErrors();
    }
}
