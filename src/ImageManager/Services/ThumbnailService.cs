using System.IO;
using System.Windows.Media.Imaging;
using ImageManager.Helpers;

namespace ImageManager.Services;

public class ThumbnailService : IThumbnailService
{
    private readonly int _maxCacheSize;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _cacheMap;
    private readonly LinkedList<CacheEntry> _cacheList;
    private string? _diskCachePath;

    private record CacheEntry(string Key, BitmapImage Value);

    public ThumbnailService(int maxCacheSize = 500)
    {
        if (maxCacheSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxCacheSize), "Max cache size must be greater than zero.");

        _maxCacheSize = maxCacheSize;
        _cacheMap = new Dictionary<string, LinkedListNode<CacheEntry>>(maxCacheSize);
        _cacheList = new LinkedList<CacheEntry>();
    }

    public void SetDiskCachePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _diskCachePath = path;

        // Create the directory if it doesn't exist
        if (!Directory.Exists(path))
        {
            Directory.CreateDirectory(path);
        }
    }

    public async Task CleanupDiskCacheAsync(string imagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

        if (string.IsNullOrEmpty(_diskCachePath) || !Directory.Exists(_diskCachePath))
            return;

        var fileHash = await FileHashHelper.ComputeHashAsync(imagePath);

        // Delete all cached files for this image (any size)
        var pattern = $"{fileHash}_*.jpg";
        var cachedFiles = Directory.GetFiles(_diskCachePath, pattern);
        foreach (var cachedFile in cachedFiles)
        {
            try
            {
                File.Delete(cachedFile);
            }
            catch
            {
                // Best effort cleanup - skip files that can't be deleted
            }
        }
    }

    public async Task<BitmapImage> GetThumbnailAsync(string imagePath, int size = 200)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

        var cacheKey = BuildCacheKey(imagePath, size);

        // 1. Check memory LRU cache (uses file path key, no hash needed)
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

        // 2. Compute file hash once for disk cache operations
        var fileHash = await FileHashHelper.ComputeHashAsync(imagePath);

        // 3. Check disk cache (pass pre-computed hash)
        BitmapImage? diskCachedThumbnail = await TryLoadFromDiskCacheAsync(fileHash, size);
        if (diskCachedThumbnail != null)
        {
            AddToMemoryCache(cacheKey, diskCachedThumbnail);
            return diskCachedThumbnail;
        }

        // 4. Generate new thumbnail
        var thumbnail = await Task.Run(() => GenerateThumbnail(imagePath, size));

        // Write to disk cache (pass pre-computed hash, best effort)
        TryWriteToDiskCache(fileHash, size, thumbnail);

        // Add to memory cache
        AddToMemoryCache(cacheKey, thumbnail);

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

    private void AddToMemoryCache(string cacheKey, BitmapImage thumbnail)
    {
        lock (_cacheLock)
        {
            // Check again in case another thread added it while we were loading
            if (_cacheMap.TryGetValue(cacheKey, out var existingNode))
            {
                _cacheList.Remove(existingNode);
                _cacheList.AddFirst(existingNode);
                return;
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
    }

    private async Task<BitmapImage?> TryLoadFromDiskCacheAsync(string fileHash, int size)
    {
        if (string.IsNullOrEmpty(_diskCachePath))
            return null;

        try
        {
            var diskCacheFilePath = GetDiskCacheFilePath(fileHash, size);
            if (!File.Exists(diskCacheFilePath))
                return null;

            return await Task.Run(() =>
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(diskCacheFilePath, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze(); // Make cross-thread accessible
                return bitmap;
            });
        }
        catch
        {
            // Disk cache read failed - fall through to generate
            return null;
        }
    }

    private void TryWriteToDiskCache(string fileHash, int size, BitmapImage thumbnail)
    {
        if (string.IsNullOrEmpty(_diskCachePath))
            return;

        try
        {
            // Ensure directory exists
            if (!Directory.Exists(_diskCachePath))
            {
                Directory.CreateDirectory(_diskCachePath);
            }

            var diskCacheFilePath = GetDiskCacheFilePath(fileHash, size);

            var encoder = new JpegBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(thumbnail));

            using var fileStream = new FileStream(diskCacheFilePath, FileMode.Create, FileAccess.Write);
            encoder.Save(fileStream);
        }
        catch
        {
            // Disk cache write failed (permissions/space) - just skip it
        }
    }

    private string GetDiskCacheFilePath(string fileHash, int size)
    {
        var fileName = $"{fileHash}_{size}.jpg";
        return Path.Combine(_diskCachePath!, fileName);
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
