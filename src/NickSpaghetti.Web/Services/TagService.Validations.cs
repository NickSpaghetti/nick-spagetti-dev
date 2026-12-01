using System.Text.RegularExpressions;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Services;

public sealed partial class TagService
{
    public const string TagSinglePattern = @"^[A-Za-z0-9#+_-]{1,48}$";
    public const string TagCsvPattern = @"^\s*[A-Za-z0-9#+_-]{1,48}(?:\s*,\s*[A-Za-z0-9#+_-]{1,48})*\s*$";

    [GeneratedRegex(TagSinglePattern)]
    private static partial Regex TagSingleRegex();

    [GeneratedRegex(TagCsvPattern)]
    private static partial Regex TagCsvRegex();

    public static InvalidTagException? ValidateTagsCsv(string? commaSeparatedTags)
    {
        if (string.IsNullOrWhiteSpace(commaSeparatedTags))
        {
            return null;
        }

        if (!TagCsvRegex().IsMatch(commaSeparatedTags))
        {
            InvalidTagException ex = new();
            ex.UpsertError(
                "tags",
                "Tags must be comma-separated tokens using letters, numbers, #, +, _, or - (e.g. c#, dotnet, homelab).");
            return ex;
        }

        return null;
    }

    private static void ValidateTagsCsvInput(string? commaSeparatedTags)
    {
        if (ValidateTagsCsv(commaSeparatedTags) is { } ex)
        {
            throw ex;
        }
    }

    private static void ValidateSingleTagInput(string? name) =>
        Validate((new ValidationRule(
            string.IsNullOrWhiteSpace(name) || !TagSingleRegex().IsMatch(name.Trim()),
            "Tag must be 1-48 chars using letters, numbers, #, +, _, or - (no spaces)."), "name"));

    private static void ValidateSlugNotEmpty(string slug) =>
        Validate((new ValidationRule(slug.Length == 0, "Tag could not produce a valid slug."), "name"));

    private static void ValidatePostId(string postId) =>
        Validate((new ValidationRule(!NanoId.IsValid(postId), "Invalid post NanoID."), "postId"));

    private static void ValidateTagId(string id) =>
        Validate((new ValidationRule(!NanoId.IsValid(id), "Invalid tag NanoID."), "id"));

    private static void ValidateTagFound(Tag? tag, string identifier)
    {
        if (tag is null)
        {
            throw new NotFoundTagException(identifier);
        }
    }

    private static void ValidateRowAffected(int affected, string identifier)
    {
        if (affected <= 0)
        {
            throw new NotFoundTagException(identifier);
        }
    }

    private static void Validate(params ReadOnlySpan<(ValidationRule Rule, string Parameter)> validations)
    {
        InvalidTagException? invalidTagException = null;

        foreach ((ValidationRule rule, string parameter) in validations)
        {
            if (rule.Condition)
            {
                invalidTagException ??= new InvalidTagException();
                invalidTagException.UpsertError(parameter, rule.Message);
            }
        }

        invalidTagException?.ThrowIfContainsErrors();
    }
}
