using ImageManager.Models;

namespace ImageManager.Services;

public interface ISearchService
{
    Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId);
    void InvalidateCache();
}
