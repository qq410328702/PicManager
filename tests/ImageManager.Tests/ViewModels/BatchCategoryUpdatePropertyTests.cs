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
/// **Feature: image-manager-optimizations, Property 14: 批量分类更新一致性**
/// **Validates: Requirements 11.3**
///
/// For any selected set of images and a target category, after executing batch change category,
/// all selected images' CategoryId should equal the target category's Id.
/// </summary>
public class BatchCategoryUpdatePropertyTests
{
    /// <summary>
    /// Represents a generated dataset: a list of images, the indices of selected images,
    /// and the target category to assign.
    /// </summary>
    public record BatchCategoryUpdateDataset(
        List<ImageInfo> AllImages,
        List<int> SelectedIndices,
        Category TargetCategory);

    /// <summary>
    /// FsCheck Arbitrary for generating random batch category update datasets.
    /// Generates lists of 1-20 images, randomly selects a non-empty subset,
    /// and generates a target category with a random Id and name.
    /// </summary>
    public static Arbitrary<BatchCategoryUpdateDataset> BatchCategoryUpdateDatasetArbitrary()
    {
        var gen =
            from totalCount in Gen.Choose(1, 20)
            from images in GenImageInfo().ListOf(totalCount)
            let imageList = images.Select((img, idx) =>
            {
                img.Id = idx + 1;
                img.FileName = $"img_{idx + 1}.jpg";
                img.FilePath = $"/original/img_{idx + 1}.jpg";
                img.StoragePath = $"/storage/img_{idx + 1}.jpg";
                img.FileHash = $"hash_{idx + 1}";
                return img;
            }).ToList()
            from selectCount in Gen.Choose(1, totalCount)
            from selectedIndices in Gen.Shuffle(Enumerable.Range(0, totalCount).ToArray())
                .Select(arr => arr.Take(selectCount).OrderBy(x => x).ToList())
            from categoryId in Gen.Choose(100, 999)
            from categoryNameSuffix in Gen.Choose(1, 1000)
            select new BatchCategoryUpdateDataset(
                imageList,
                selectedIndices,
                new Category
                {
                    Id = categoryId,
                    Name = $"Category_{categoryNameSuffix}",
                    CreatedAt = DateTime.UtcNow
                });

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
    /// IDialogService.ShowInputDialogAsync returns the target category name.
    /// ICategoryRepository.GetAllAsync returns a list containing the target category.
    /// IImageRepository.UpdateAsync succeeds.
    /// Populates Items and Images with the given image list, and selects the specified items.
    /// </summary>
    private static ThumbnailGridViewModel CreateViewModelWithSelection(
        BatchCategoryUpdateDataset dataset,
        out IImageRepository imageRepository)
    {
        var thumbnailService = Substitute.For<IThumbnailService>();
        var dialogService = Substitute.For<IDialogService>();
        imageRepository = Substitute.For<IImageRepository>();
        var searchService = Substitute.For<ISearchService>();
        var categoryRepository = Substitute.For<ICategoryRepository>();
        var tagRepository = Substitute.For<ITagRepository>();

        // ShowInputDialogAsync returns the target category name
        dialogService.ShowInputDialogAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(dataset.TargetCategory.Name);

        // GetAllAsync returns a list containing the target category
        categoryRepository.GetAllAsync().Returns(
            Task.FromResult(new List<Category> { dataset.TargetCategory }));

        // UpdateAsync succeeds
        imageRepository.UpdateAsync(Arg.Any<ImageInfo>()).Returns(Task.CompletedTask);

        var vm = new ThumbnailGridViewModel(
            thumbnailService, dialogService, imageRepository,
            searchService, categoryRepository, tagRepository);

        // Populate Images collection
        foreach (var img in dataset.AllImages)
        {
            vm.Images.Add(img);
        }

        // Populate Items collection with corresponding ThumbnailItems
        foreach (var img in dataset.AllImages)
        {
            vm.Items.Add(new ThumbnailItem
            {
                ImageId = img.Id,
                FileName = img.FileName,
                FilePath = img.StoragePath,
                FileSize = img.FileSize,
                ImportedAt = img.ImportedAt
            });
        }

        // Select the specified items using ToggleSelectionCommand
        foreach (var idx in dataset.SelectedIndices)
        {
            vm.ToggleSelectionCommand.Execute(vm.Items[idx]);
        }

        return vm;
    }

    /// <summary>
    /// **Property 14: 批量分类更新一致性 — All selected images' CategoryId equals target**
    /// **Validates: Requirements 11.3**
    ///
    /// For any selected set of images and a target category, after executing batch change category,
    /// all selected images' CategoryId should equal the target category's Id.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchCategoryUpdatePropertyTests) })]
    public void BatchChangeCategory_AllSelectedImagesShouldHaveTargetCategoryId(
        BatchCategoryUpdateDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out _);
        var selectedIds = dataset.SelectedIndices
            .Select(idx => dataset.AllImages[idx].Id)
            .ToHashSet();

        // Act
        vm.BatchChangeCategoryCommand.Execute(null);

        // Assert — all selected images in the Images collection should have the target CategoryId
        var selectedImages = vm.Images.Where(img => selectedIds.Contains(img.Id)).ToList();
        selectedImages.Should().AllSatisfy(img =>
            img.CategoryId.Should().Be(dataset.TargetCategory.Id,
                $"image {img.Id} should have CategoryId updated to target category {dataset.TargetCategory.Id}"));
    }

    /// <summary>
    /// **Property 14: 批量分类更新一致性 — UpdateAsync called for each selected image**
    /// **Validates: Requirements 11.3**
    ///
    /// For any selected set of images and a target category, after executing batch change category,
    /// IImageRepository.UpdateAsync should have been called once for each selected image.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchCategoryUpdatePropertyTests) })]
    public void BatchChangeCategory_ShouldCallUpdateAsyncForEachSelectedImage(
        BatchCategoryUpdateDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out var imageRepository);
        var selectedIds = dataset.SelectedIndices
            .Select(idx => dataset.AllImages[idx].Id)
            .ToHashSet();

        // Act
        vm.BatchChangeCategoryCommand.Execute(null);

        // Assert — UpdateAsync should have been called once for each selected image
        foreach (var id in selectedIds)
        {
            imageRepository.Received(1).UpdateAsync(
                Arg.Is<ImageInfo>(img => img.Id == id));
        }
    }

    /// <summary>
    /// **Property 14: 批量分类更新一致性 — Non-selected images' CategoryId unchanged**
    /// **Validates: Requirements 11.3**
    ///
    /// For any selected set of images and a target category, after executing batch change category,
    /// all non-selected images should retain their original CategoryId values.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchCategoryUpdatePropertyTests) })]
    public void BatchChangeCategory_NonSelectedImagesShouldRetainOriginalCategoryId(
        BatchCategoryUpdateDataset dataset)
    {
        // Arrange — capture original CategoryIds for non-selected images
        var selectedIndicesSet = dataset.SelectedIndices.ToHashSet();
        var originalCategoryIds = dataset.AllImages
            .Select((img, idx) => new { img.Id, img.CategoryId, Index = idx })
            .Where(x => !selectedIndicesSet.Contains(x.Index))
            .ToDictionary(x => x.Id, x => x.CategoryId);

        var vm = CreateViewModelWithSelection(dataset, out _);

        // Act
        vm.BatchChangeCategoryCommand.Execute(null);

        // Assert — non-selected images should retain their original CategoryId
        var nonSelectedImages = vm.Images
            .Where(img => originalCategoryIds.ContainsKey(img.Id))
            .ToList();

        nonSelectedImages.Should().AllSatisfy(img =>
            img.CategoryId.Should().Be(originalCategoryIds[img.Id],
                $"non-selected image {img.Id} should retain its original CategoryId"));
    }
}
