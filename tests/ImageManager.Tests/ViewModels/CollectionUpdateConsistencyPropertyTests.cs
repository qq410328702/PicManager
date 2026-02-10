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
/// **Feature: image-manager-optimizations-v2, Property 1: 集合更新后内容一致性**
/// **Validates: Requirements 3.3**
///
/// For any image list, after calling UpdateImages, the Items collection's ImageId set
/// should be exactly equal to the input image list's Id set (same elements, same count).
/// </summary>
public class CollectionUpdateConsistencyPropertyTests
{
    /// <summary>
    /// FsCheck Arbitrary for generating random ImageInfo lists with varying sizes (0-50).
    /// Each ImageInfo has a unique Id within the list.
    /// </summary>
    public static Arbitrary<List<ImageInfo>> ImageInfoListArbitrary()
    {
        var gen =
            from count in Gen.Choose(0, 50)
            from images in GenImageInfo().ListOf(count)
            let imageList = images.Select((img, idx) =>
            {
                img.Id = idx + 1;
                img.FileName = $"img_{idx + 1}.jpg";
                img.FilePath = $"/original/img_{idx + 1}.jpg";
                img.StoragePath = $"/storage/img_{idx + 1}.jpg";
                img.FileHash = $"hash_{idx + 1}";
                return img;
            }).ToList()
            select imageList;

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Generator for a single ImageInfo with random but valid data.
    /// </summary>
    private static Gen<ImageInfo> GenImageInfo()
    {
        return
            from fileSize in Gen.Choose(1024, 10_000_000)
            from width in Gen.Choose(100, 4000)
            from height in Gen.Choose(100, 4000)
            from dayOffset in Gen.Choose(0, 3650)
            from categoryId in Gen.Choose(1, 50)
            select new ImageInfo
            {
                Id = 0,
                FileName = string.Empty,
                FilePath = string.Empty,
                StoragePath = string.Empty,
                FileSize = fileSize,
                Width = width,
                Height = height,
                FileHash = string.Empty,
                ImportedAt = DateTime.UtcNow.AddDays(-dayOffset),
                CategoryId = categoryId
            };
    }

    /// <summary>
    /// Creates a ThumbnailGridViewModel with all dependencies mocked via NSubstitute.
    /// </summary>
    private static ThumbnailGridViewModel CreateViewModel()
    {
        var thumbnailService = Substitute.For<IThumbnailService>();
        var dialogService = Substitute.For<IDialogService>();
        var imageRepository = Substitute.For<IImageRepository>();
        var searchService = Substitute.For<ISearchService>();
        var categoryRepository = Substitute.For<ICategoryRepository>();
        var tagRepository = Substitute.For<ITagRepository>();

        return new ThumbnailGridViewModel(
            thumbnailService, dialogService, imageRepository,
            searchService, categoryRepository, tagRepository);
    }

    /// <summary>
    /// **Property 1: 集合更新后内容一致性 — Items ImageId set equals input Id set**
    /// **Validates: Requirements 3.3**
    ///
    /// For any image list, after calling UpdateImages, the Items collection's ImageId set
    /// should be exactly equal to the input image list's Id set (same elements, same count).
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(CollectionUpdateConsistencyPropertyTests) })]
    public void UpdateImages_ItemsImageIdSet_ShouldMatchInputIdSet(List<ImageInfo> imageList)
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        vm.UpdateImages(imageList);

        // Assert — Items.Select(i => i.ImageId) should match imageList.Select(i => i.Id)
        var expectedIds = imageList.Select(i => i.Id).ToList();
        var actualIds = vm.Items.Select(i => i.ImageId).ToList();

        // Same count
        actualIds.Should().HaveCount(expectedIds.Count);

        // Same elements (as multisets — order may differ due to ApplySort)
        actualIds.OrderBy(x => x).Should().Equal(expectedIds.OrderBy(x => x));
    }

    /// <summary>
    /// **Property 1: 集合更新后内容一致性 — Items count equals input count**
    /// **Validates: Requirements 3.3**
    ///
    /// For any image list, after calling UpdateImages, the Items collection count
    /// should equal the input image list count.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(CollectionUpdateConsistencyPropertyTests) })]
    public void UpdateImages_ItemsCount_ShouldMatchInputCount(List<ImageInfo> imageList)
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        vm.UpdateImages(imageList);

        // Assert
        vm.Items.Should().HaveCount(imageList.Count);
    }
}
