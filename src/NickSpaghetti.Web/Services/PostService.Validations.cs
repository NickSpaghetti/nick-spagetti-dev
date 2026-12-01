using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Services;

public sealed partial class PostService
{
    private static void ValidatePostRequest(CreatePostRequest request, out string slug, out string category)
    {
        slug = request.Slug.Trim().ToLowerInvariant();
        category = request.Category.Trim().ToLowerInvariant();

        Validate(
            (IsInvalidSlug(slug), "slug"),
            (IsInvalidText(request.Title, 200), "title"),
            (IsInvalidText(request.Summary, 500), "summary"),
            (IsBlank(request.BodyMarkdown), "bodyMarkdown"),
            (IsInvalidCategory(category), "category"),
            (IsInvalidOptionalHttpUrl(request.CoverImageUrl), "coverImageUrl"));
    }

    private static ValidationRule IsInvalidOptionalHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return new ValidationRule(false, string.Empty);
        }

        bool valid = Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? parsed)
            && (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp);
        return new ValidationRule(!valid, "Cover image URL must be a valid http(s) URL.");
    }

    private static void ValidatePostId(string id) =>
        Validate((new ValidationRule(!NanoId.IsValid(id), "Invalid NanoID."), "id"));

    private static void ValidateSlugLookup(string slug) =>
        Validate((IsInvalidText(slug, 128), "slug"));

    private static void ValidateCategoryFilter(string? category)
    {
        if (category is not null)
        {
            Validate((IsInvalidCategory(category), "category"));
        }
    }

    private static void ValidateSearchQuery(string? searchQuery)
    {
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            Validate((new ValidationRule(searchQuery.Trim().Length > 100, "Search query must be 100 characters or fewer."), "q"));
        }
    }

    private static int? ParseAndValidateStatus(string? status)
    {
        bool valid = status is null || EnumExtensions.TryParsePostStatusFilter(status, out _);
        Validate((new ValidationRule(!valid, "Status must be 'all', 'draft', or 'published'."), "status"));
        return status is not null && EnumExtensions.TryParsePostStatusFilter(status, out PostStatusFilter parsed)
            ? parsed.ToPublishedFlag()
            : null;
    }

    private static void ValidatePostFound(Post? post, string identifier)
    {
        if (post is null)
        {
            throw new NotFoundPostException(identifier);
        }
    }

    private static void ValidateRowAffected(int affected, string identifier)
    {
        if (affected <= 0)
        {
            throw new NotFoundPostException(identifier);
        }
    }

    private static ValidationRule IsBlank(string? value) =>
        new(string.IsNullOrWhiteSpace(value), "Value is required.");

    private static ValidationRule IsInvalidText(string? value, int maxLength) =>
        new(string.IsNullOrWhiteSpace(value) || value.Length > maxLength, $"Value is required (max {maxLength} chars).");

    private static ValidationRule IsInvalidCategory(ReadOnlySpan<char> category) =>
        new(!PostCategories.IsValid(category), "Invalid post category.");

    private static ValidationRule IsInvalidSlug(ReadOnlySpan<char> slug)
    {
        if (slug.IsEmpty || slug.Length > 128)
        {
            return new ValidationRule(true, "Slug must be lowercase alphanumeric and hyphens (1-128 chars).");
        }

        foreach (char c in slug)
        {
            bool valid = (c is >= 'a' and <= 'z') || (c is >= '0' and <= '9') || c == '-';
            if (!valid)
            {
                return new ValidationRule(true, "Slug must be lowercase alphanumeric and hyphens (1-128 chars).");
            }
        }

        return new ValidationRule(false, string.Empty);
    }

    private static void Validate(params ReadOnlySpan<(ValidationRule Rule, string Parameter)> validations)
    {
        InvalidPostException? invalidPostException = null;

        foreach ((ValidationRule rule, string parameter) in validations)
        {
            if (rule.Condition)
            {
                invalidPostException ??= new InvalidPostException();
                invalidPostException.UpsertError(parameter, rule.Message);
            }
        }

        invalidPostException?.ThrowIfContainsErrors();
    }
}
