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
