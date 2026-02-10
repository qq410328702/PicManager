using ImageManager.Data;
using ImageManager.Models;

namespace ImageManager.Services;

public class SearchService : ISearchService
{
    private readonly IImageRepository _imageRepository;
    private readonly int _maxCacheSize;
    private readonly Dictionary<string, LinkedListNode<SearchCacheEntry>> _cacheMap;
    private readonly LinkedList<SearchCacheEntry> _cacheList;
    private readonly object _cacheLock = new();

    private record SearchCacheEntry(string Key, List<ImageInfo> Results);

    public SearchService(IImageRepository imageRepository, int maxCacheSize = 100)
    {
        _imageRepository = imageRepository;
        _maxCacheSize = maxCacheSize;
        _cacheMap = new Dictionary<string, LinkedListNode<SearchCacheEntry>>(maxCacheSize);
        _cacheList = new LinkedList<SearchCacheEntry>();
    }

    public async Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId)
    {
        var cacheKey = $"{keyword}|{categoryId}|{tagId}";

        lock (_cacheLock)
        {
            if (_cacheMap.TryGetValue(cacheKey, out var node))
            {
                _cacheList.Remove(node);
                _cacheList.AddFirst(node);
                return node.Value.Results;
            }
        }

        var results = await _imageRepository.SearchAsync(keyword, categoryId, tagId);

        lock (_cacheLock)
        {
            // Check again in case another thread added it while we were awaiting
            if (_cacheMap.TryGetValue(cacheKey, out var existingNode))
            {
                _cacheList.Remove(existingNode);
                _cacheList.AddFirst(existingNode);
                return existingNode.Value.Results;
            }

            if (_cacheMap.Count >= _maxCacheSize)
            {
                var lru = _cacheList.Last!;
                _cacheList.RemoveLast();
                _cacheMap.Remove(lru.Value.Key);
            }

            var entry = new SearchCacheEntry(cacheKey, results);
            var newNode = _cacheList.AddFirst(entry);
            _cacheMap[cacheKey] = newNode;
        }

        return results;
    }

    public void InvalidateCache()
    {
        lock (_cacheLock)
        {
            _cacheMap.Clear();
            _cacheList.Clear();
        }
    }
}
