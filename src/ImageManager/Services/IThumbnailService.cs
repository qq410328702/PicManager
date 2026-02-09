using System.Windows.Media.Imaging;

namespace ImageManager.Services;

public interface IThumbnailService
{
    Task<BitmapImage> GetThumbnailAsync(string imagePath, int size = 200);
    void ClearCache();
    void EvictFromCache(string imagePath);

    // Disk cache support
    void SetDiskCachePath(string path);
    Task CleanupDiskCacheAsync(string imagePath);
}

