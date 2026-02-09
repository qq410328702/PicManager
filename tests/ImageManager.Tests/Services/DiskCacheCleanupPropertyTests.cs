using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Helpers;
using ImageManager.Services;

namespace ImageManager.Tests.Services;

/// <summary>
/// **Feature: image-manager-optimizations, Property 8: 磁盘缓存清理**
/// **Validates: Requirements 5.5**
///
/// For any cached thumbnail, when calling CleanupDiskCacheAsync with the image path,
/// the corresponding disk cache file should be deleted.
///
/// This property verifies that ThumbnailService correctly removes disk cache files
/// when the source image is cleaned up, ensuring stale cache entries are removed.
/// </summary>
public class DiskCacheCleanupPropertyTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _diskCacheDirectory;

    public DiskCacheCleanupPropertyTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"DiskCacheCleanup_{Guid.NewGuid():N}");
        _diskCacheDirectory = Path.Combine(_tempDirectory, "thumbnails");
        Directory.CreateDirectory(_tempDirectory);
        Directory.CreateDirectory(_diskCacheDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
            Directory.Delete(_tempDirectory, recursive: true);
    }

    /// <summary>
    /// Record representing a thumbnail size for property-based testing.
    /// </summary>
    public record ThumbnailSize(int Size);

    /// <summary>
    /// FsCheck Arbitrary for generating random thumbnail sizes.
    /// Size is constrained to 50-500 range, which represents realistic
    /// thumbnail sizes used in the application.
    /// </summary>
    public static Arbitrary<ThumbnailSize> ThumbnailSizeArbitrary()
    {
        var gen =
            from size in Gen.Choose(50, 500)
            select new ThumbnailSize(size);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// **Property 8: 磁盘缓存清理**
    /// **Validates: Requirements 5.5**
    ///
    /// For any cached thumbnail, when calling CleanupDiskCacheAsync with the
    /// image path, the corresponding disk cache file should be deleted.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(DiskCacheCleanupPropertyTests) })]
    public void DiskCache_CleanupShouldDeleteCacheFile(ThumbnailSize thumbnailSize)
    {
        Exception? exception = null;

        var thread = new Thread(() =>
        {
            try
            {
                // Arrange: Create a real temp image file
                var imagePath = CreateTempImageFile();

                var thumbnailService = new ThumbnailService();
                thumbnailService.SetDiskCachePath(_diskCacheDirectory);

                // Act: Generate thumbnail to create the disk cache file
                var thumbnail = thumbnailService.GetThumbnailAsync(imagePath, thumbnailSize.Size).GetAwaiter().GetResult();

                // Verify cache file exists before cleanup
                var fileHash = FileHashHelper.ComputeHashAsync(imagePath).GetAwaiter().GetResult();
                var expectedFileName = $"{fileHash}_{thumbnailSize.Size}.jpg";
                var expectedFilePath = Path.Combine(_diskCacheDirectory, expectedFileName);

                File.Exists(expectedFilePath).Should().BeTrue(
                    $"cache file '{expectedFileName}' should exist before cleanup (size={thumbnailSize.Size})");

                // Act: Call CleanupDiskCacheAsync to remove the cache file
                thumbnailService.CleanupDiskCacheAsync(imagePath).GetAwaiter().GetResult();

                // Assert: Cache file should no longer exist
                File.Exists(expectedFilePath).Should().BeFalse(
                    $"cache file '{expectedFileName}' should be deleted after CleanupDiskCacheAsync (size={thumbnailSize.Size})");
            }
            catch (Exception ex)
            {
                exception = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception != null)
        {
            throw new AggregateException("STA thread test failed", exception);
        }
    }

    /// <summary>
    /// Creates a real temporary image file using WriteableBitmap and PngBitmapEncoder.
    /// Each call creates a unique file to avoid hash collisions between test iterations.
    /// </summary>
    private string CreateTempImageFile()
    {
        var imagePath = Path.Combine(_tempDirectory, $"test_image_{Guid.NewGuid():N}.png");

        // Create a small but valid image using WriteableBitmap
        var width = 100;
        var height = 100;
        var writeableBitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);

        // Fill with pixel data to make each image unique
        var stride = width * 4;
        var pixels = new byte[stride * height];
        var random = new Random(Guid.NewGuid().GetHashCode());
        random.NextBytes(pixels);
        writeableBitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);

        // Save as PNG file (valid image format that ThumbnailService can read)
        using var fileStream = new FileStream(imagePath, FileMode.Create, FileAccess.Write);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(writeableBitmap));
        encoder.Save(fileStream);

        return imagePath;
    }
}
