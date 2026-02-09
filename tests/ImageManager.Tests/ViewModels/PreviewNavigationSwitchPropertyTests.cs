using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

/// <summary>
/// **Feature: image-manager-optimizations, Property 4: 预览导航切换正确性**
/// **Validates: Requirements 3.3, 3.4**
///
/// For any list containing at least two images and any valid index i:
/// - After executing GoNext (when i &lt; list.Count - 1), CurrentIndex should be i+1
///   and CurrentImageId should be images[i+1].Id
/// - After executing GoPrevious (when i &gt; 0), CurrentIndex should be i-1
///   and CurrentImageId should be images[i-1].Id
/// </summary>
public class PreviewNavigationSwitchPropertyTests
{
    /// <summary>
    /// Dataset for GoNext: list of 2-20 images and index i where i &lt; list.Count - 1.
    /// </summary>
    public record GoNextDataset(List<ImageInfo> Images, int Index);

    /// <summary>
    /// Dataset for GoPrevious: list of 2-20 images and index i where i &gt; 0.
    /// </summary>
    public record GoPreviousDataset(List<ImageInfo> Images, int Index);

    /// <summary>
    /// FsCheck Arbitrary for GoNextDataset.
    /// Generates lists of 2-20 images and a valid index i where i &lt; list.Count - 1.
    /// </summary>
    public static Arbitrary<GoNextDataset> GoNextDatasetArbitrary()
    {
        var gen =
            from count in Gen.Choose(2, 20)
            from images in GenImageInfo().ListOf(count)
            let imageList = images.Select((img, idx) => new ImageInfo
            {
                Id = idx + 1,
                FileName = img.FileName,
                FilePath = img.FilePath,
                StoragePath = img.StoragePath,
                FileSize = img.FileSize,
                Width = img.Width,
                Height = img.Height,
                FileHash = $"hash_{idx + 1}",
                ImportedAt = img.ImportedAt
            }).ToList()
            from index in Gen.Choose(0, count - 2) // i < list.Count - 1
            select new GoNextDataset(imageList, index);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// FsCheck Arbitrary for GoPreviousDataset.
    /// Generates lists of 2-20 images and a valid index i where i &gt; 0.
    /// </summary>
    public static Arbitrary<GoPreviousDataset> GoPreviousDatasetArbitrary()
    {
        var gen =
            from count in Gen.Choose(2, 20)
            from images in GenImageInfo().ListOf(count)
            let imageList = images.Select((img, idx) => new ImageInfo
            {
                Id = idx + 1,
                FileName = img.FileName,
                FilePath = img.FilePath,
                StoragePath = img.StoragePath,
                FileSize = img.FileSize,
                Width = img.Width,
                Height = img.Height,
                FileHash = $"hash_{idx + 1}",
                ImportedAt = img.ImportedAt
            }).ToList()
            from index in Gen.Choose(1, count - 1) // i > 0
            select new GoPreviousDataset(imageList, index);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Generator for a single ImageInfo with random but valid data.
    /// </summary>
    private static Gen<ImageInfo> GenImageInfo()
    {
        return
            from suffix in Gen.Elements(".jpg", ".png", ".bmp", ".gif")
            from width in Gen.Choose(100, 4000)
            from height in Gen.Choose(100, 4000)
            from fileSize in Gen.Choose(1024, 10_000_000)
            let uid = Guid.NewGuid().ToString("N")
            select new ImageInfo
            {
                Id = 0,
                FileName = $"img_{uid}{suffix}",
                FilePath = $"/images/img_{uid}{suffix}",
                StoragePath = $"/storage/img_{uid}{suffix}",
                FileSize = fileSize,
                Width = width,
                Height = height,
                FileHash = uid,
                ImportedAt = DateTime.UtcNow
            };
    }

    /// <summary>
    /// Creates an ImagePreviewViewModel with all dependencies mocked via NSubstitute.
    /// Mocks ITagRepository.GetTagsByImageAsync to return empty list and
    /// ICategoryRepository.GetAllAsync to return empty list, since LoadImageAsync
    /// calls these internally during navigation.
    /// </summary>
    private static ImagePreviewViewModel CreateViewModel()
    {
        var tagRepository = Substitute.For<ITagRepository>();
        tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        var imageRepository = Substitute.For<IImageRepository>();
        var categoryRepository = Substitute.For<ICategoryRepository>();
        categoryRepository.GetAllAsync().Returns(new List<Category>());

        var dialogService = Substitute.For<IDialogService>();
        var searchService = Substitute.For<ISearchService>();

        return new ImagePreviewViewModel(tagRepository, imageRepository, categoryRepository, dialogService, searchService);
    }

    /// <summary>
    /// **Property 4: 预览导航切换正确性 — GoNext switches to next image**
    /// **Validates: Requirements 3.3**
    ///
    /// For any list of 2-20 images and valid index i where i &lt; list.Count - 1,
    /// after executing GoNextCommand, CurrentIndex should be i+1 and
    /// CurrentImageId should be images[i+1].Id.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(PreviewNavigationSwitchPropertyTests) })]
    public async Task GoNext_ShouldSwitchToNextImage(GoNextDataset dataset)
    {
        // Arrange
        var vm = CreateViewModel();
        vm.SetImageList(dataset.Images, dataset.Index);

        var expectedIndex = dataset.Index + 1;
        var expectedImageId = dataset.Images[expectedIndex].Id;

        // Act
        await vm.GoNextCommand.ExecuteAsync(null);

        // Assert
        vm.CurrentIndex.Should().Be(expectedIndex,
            $"after GoNext from index {dataset.Index} in a list of {dataset.Images.Count} images, " +
            $"CurrentIndex should advance to {expectedIndex}");
        vm.CurrentImageId.Should().Be(expectedImageId,
            $"after GoNext from index {dataset.Index}, " +
            $"CurrentImageId should be the Id of image at index {expectedIndex} (Id={expectedImageId})");
    }

    /// <summary>
    /// **Property 4: 预览导航切换正确性 — GoPrevious switches to previous image**
    /// **Validates: Requirements 3.4**
    ///
    /// For any list of 2-20 images and valid index i where i &gt; 0,
    /// after executing GoPreviousCommand, CurrentIndex should be i-1 and
    /// CurrentImageId should be images[i-1].Id.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(PreviewNavigationSwitchPropertyTests) })]
    public async Task GoPrevious_ShouldSwitchToPreviousImage(GoPreviousDataset dataset)
    {
        // Arrange
        var vm = CreateViewModel();
        vm.SetImageList(dataset.Images, dataset.Index);

        var expectedIndex = dataset.Index - 1;
        var expectedImageId = dataset.Images[expectedIndex].Id;

        // Act
        await vm.GoPreviousCommand.ExecuteAsync(null);

        // Assert
        vm.CurrentIndex.Should().Be(expectedIndex,
            $"after GoPrevious from index {dataset.Index} in a list of {dataset.Images.Count} images, " +
            $"CurrentIndex should go back to {expectedIndex}");
        vm.CurrentImageId.Should().Be(expectedImageId,
            $"after GoPrevious from index {dataset.Index}, " +
            $"CurrentImageId should be the Id of image at index {expectedIndex} (Id={expectedImageId})");
    }
}
