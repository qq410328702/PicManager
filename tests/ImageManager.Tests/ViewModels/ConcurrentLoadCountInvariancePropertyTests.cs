using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using System.IO;
using System.Windows.Media.Imaging;

namespace ImageManager.Tests.ViewModels;

/// <summary>
/// **Feature: image-manager-optimizations, Property 2: 并发缩略图加载数量不变性**
/// **Validates: Requirements 2.3**
///
/// For any list of N images, after concurrent loading completes, the total number of
/// ThumbnailItems in the grid should equal N (regardless of how many succeed or fail).
/// </summary>
public class ConcurrentLoadCountInvariancePropertyTests
{
    /// <summary>
    /// Represents a generated image with a flag indicating whether its thumbnail load should succeed or fail.
    /// </summary>
    public record ImageWithOutcome(
        int Id,
        string FileName,
        string StoragePath,
        bool ShouldSucceed);

    /// <summary>
    /// Represents a generated dataset of images with random success/failure outcomes.
    /// </summary>
    public record ConcurrentLoadDataset(List<ImageWithOutcome> Images);

    /// <summary>
    /// FsCheck Arbitrary for generating random concurrent load datasets (0 to 50 images).
    /// Each image randomly succeeds or fails during thumbnail loading.
    /// </summary>
    public static Arbitrary<ConcurrentLoadDataset> ConcurrentLoadDatasetArbitrary()
    {
        var singleImageGen =
            from suffix in Gen.Elements(".jpg", ".png", ".bmp", ".gif")
            from shouldSucceed in Gen.Elements(true, false)
            let uid = Guid.NewGuid().ToString("N")
            select new ImageWithOutcome(
                0,
                $"img_{uid}{suffix}",
                $"/storage/img_{uid}{suffix}",
                shouldSucceed);

        var gen =
            from count in Gen.Choose(0, 50)
            from images in singleImageGen.ListOf(count)
            let indexedImages = images.Select((img, idx) => img with { Id = idx + 1 }).ToList()
            select new ConcurrentLoadDataset(indexedImages);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Converts generated ImageWithOutcome records to ImageInfo model objects.
    /// </summary>
    private static List<ImageInfo> ToImageInfoList(List<ImageWithOutcome> images)
    {
        return images.Select(d => new ImageInfo
        {
            Id = d.Id,
            FileName = d.FileName,
            FilePath = d.StoragePath,
            StoragePath = d.StoragePath,
            FileSize = 1024,
            Width = 100,
            Height = 100,
            FileHash = $"hash_{d.Id}",
            ImportedAt = DateTime.UtcNow
        }).ToList();
    }

    /// <summary>
    /// Creates a mock IThumbnailService that randomly succeeds or throws for each image
    /// based on the ShouldSucceed flag in the dataset.
    /// </summary>
    private static IThumbnailService CreateMockThumbnailService(List<ImageWithOutcome> images)
    {
        var thumbnailService = Substitute.For<IThumbnailService>();

        foreach (var image in images)
        {
            if (image.ShouldSucceed)
            {
                // Return a valid BitmapImage for successful loads
                thumbnailService.GetThumbnailAsync(image.StoragePath, Arg.Any<int>())
                    .Returns(callInfo =>
                    {
                        var bmp = new BitmapImage();
                        return Task.FromResult(bmp);
                    });
            }
            else
            {
                // Throw an exception for failed loads
                thumbnailService.GetThumbnailAsync(image.StoragePath, Arg.Any<int>())
                    .ThrowsAsync(new IOException($"Failed to load thumbnail for {image.StoragePath}"));
            }
        }

        return thumbnailService;
    }

    /// <summary>
    /// **Property 2: 并发缩略图加载数量不变性**
    /// **Validates: Requirements 2.3**
    ///
    /// For any list of N images, after calling UpdateImages on ThumbnailGridViewModel
    /// (which triggers concurrent thumbnail loading), the total number of ThumbnailItems
    /// in the grid should equal N, regardless of how many thumbnails succeed or fail.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ConcurrentLoadCountInvariancePropertyTests) })]
    public void ConcurrentLoad_ItemsCount_ShouldEqualInputCount_RegardlessOfFailures(ConcurrentLoadDataset dataset)
    {
        // Arrange
        var thumbnailService = CreateMockThumbnailService(dataset.Images);
        var vm = new ThumbnailGridViewModel(
            thumbnailService,
            Substitute.For<IDialogService>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ISearchService>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>());
        var imageInfoList = ToImageInfoList(dataset.Images);
        var expectedCount = dataset.Images.Count;

        // Act
        vm.UpdateImages(imageInfoList);

        // Assert — the core property: Items count == N regardless of success/failure
        vm.Items.Should().HaveCount(expectedCount,
            $"after concurrent loading, ThumbnailItems count should equal the input count ({expectedCount}), " +
            $"regardless of individual thumbnail load success or failure");
    }

    /// <summary>
    /// **Property 2: 并发缩略图加载数量不变性 — async completion path**
    /// **Validates: Requirements 2.3**
    ///
    /// For any list of N images, after concurrent loading fully completes (awaiting the
    /// async operation), the total number of ThumbnailItems should still equal N.
    /// This verifies that the async concurrent loading does not remove or add items.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ConcurrentLoadCountInvariancePropertyTests) })]
    public async Task ConcurrentLoad_AfterAsyncCompletion_ItemsCount_ShouldEqualInputCount(ConcurrentLoadDataset dataset)
    {
        // Arrange
        var thumbnailService = CreateMockThumbnailService(dataset.Images);
        var vm = new ThumbnailGridViewModel(
            thumbnailService,
            Substitute.For<IDialogService>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ISearchService>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>());
        var imageInfoList = ToImageInfoList(dataset.Images);
        var expectedCount = dataset.Images.Count;

        // Act — call UpdateImages which fires async loading, then wait for it to settle
        vm.UpdateImages(imageInfoList);

        // Give async loading time to complete (concurrent tasks with semaphore)
        await Task.Delay(500);

        // Assert — after async completion, Items count should still equal N
        vm.Items.Should().HaveCount(expectedCount,
            $"after concurrent loading completes, ThumbnailItems count should still equal {expectedCount}");

        // Also verify that Images collection count is consistent
        vm.Images.Should().HaveCount(expectedCount,
            $"Images collection count should also equal {expectedCount}");
    }
}
