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
/// **Feature: image-manager-optimizations, Property 3: 预览导航状态正确性**
/// **Validates: Requirements 3.1, 3.2, 3.5, 3.6**
///
/// For any list containing at least one image and any valid index i:
/// - When i > 0, CanGoPrevious should be true
/// - When i &lt; list.Count - 1, CanGoNext should be true
/// - When i == 0, CanGoPrevious should be false
/// - When i == list.Count - 1, CanGoNext should be false
/// </summary>
public class PreviewNavigationStatePropertyTests
{
    /// <summary>
    /// Represents a generated dataset: a non-empty list of images and a valid index into that list.
    /// </summary>
    public record NavigationDataset(List<ImageInfo> Images, int Index);

    /// <summary>
    /// FsCheck Arbitrary for generating random navigation datasets.
    /// Generates lists of 1-20 ImageInfo items and a valid index within the list.
    /// </summary>
    public static Arbitrary<NavigationDataset> NavigationDatasetArbitrary()
    {
        var gen =
            from count in Gen.Choose(1, 20)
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
            from index in Gen.Choose(0, count - 1)
            select new NavigationDataset(imageList, index);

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
    /// </summary>
    private static ImagePreviewViewModel CreateViewModel()
    {
        var tagRepository = Substitute.For<ITagRepository>();
        var imageRepository = Substitute.For<IImageRepository>();
        var categoryRepository = Substitute.For<ICategoryRepository>();
        categoryRepository.GetAllAsync().Returns(new List<Category>());
        var dialogService = Substitute.For<IDialogService>();
        var searchService = Substitute.For<ISearchService>();

        return new ImagePreviewViewModel(tagRepository, imageRepository, categoryRepository, dialogService, searchService);
    }

    /// <summary>
    /// **Property 3: 预览导航状态正确性 — CanGoNext correctness**
    /// **Validates: Requirements 3.1, 3.6**
    ///
    /// For any non-empty image list and valid index i:
    /// - CanGoNext should be true when i &lt; list.Count - 1 (not the last image)
    /// - CanGoNext should be false when i == list.Count - 1 (the last image)
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(PreviewNavigationStatePropertyTests) })]
    public void SetImageList_CanGoNext_ShouldBeTrueOnlyWhenNotAtLastImage(NavigationDataset dataset)
    {
        // Arrange
        var vm = CreateViewModel();
        var expectedCanGoNext = dataset.Index < dataset.Images.Count - 1;

        // Act
        vm.SetImageList(dataset.Images, dataset.Index);

        // Assert
        vm.CanGoNext.Should().Be(expectedCanGoNext,
            $"with {dataset.Images.Count} images at index {dataset.Index}, " +
            $"CanGoNext should be {expectedCanGoNext} because index {(expectedCanGoNext ? "is not" : "is")} the last position");
    }

    /// <summary>
    /// **Property 3: 预览导航状态正确性 — CanGoPrevious correctness**
    /// **Validates: Requirements 3.2, 3.5**
    ///
    /// For any non-empty image list and valid index i:
    /// - CanGoPrevious should be true when i > 0 (not the first image)
    /// - CanGoPrevious should be false when i == 0 (the first image)
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(PreviewNavigationStatePropertyTests) })]
    public void SetImageList_CanGoPrevious_ShouldBeTrueOnlyWhenNotAtFirstImage(NavigationDataset dataset)
    {
        // Arrange
        var vm = CreateViewModel();
        var expectedCanGoPrevious = dataset.Index > 0;

        // Act
        vm.SetImageList(dataset.Images, dataset.Index);

        // Assert
        vm.CanGoPrevious.Should().Be(expectedCanGoPrevious,
            $"with {dataset.Images.Count} images at index {dataset.Index}, " +
            $"CanGoPrevious should be {expectedCanGoPrevious} because index {(expectedCanGoPrevious ? "is not" : "is")} the first position");
    }

    /// <summary>
    /// **Property 3: 预览导航状态正确性 — Combined navigation state**
    /// **Validates: Requirements 3.1, 3.2, 3.5, 3.6**
    ///
    /// For any non-empty image list and valid index i, both CanGoNext and CanGoPrevious
    /// should be correctly set simultaneously after calling SetImageList.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(PreviewNavigationStatePropertyTests) })]
    public void SetImageList_NavigationState_ShouldBeCorrectForBothDirections(NavigationDataset dataset)
    {
        // Arrange
        var vm = CreateViewModel();
        var expectedCanGoNext = dataset.Index < dataset.Images.Count - 1;
        var expectedCanGoPrevious = dataset.Index > 0;

        // Act
        vm.SetImageList(dataset.Images, dataset.Index);

        // Assert
        vm.CanGoNext.Should().Be(expectedCanGoNext,
            $"CanGoNext with {dataset.Images.Count} images at index {dataset.Index}");
        vm.CanGoPrevious.Should().Be(expectedCanGoPrevious,
            $"CanGoPrevious with {dataset.Images.Count} images at index {dataset.Index}");
        vm.CurrentIndex.Should().Be(dataset.Index,
            $"CurrentIndex should be set to {dataset.Index}");
    }
}
