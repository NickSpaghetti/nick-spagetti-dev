using System.Text;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface ITagService
{
    ValueTask<TagListResult> GetAllAsync(CancellationToken cancellationToken = default);
    ValueTask<TagListResult> GetForPostAsync(string postId, CancellationToken cancellationToken = default);
    ValueTask<TagListResult> SyncPostTagsAsync(string postId, string? commaSeparatedTags, CancellationToken cancellationToken = default);
    ValueTask<TagResult> CreateAsync(string? name, CancellationToken cancellationToken = default);
    ValueTask<TagResult> UpdateAsync(string id, string? name, CancellationToken cancellationToken = default);
    ValueTask<DeleteTagResult> DeleteAsync(string id, CancellationToken cancellationToken = default);
}

public sealed partial class TagService(
    ITagDataAccess dataAccess,
    TimeProvider timeProvider,
    ILogger<TagService> logger) : ITagService
{
    public ValueTask<TagListResult> GetAllAsync(CancellationToken cancellationToken = default) =>
        TryCatch(() => dataAccess.SelectAllAsync(cancellationToken), "list-all");

    public ValueTask<TagListResult> GetForPostAsync(string postId, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidatePostId(postId);
            return await dataAccess.SelectByPostIdAsync(postId, cancellationToken).ConfigureAwait(false);
        }, postId);

    public ValueTask<TagListResult> SyncPostTagsAsync(string postId, string? commaSeparatedTags, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidatePostId(postId);
            ValidateTagsCsvInput(commaSeparatedTags);

            List<(string Name, string Slug)> parsed = ParseTags(commaSeparatedTags);
            await dataAccess.DeletePostTagsAsync(postId, cancellationToken).ConfigureAwait(false);

            List<Tag> attached = new(parsed.Count);
            string now = timeProvider.GetUtcNow().ToString("O");

            foreach ((string name, string slug) in parsed)
            {
                Tag? existing = await dataAccess.SelectBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
                Tag tag;
                if (existing is not null)
                {
                    tag = existing;
                }
                else
                {
                    tag = new Tag
                    {
                        Id = NanoId.NewId(),
                        Name = name,
                        Slug = slug,
                        CreatedAt = now,
                        UpdatedAt = now,
                        IsDeleted = 0,
                        DeletedAt = null,
                    };
                    await dataAccess.InsertAsync(tag, cancellationToken).ConfigureAwait(false);
                }

                await dataAccess.InsertPostTagAsync(postId, tag.Id, cancellationToken).ConfigureAwait(false);
                attached.Add(tag);
            }

            return (IReadOnlyList<Tag>)attached;
        }, postId);

    public ValueTask<TagResult> CreateAsync(string? name, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateSingleTagInput(name);

            string trimmed = name!.Trim();
            string slug = ToSlug(trimmed);
            ValidateSlugNotEmpty(slug);

            Tag? existing = await dataAccess.SelectBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                InvalidTagException dup = new();
                dup.UpsertError("name", $"Tag '{trimmed}' already exists.");
                throw dup;
            }

            string now = timeProvider.GetUtcNow().ToString("O");
            Tag tag = new()
            {
                Id = NanoId.NewId(),
                Name = trimmed,
                Slug = slug,
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = 0,
                DeletedAt = null,
            };

            await dataAccess.InsertAsync(tag, cancellationToken).ConfigureAwait(false);
            return tag;
        }, name ?? string.Empty);

    public ValueTask<TagResult> UpdateAsync(string id, string? name, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateTagId(id);
            ValidateSingleTagInput(name);

            string trimmed = name!.Trim();
            string slug = ToSlug(trimmed);
            ValidateSlugNotEmpty(slug);

            Tag? existing = await dataAccess.SelectByIdAsync(id, cancellationToken).ConfigureAwait(false);
            ValidateTagFound(existing, id);

            Tag? conflict = await dataAccess.SelectBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
            if (conflict is not null && !string.Equals(conflict.Id, id, StringComparison.Ordinal))
            {
                InvalidTagException dup = new();
                dup.UpsertError("name", $"Another tag already uses slug '{slug}'.");
                throw dup;
            }

            Tag updated = existing! with
            {
                Name = trimmed,
                Slug = slug,
                UpdatedAt = timeProvider.GetUtcNow().ToString("O"),
            };

            int affected = await dataAccess.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);
            ValidateRowAffected(affected, id);
            return updated;
        }, id);

    public ValueTask<DeleteTagResult> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateTagId(id);
            string now = timeProvider.GetUtcNow().ToString("O");
            int affected = await dataAccess.SoftDeleteByIdAsync(id, now, cancellationToken).ConfigureAwait(false);
            ValidateRowAffected(affected, id);
            return new DeletedResult(id);
        }, id);

    public static List<(string Name, string Slug)> ParseTags(ReadOnlySpan<char> csv)
    {
        List<(string Name, string Slug)> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (Range segment in csv.Split(','))
        {
            ReadOnlySpan<char> trimmed = csv[segment].Trim();
            if (trimmed.IsEmpty || trimmed.Length > 48)
            {
                continue;
            }

            string slug = ToSlug(trimmed);
            if (slug.Length == 0 || !seen.Add(slug))
            {
                continue;
            }

            result.Add((trimmed.ToString(), slug));
        }

        return result;
    }

    public static string ToSlug(ReadOnlySpan<char> input)
    {
        StringBuilder sb = new(input.Length);
        bool lastWasDash = false;

        foreach (char raw in input)
        {
            char c = char.ToLowerInvariant(raw);
            if ((c is >= 'a' and <= 'z') || (c is >= '0' and <= '9'))
            {
                sb.Append(c);
                lastWasDash = false;
            }
            else if (c is ' ' or '-' or '_' or '+' or '#')
            {
                if (c == '#')
                {
                    sb.Append("sharp");
                    lastWasDash = false;
                }
                else if (c == '+')
                {
                    sb.Append("plus");
                    lastWasDash = false;
                }
                else if (!lastWasDash && sb.Length > 0)
                {
                    sb.Append('-');
                    lastWasDash = true;
                }
            }
        }

        return sb.ToString().TrimEnd('-');
    }
}
