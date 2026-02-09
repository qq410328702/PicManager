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
/// **Feature: image-manager-optimizations, Property 15: 批量标签添加一致性**
/// **Validates: Requirements 11.4**
///
/// For any selected set of images and a tag name, after executing batch add tag,
/// all selected images should have an association record with that tag.
/// </summary>
public class BatchTagAddPropertyTests
{
    /// <summary>
    /// Represents a generated dataset: a list of images, the indices of selected images,
    /// and the tag name to add.
    /// </summary>
    public record BatchTagAddDataset(
        List<ImageInfo> AllImages,
        List<int> SelectedIndices,
        string TagName,
        int TagId);

    /// <summary>
    /// FsCheck Arbitrary for generating random batch tag add datasets.
    /// Generates lists of 1-20 images, randomly selects a non-empty subset,
    /// and generates a tag name with a random Id.
    /// </summary>
    public static Arbitrary<BatchTagAddDataset> BatchTagAddDatasetArbitrary()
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
            from tagId in Gen.Choose(100, 999)
            from tagNameSuffix in Gen.Choose(1, 1000)
            select new BatchTagAddDataset(
                imageList,
                selectedIndices,
                $"Tag_{tagNameSuffix}",
                tagId);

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
    /// IDialogService.ShowInputDialogAsync returns the tag name.
    /// ITagRepository.GetOrCreateAsync returns a Tag with the specified Id.
    /// ITagRepository.AddImageTagAsync succeeds.
    /// Populates Items and Images with the given image list, and selects the specified items.
    /// </summary>
    private static ThumbnailGridViewModel CreateViewModelWithSelection(
        BatchTagAddDataset dataset,
        out ITagRepository tagRepository)
    {
        var thumbnailService = Substitute.For<IThumbnailService>();
        var dialogService = Substitute.For<IDialogService>();
        var imageRepository = Substitute.For<IImageRepository>();
        var searchService = Substitute.For<ISearchService>();
        var categoryRepository = Substitute.For<ICategoryRepository>();
        tagRepository = Substitute.For<ITagRepository>();

        // ShowInputDialogAsync returns the tag name
        dialogService.ShowInputDialogAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(dataset.TagName);

        // GetOrCreateAsync returns a Tag with the specified Id and name
        tagRepository.GetOrCreateAsync(dataset.TagName)
            .Returns(Task.FromResult(new Tag
            {
                Id = dataset.TagId,
                Name = dataset.TagName,
                CreatedAt = DateTime.UtcNow
            }));

        // AddImageTagAsync succeeds
        tagRepository.AddImageTagAsync(Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.CompletedTask);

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
    /// **Property 15: 批量标签添加一致性 — AddImageTagAsync called for each selected image with correct tagId**
    /// **Validates: Requirements 11.4**
    ///
    /// For any selected set of images and a tag name, after executing batch add tag,
    /// ITagRepository.AddImageTagAsync should have been called once for each selected image
    /// with the correct tagId.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchTagAddPropertyTests) })]
    public void BatchAddTag_ShouldCallAddImageTagAsyncForEachSelectedImage(
        BatchTagAddDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out var tagRepository);
        var selectedImageIds = dataset.SelectedIndices
            .Select(idx => dataset.AllImages[idx].Id)
            .ToHashSet();

        // Act
        vm.BatchAddTagCommand.Execute(null);

        // Assert — AddImageTagAsync should have been called once for each selected image
        foreach (var imageId in selectedImageIds)
        {
            tagRepository.Received(1).AddImageTagAsync(imageId, dataset.TagId);
        }
    }

    /// <summary>
    /// **Property 15: 批量标签添加一致性 — AddImageTagAsync not called for non-selected images**
    /// **Validates: Requirements 11.4**
    ///
    /// For any selected set of images and a tag name, after executing batch add tag,
    /// ITagRepository.AddImageTagAsync should NOT have been called for any non-selected image.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchTagAddPropertyTests) })]
    public void BatchAddTag_ShouldNotCallAddImageTagAsyncForNonSelectedImages(
        BatchTagAddDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out var tagRepository);
        var selectedIndicesSet = dataset.SelectedIndices.ToHashSet();
        var nonSelectedImageIds = dataset.AllImages
            .Select((img, idx) => new { img.Id, Index = idx })
            .Where(x => !selectedIndicesSet.Contains(x.Index))
            .Select(x => x.Id)
            .ToHashSet();

        // Act
        vm.BatchAddTagCommand.Execute(null);

        // Assert — AddImageTagAsync should NOT have been called for non-selected images
        foreach (var imageId in nonSelectedImageIds)
        {
            tagRepository.DidNotReceive().AddImageTagAsync(imageId, dataset.TagId);
        }
    }

    /// <summary>
    /// **Property 15: 批量标签添加一致性 — GetOrCreateAsync called with correct tag name**
    /// **Validates: Requirements 11.4**
    ///
    /// For any selected set of images and a tag name, after executing batch add tag,
    /// ITagRepository.GetOrCreateAsync should have been called exactly once with the tag name.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(BatchTagAddPropertyTests) })]
    public void BatchAddTag_ShouldCallGetOrCreateAsyncWithCorrectTagName(
        BatchTagAddDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithSelection(dataset, out var tagRepository);

        // Act
        vm.BatchAddTagCommand.Execute(null);

        // Assert — GetOrCreateAsync should have been called once with the tag name
        tagRepository.Received(1).GetOrCreateAsync(dataset.TagName);
    }
}
