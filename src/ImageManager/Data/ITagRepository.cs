using ImageManager.Models;

namespace ImageManager.Data;

public interface ITagRepository
{
    Task<List<Tag>> GetAllAsync();
    Task<Tag> GetOrCreateAsync(string tagName);
    Task DeleteAsync(int tagId);
    Task AddImageTagAsync(int imageId, int tagId);
    Task RemoveImageTagAsync(int imageId, int tagId);
    Task<List<Tag>> GetTagsByImageAsync(int imageId);
}
