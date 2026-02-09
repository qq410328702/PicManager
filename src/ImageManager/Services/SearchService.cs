using ImageManager.Data;
using ImageManager.Models;

namespace ImageManager.Services;

public class SearchService : ISearchService
{
    private readonly IImageRepository _imageRepository;
    private readonly Dictionary<string, List<ImageInfo>> _cache = new();

    public SearchService(IImageRepository imageRepository)
    {
        _imageRepository = imageRepository;
    }

    public async Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId)
    {
        var cacheKey = $"{keyword}|{categoryId}|{tagId}";
        if (_cache.TryGetValue(cacheKey, out var cached))
            return cached;

        var results = await _imageRepository.SearchAsync(keyword, categoryId, tagId);
        _cache[cacheKey] = results;
        return results;
    }

    public void InvalidateCache() => _cache.Clear();
}
