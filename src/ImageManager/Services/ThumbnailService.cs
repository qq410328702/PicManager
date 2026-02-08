using System.IO;
using System.Windows.Media.Imaging;

namespace ImageManager.Services;

public class ThumbnailService : IThumbnailService
{
    private readonly int _maxCacheSize;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _cacheMap;
    private readonly LinkedList<CacheEntry> _cacheList;

    private record CacheEntry(string Key, BitmapImage Value);

    public ThumbnailService(int maxCacheSize = 500)
    {
        if (maxCacheSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxCacheSize), "Max cache size must be greater than zero.");

        _maxCacheSize = maxCacheSize;
        _cacheMap = new Dictionary<string, LinkedListNode<CacheEntry>>(maxCacheSize);
        _cacheList = new LinkedList<CacheEntry>();
    }

    public async Task<BitmapImage> GetThumbnailAsync(string imagePath, int size = 200)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

        var cacheKey = BuildCacheKey(imagePath, size);

        // Check cache first
        lock (_cacheLock)
        {
            if (_cacheMap.TryGetValue(cacheKey, out var node))
            {
                // Move to front (most recently used)
                _cacheList.Remove(node);
                _cacheList.AddFirst(node);
                return node.Value.Value;
            }
        }

        // Generate thumbnail on a background thread
        var thumbnail = await Task.Run(() => GenerateThumbnail(imagePath, size));

        // Add to cache
        lock (_cacheLock)
        {
            // Check again in case another thread added it while we were generating
            if (_cacheMap.TryGetValue(cacheKey, out var existingNode))
            {
                _cacheList.Remove(existingNode);
                _cacheList.AddFirst(existingNode);
                return existingNode.Value.Value;
            }

            // Evict least recently used if cache is full
            if (_cacheMap.Count >= _maxCacheSize)
            {
                var lruNode = _cacheList.Last!;
                _cacheList.RemoveLast();
                _cacheMap.Remove(lruNode.Value.Key);
            }

            var entry = new CacheEntry(cacheKey, thumbnail);
            var newNode = _cacheList.AddFirst(entry);
            _cacheMap[cacheKey] = newNode;
        }

        return thumbnail;
    }

    public void ClearCache()
    {
        lock (_cacheLock)
        {
            _cacheMap.Clear();
            _cacheList.Clear();
        }
    }

    public void EvictFromCache(string imagePath)
    {
        lock (_cacheLock)
        {
            // Remove all entries for this image path (any size)
            var keysToRemove = _cacheMap.Keys
                .Where(k => k.StartsWith(imagePath + "|", StringComparison.Ordinal))
                .ToList();

            foreach (var key in keysToRemove)
            {
                if (_cacheMap.TryGetValue(key, out var node))
                {
                    _cacheList.Remove(node);
                    _cacheMap.Remove(key);
                }
            }
        }
    }

    private static string BuildCacheKey(string imagePath, int size)
    {
        return $"{imagePath}|{size}";
    }

    private static BitmapImage GenerateThumbnail(string imagePath, int size)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();

        bitmap.UriSource = new Uri(imagePath, UriKind.Absolute);
        bitmap.DecodePixelWidth = size;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;

        bitmap.EndInit();
        bitmap.Freeze(); // Make cross-thread accessible

        return bitmap;
    }
}
