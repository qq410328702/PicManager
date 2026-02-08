using System.IO;
using System.Windows.Media.Imaging;
using FluentAssertions;
using ImageManager.Services;

namespace ImageManager.Tests.Services;

public class ThumbnailServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly List<string> _tempFiles = new();

    public ThumbnailServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"ThumbnailTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            if (File.Exists(file))
                File.Delete(file);
        }

        if (Directory.Exists(_tempDirectory))
            Directory.Delete(_tempDirectory, recursive: true);
    }

    /// <summary>
    /// Creates a minimal valid BMP file (1x1 pixel, 24-bit) for testing.
    /// </summary>
    private string CreateMinimalBmpFile(string? fileName = null, byte pixelBlue = 0xFF)
    {
        fileName ??= $"test_{Guid.NewGuid():N}.bmp";
        var filePath = Path.Combine(_tempDirectory, fileName);

        var bmpData = new byte[58];

        // BMP Header
        bmpData[0] = 0x42; // 'B'
        bmpData[1] = 0x4D; // 'M'
        BitConverter.GetBytes(58).CopyTo(bmpData, 2);   // File size
        BitConverter.GetBytes(54).CopyTo(bmpData, 10);  // Pixel data offset

        // DIB Header (BITMAPINFOHEADER)
        BitConverter.GetBytes(40).CopyTo(bmpData, 14);  // DIB header size
        BitConverter.GetBytes(1).CopyTo(bmpData, 18);   // Width
        BitConverter.GetBytes(1).CopyTo(bmpData, 22);   // Height
        BitConverter.GetBytes((short)1).CopyTo(bmpData, 26);  // Color planes
        BitConverter.GetBytes((short)24).CopyTo(bmpData, 28); // Bits per pixel

        // Pixel data
        bmpData[54] = pixelBlue;
        bmpData[55] = 0x00;
        bmpData[56] = 0x00;
        bmpData[57] = 0x00;

        File.WriteAllBytes(filePath, bmpData);
        _tempFiles.Add(filePath);
        return filePath;
    }

    // --- Constructor Tests ---

    [Fact]
    public void Constructor_WithDefaultMaxCacheSize_ShouldNotThrow()
    {
        var service = new ThumbnailService();
        service.Should().NotBeNull();
    }

    [Fact]
    public void Constructor_WithCustomMaxCacheSize_ShouldNotThrow()
    {
        var service = new ThumbnailService(maxCacheSize: 100);
        service.Should().NotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-100)]
    public void Constructor_WithInvalidMaxCacheSize_ShouldThrow(int invalidSize)
    {
        var act = () => new ThumbnailService(maxCacheSize: invalidSize);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // --- GetThumbnailAsync Validation Tests ---

    [Fact]
    public async Task GetThumbnailAsync_WithNullPath_ShouldThrow()
    {
        var service = new ThumbnailService();
        var act = () => service.GetThumbnailAsync(null!);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GetThumbnailAsync_WithEmptyPath_ShouldThrow()
    {
        var service = new ThumbnailService();
        var act = () => service.GetThumbnailAsync("");
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GetThumbnailAsync_WithWhitespacePath_ShouldThrow()
    {
        var service = new ThumbnailService();
        var act = () => service.GetThumbnailAsync("   ");
        await act.Should().ThrowAsync<ArgumentException>();
    }

    // --- GetThumbnailAsync STA Thread Tests ---
    // BitmapImage requires STA thread. These tests use [STAThread] via a helper.

    [Fact]
    public void GetThumbnailAsync_ShouldReturnBitmapImage()
    {
        RunOnStaThread(async () =>
        {
            var bmpFile = CreateMinimalBmpFile("thumb_test.bmp");
            var service = new ThumbnailService();

            var result = await service.GetThumbnailAsync(bmpFile, size: 100);

            result.Should().NotBeNull();
            result.Should().BeOfType<BitmapImage>();
            result.IsFrozen.Should().BeTrue("thumbnail should be frozen for cross-thread access");
        });
    }

    [Fact]
    public void GetThumbnailAsync_ShouldReturnCachedInstance()
    {
        RunOnStaThread(async () =>
        {
            var bmpFile = CreateMinimalBmpFile("cache_test.bmp");
            var service = new ThumbnailService();

            var first = await service.GetThumbnailAsync(bmpFile, size: 100);
            var second = await service.GetThumbnailAsync(bmpFile, size: 100);

            // Should return the exact same cached instance
            ReferenceEquals(first, second).Should().BeTrue("second call should return cached instance");
        });
    }

    [Fact]
    public void GetThumbnailAsync_DifferentSizes_ShouldReturnDifferentInstances()
    {
        RunOnStaThread(async () =>
        {
            var bmpFile = CreateMinimalBmpFile("size_test.bmp");
            var service = new ThumbnailService();

            var small = await service.GetThumbnailAsync(bmpFile, size: 50);
            var large = await service.GetThumbnailAsync(bmpFile, size: 200);

            // Different sizes should produce different cache entries
            ReferenceEquals(small, large).Should().BeFalse("different sizes should produce different thumbnails");
        });
    }

    // --- ClearCache Tests ---

    [Fact]
    public void ClearCache_ShouldRemoveAllCachedEntries()
    {
        RunOnStaThread(async () =>
        {
            var bmpFile = CreateMinimalBmpFile("clear_test.bmp");
            var service = new ThumbnailService();

            var first = await service.GetThumbnailAsync(bmpFile, size: 100);
            service.ClearCache();
            var second = await service.GetThumbnailAsync(bmpFile, size: 100);

            // After clearing cache, a new instance should be generated
            ReferenceEquals(first, second).Should().BeFalse("after ClearCache, a new instance should be created");
        });
    }

    [Fact]
    public void ClearCache_OnEmptyCache_ShouldNotThrow()
    {
        var service = new ThumbnailService();
        var act = () => service.ClearCache();
        act.Should().NotThrow();
    }

    // --- EvictFromCache Tests ---

    [Fact]
    public void EvictFromCache_ShouldRemoveSpecificEntry()
    {
        RunOnStaThread(async () =>
        {
            var bmpFile1 = CreateMinimalBmpFile("evict1.bmp");
            var bmpFile2 = CreateMinimalBmpFile("evict2.bmp", pixelBlue: 0x80);
            var service = new ThumbnailService();

            var thumb1First = await service.GetThumbnailAsync(bmpFile1, size: 100);
            var thumb2First = await service.GetThumbnailAsync(bmpFile2, size: 100);

            // Evict only bmpFile1
            service.EvictFromCache(bmpFile1);

            // bmpFile1 should get a new instance
            var thumb1Second = await service.GetThumbnailAsync(bmpFile1, size: 100);
            ReferenceEquals(thumb1First, thumb1Second).Should().BeFalse("evicted entry should produce new instance");

            // bmpFile2 should still be cached
            var thumb2Second = await service.GetThumbnailAsync(bmpFile2, size: 100);
            ReferenceEquals(thumb2First, thumb2Second).Should().BeTrue("non-evicted entry should still be cached");
        });
    }

    [Fact]
    public void EvictFromCache_ShouldRemoveAllSizesForPath()
    {
        RunOnStaThread(async () =>
        {
            var bmpFile = CreateMinimalBmpFile("evict_sizes.bmp");
            var service = new ThumbnailService();

            var small = await service.GetThumbnailAsync(bmpFile, size: 50);
            var large = await service.GetThumbnailAsync(bmpFile, size: 200);

            service.EvictFromCache(bmpFile);

            var smallAfter = await service.GetThumbnailAsync(bmpFile, size: 50);
            var largeAfter = await service.GetThumbnailAsync(bmpFile, size: 200);

            ReferenceEquals(small, smallAfter).Should().BeFalse("all sizes should be evicted");
            ReferenceEquals(large, largeAfter).Should().BeFalse("all sizes should be evicted");
        });
    }

    [Fact]
    public void EvictFromCache_NonExistentPath_ShouldNotThrow()
    {
        var service = new ThumbnailService();
        var act = () => service.EvictFromCache("nonexistent_path.bmp");
        act.Should().NotThrow();
    }

    // --- LRU Eviction Tests ---

    [Fact]
    public void LruEviction_ShouldEvictLeastRecentlyUsed()
    {
        RunOnStaThread(async () =>
        {
            // Create a service with max cache size of 2
            var service = new ThumbnailService(maxCacheSize: 2);

            var bmp1 = CreateMinimalBmpFile("lru1.bmp", pixelBlue: 0x10);
            var bmp2 = CreateMinimalBmpFile("lru2.bmp", pixelBlue: 0x20);
            var bmp3 = CreateMinimalBmpFile("lru3.bmp", pixelBlue: 0x30);

            var thumb1 = await service.GetThumbnailAsync(bmp1, size: 100);
            var thumb2 = await service.GetThumbnailAsync(bmp2, size: 100);

            // Cache is now full (2 items). Adding bmp3 should evict bmp1 (LRU)
            var thumb3 = await service.GetThumbnailAsync(bmp3, size: 100);

            // bmp1 should have been evicted (new instance)
            var thumb1Again = await service.GetThumbnailAsync(bmp1, size: 100);
            ReferenceEquals(thumb1, thumb1Again).Should().BeFalse("LRU item should have been evicted");

            // bmp3 should still be cached
            var thumb3Again = await service.GetThumbnailAsync(bmp3, size: 100);
            ReferenceEquals(thumb3, thumb3Again).Should().BeTrue("recently added item should still be cached");
        });
    }

    [Fact]
    public void LruEviction_AccessShouldUpdateRecency()
    {
        RunOnStaThread(async () =>
        {
            // Create a service with max cache size of 2
            var service = new ThumbnailService(maxCacheSize: 2);

            var bmp1 = CreateMinimalBmpFile("recency1.bmp", pixelBlue: 0x10);
            var bmp2 = CreateMinimalBmpFile("recency2.bmp", pixelBlue: 0x20);
            var bmp3 = CreateMinimalBmpFile("recency3.bmp", pixelBlue: 0x30);

            var thumb1 = await service.GetThumbnailAsync(bmp1, size: 100);
            var thumb2 = await service.GetThumbnailAsync(bmp2, size: 100);

            // Access bmp1 again to make it most recently used
            await service.GetThumbnailAsync(bmp1, size: 100);

            // Now add bmp3 - should evict bmp2 (LRU), not bmp1
            await service.GetThumbnailAsync(bmp3, size: 100);

            // bmp1 should still be cached (was accessed recently)
            var thumb1Again = await service.GetThumbnailAsync(bmp1, size: 100);
            ReferenceEquals(thumb1, thumb1Again).Should().BeTrue("recently accessed item should not be evicted");

            // bmp2 should have been evicted
            var thumb2Again = await service.GetThumbnailAsync(bmp2, size: 100);
            ReferenceEquals(thumb2, thumb2Again).Should().BeFalse("LRU item should have been evicted");
        });
    }

    // --- Helper to run async code on STA thread ---

    private static void RunOnStaThread(Func<Task> action)
    {
        Exception? exception = null;

        var thread = new Thread(() =>
        {
            try
            {
                action().GetAwaiter().GetResult();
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
}
