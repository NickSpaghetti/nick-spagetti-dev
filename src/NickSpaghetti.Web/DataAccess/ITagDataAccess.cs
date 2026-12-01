using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.DataAccess;

public interface ITagDataAccess
{
    ValueTask<IReadOnlyList<Tag>> SelectAllAsync(CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Tag>> SelectByPostIdAsync(string postId, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<PostTagMapping>> SelectAllPostTagMappingsAsync(CancellationToken cancellationToken = default);
    ValueTask<Tag?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<Tag?> SelectByIdAsync(string id, CancellationToken cancellationToken = default);
    ValueTask<int> InsertAsync(Tag tag, CancellationToken cancellationToken = default);
    ValueTask<int> UpdateAsync(Tag tag, CancellationToken cancellationToken = default);
    ValueTask<int> DeletePostTagsAsync(string postId, CancellationToken cancellationToken = default);
    ValueTask<int> InsertPostTagAsync(string postId, string tagId, CancellationToken cancellationToken = default);
    ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default);
}
