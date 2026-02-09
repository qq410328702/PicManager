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
/// **Feature: image-manager-optimizations, Property 13: 批量删除完整性**
/// **Validates: Requirements 11.2**
///
/// For any selected set of images, after executing batch delete,
/// all selected images' metadata records should be removed from the database
/// (i.e., removed from Items and Images collections), and remaining items should be untouched.
/// </summary>
public class BatchDeletePropertyTests
{
    /// <summary>
    /// Represents a generated dataset: a list of images and the indices of selected images.
    /// </summary>
    public record BatchDeleteDataset(List<ImageInfo> AllImages, List<int> SelectedIndices);

    /// <summary>
    /// FsCheck Arbitrary for generating random batch delete datasets.
    /// Generates lists of 1-20 images, then randomly selects a non-empty subset (1 to all).
    /// </summary>
    public static Arbitrary<BatchDeleteDataset> BatchDeleteDatasetArbitrary()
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
            select new BatchDeleteDataset(imageList, selectedIndices);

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
                ImportedAt = DateTime.UtcNow.AddDays(-dayOffset)
            };
    }

    /// <summary>
    /// Creates a ThumbnailGridViewModel with all dependencies mocked via NSubstitute.
    /// IDialogService.ShowConfirmDeleteDialogAsync returns true (auto-confirm).
    /// IImageRepository.DeleteAsync returns Task.CompletedTask (succeeds).
    /// Populates Items and Images with the given image list, and selects the specified items.
    /// </summary>
    private static ThumbnailGridViewModel CreateViewModelWithSelection(
        BatchDeleteDataset dataset,
        out IImageRepository imageRepository)
    {
        var thumbnailService = Substitute.For<IThumbnailService>();
        var dialogService = Substitute.For<IDialogService>();
        imageRepository = Substitute.For<IImageRepository>();
        var searchService = Substitute.For<ISearchService>();
        var categoryRepository = Substitute.For<ICategoryRepository>();
        var tagRepository = Substitute.For<ITagRepository>();

        // Auto-confirm delete dialog
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(true);

        // DeleteAsync succeeds
        imageRepository.DeleteAsync(Arg.Any<int>()).Returns(Task.CompletedTask);

        // CleanupDiskCacheAsync succeeds
        thumbnailService.CleanupDiskCacheAsync(Arg.Any<string>()).Returns(Task.CompletedTask);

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
    /// **Property 13: 批量删除完整性 — Selected items removed from Items**
    /// **Validates: Requirements 11.2**
    ///
    /// For any selected set of images, after executing batch delete,
    /// none of the selected images' ImageIds should remain in the Items collection.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchDeletePropertyTests) })]
    public void BatchDelete_SelectedItemsShouldBeRemovedFromItems(BatchDeleteDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out _);
        var selectedIds = dataset.SelectedIndices
            .Select(idx => dataset.AllImages[idx].Id)
            .ToHashSet();

        // Act
        vm.BatchDeleteCommand.Execute(null);

        // Assert
        var remainingIds = vm.Items.Select(i => i.ImageId).ToHashSet();
        remainingIds.Should().NotContain(
            id => selectedIds.Contains(id),
            "all selected images should be removed from Items after batch delete");
    }

    /// <summary>
    /// **Property 13: 批量删除完整性 — Selected items removed from Images**
    /// **Validates: Requirements 11.2**
    ///
    /// For any selected set of images, after executing batch delete,
    /// none of the selected images' Ids should remain in the Images collection.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchDeletePropertyTests) })]
    public void BatchDelete_SelectedItemsShouldBeRemovedFromImages(BatchDeleteDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out _);
        var selectedIds = dataset.SelectedIndices
            .Select(idx => dataset.AllImages[idx].Id)
            .ToHashSet();

        // Act
        vm.BatchDeleteCommand.Execute(null);

        // Assert
        var remainingImageIds = vm.Images.Select(i => i.Id).ToHashSet();
        remainingImageIds.Should().NotContain(
            id => selectedIds.Contains(id),
            "all selected images should be removed from Images after batch delete");
    }

    /// <summary>
    /// **Property 13: 批量删除完整性 — Remaining items untouched**
    /// **Validates: Requirements 11.2**
    ///
    /// For any selected set of images, after executing batch delete,
    /// all non-selected images should still be present in the Items collection.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchDeletePropertyTests) })]
    public void BatchDelete_RemainingItemsShouldBeUntouched(BatchDeleteDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out _);
        var selectedIndicesSet = dataset.SelectedIndices.ToHashSet();
        var expectedRemainingIds = dataset.AllImages
            .Where((_, idx) => !selectedIndicesSet.Contains(idx))
            .Select(img => img.Id)
            .OrderBy(id => id)
            .ToList();

        // Act
        vm.BatchDeleteCommand.Execute(null);

        // Assert
        var actualRemainingIds = vm.Items
            .Select(i => i.ImageId)
            .OrderBy(id => id)
            .ToList();
        actualRemainingIds.Should().BeEquivalentTo(expectedRemainingIds,
            "non-selected images should remain in Items after batch delete");
    }

    /// <summary>
    /// **Property 13: 批量删除完整性 — DeleteAsync called for each selected item**
    /// **Validates: Requirements 11.2**
    ///
    /// For any selected set of images, after executing batch delete,
    /// IImageRepository.DeleteAsync should have been called once for each selected image's Id.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchDeletePropertyTests) })]
    public void BatchDelete_ShouldCallDeleteAsyncForEachSelectedItem(BatchDeleteDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out var imageRepository);
        var selectedIds = dataset.SelectedIndices
            .Select(idx => dataset.AllImages[idx].Id)
            .ToList();

        // Act
        vm.BatchDeleteCommand.Execute(null);

        // Assert
        foreach (var id in selectedIds)
        {
            imageRepository.Received(1).DeleteAsync(id);
        }
    }
}
