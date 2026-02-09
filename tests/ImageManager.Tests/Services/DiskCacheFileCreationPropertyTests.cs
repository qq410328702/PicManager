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
/// **Feature: image-manager-optimizations, Property 6: 磁盘缓存文件创建**
/// **Validates: Requirements 5.1, 5.3**
///
/// For any valid image file path and thumbnail size, after first thumbnail generation,
/// a cache file named {fileHash}_{size}.jpg should exist in the thumbnails/ directory.
///
/// This property verifies that ThumbnailService correctly creates disk cache files
/// with the expected naming convention using the file's SHA256 hash and the requested
/// thumbnail size.
/// </summary>
public class DiskCacheFileCreationPropertyTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _diskCacheDirectory;

    public DiskCacheFileCreationPropertyTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"DiskCacheFileCreation_{Guid.NewGuid():N}");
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
    /// **Property 6: 磁盘缓存文件创建**
    /// **Validates: Requirements 5.1, 5.3**
    ///
    /// For any valid image file path and thumbnail size, after first thumbnail
    /// generation, a cache file named {fileHash}_{size}.jpg should exist in
    /// the thumbnails/ directory.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(DiskCacheFileCreationPropertyTests) })]
    public void DiskCache_ShouldCreateCacheFile_WithCorrectName(ThumbnailSize thumbnailSize)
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

                // Act: Generate thumbnail (this should create a disk cache file)
                var thumbnail = thumbnailService.GetThumbnailAsync(imagePath, thumbnailSize.Size).GetAwaiter().GetResult();

                // Assert: Compute expected hash and verify cache file exists
                var fileHash = FileHashHelper.ComputeHashAsync(imagePath).GetAwaiter().GetResult();
                var expectedFileName = $"{fileHash}_{thumbnailSize.Size}.jpg";
                var expectedFilePath = Path.Combine(_diskCacheDirectory, expectedFileName);

                File.Exists(expectedFilePath).Should().BeTrue(
                    $"cache file '{expectedFileName}' should exist in thumbnails/ directory after first thumbnail generation (size={thumbnailSize.Size})");

                // Also verify the generated thumbnail is valid
                thumbnail.Should().NotBeNull("thumbnail should be generated successfully");
                thumbnail.PixelWidth.Should().BeGreaterThan(0, "thumbnail should have valid width");
                thumbnail.PixelHeight.Should().BeGreaterThan(0, "thumbnail should have valid height");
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
