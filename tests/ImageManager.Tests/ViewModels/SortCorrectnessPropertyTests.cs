using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

/// <summary>
/// **Feature: image-manager-optimizations, Property 16: 排序正确性与集合不变性**
/// **Validates: Requirements 12.2, 12.4**
///
/// For any list of images and any sort mode, after sorting:
/// (1) The list length should be the same as before sorting
/// (2) The list should contain exactly the same set of images (by ImageId)
/// (3) Adjacent elements should satisfy the ordering relation for the chosen sort mode
/// </summary>
public class SortCorrectnessPropertyTests
{
    /// <summary>
    /// Represents a generated dataset: a list of ThumbnailItems and a SortMode to apply.
    /// </summary>
    public record SortDataset(List<ThumbnailItem> Items, SortMode Mode);

    /// <summary>
    /// FsCheck Arbitrary for generating random sort datasets.
    /// Generates lists of 1-30 ThumbnailItems with random FileNames, FileSizes, ImportedAt values,
    /// paired with a random SortMode.
    /// </summary>
    public static Arbitrary<SortDataset> SortDatasetArbitrary()
    {
        var gen =
            from count in Gen.Choose(1, 30)
            from items in GenThumbnailItem().ListOf(count)
            let itemList = items.Select((item, idx) =>
            {
                item.ImageId = idx + 1;
                return item;
            }).ToList()
            from mode in Gen.Elements(
                SortMode.ImportTimeDesc,
                SortMode.ImportTimeAsc,
                SortMode.FileNameAsc,
                SortMode.FileNameDesc,
                SortMode.FileSizeAsc,
                SortMode.FileSizeDesc)
            select new SortDataset(itemList, mode);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Generator for a single ThumbnailItem with random but valid data.
    /// </summary>
    private static Gen<ThumbnailItem> GenThumbnailItem()
    {
        return
            from suffix in Gen.Elements(".jpg", ".png", ".bmp", ".gif")
            from nameLength in Gen.Choose(1, 20)
            from nameChars in Gen.Elements(
                'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j',
                'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't',
                'u', 'v', 'w', 'x', 'y', 'z',
                'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I', 'J',
                '0', '1', '2', '3', '4', '5', '6', '7', '8', '9')
                .ListOf(nameLength)
            from fileSize in Gen.Choose(1, 100_000_000)
            from dayOffset in Gen.Choose(0, 3650)
            from hourOffset in Gen.Choose(0, 23)
            from minuteOffset in Gen.Choose(0, 59)
            let fileName = new string(nameChars.ToArray()) + suffix
            let importedAt = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                .AddDays(dayOffset)
                .AddHours(hourOffset)
                .AddMinutes(minuteOffset)
            select new ThumbnailItem
            {
                ImageId = 0, // Will be set by the dataset generator
                FileName = fileName,
                FilePath = $"/images/{fileName}",
                FileSize = fileSize,
                ImportedAt = importedAt
            };
    }

    /// <summary>
    /// Creates a ThumbnailGridViewModel with mocked dependencies (for testing).
    /// Populates Items with the given list.
    /// </summary>
    private static ThumbnailGridViewModel CreateViewModelWithItems(List<ThumbnailItem> items)
    {
        var vm = new ThumbnailGridViewModel(
            Substitute.For<IThumbnailService>(),
            Substitute.For<IDialogService>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ISearchService>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>());
        foreach (var item in items)
        {
            vm.Items.Add(item);
        }
        return vm;
    }

    /// <summary>
    /// **Property 16: 排序正确性与集合不变性 — Count preservation**
    /// **Validates: Requirements 12.4**
    ///
    /// For any list of images and any sort mode, after sorting,
    /// the list length should be the same as before sorting.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SortCorrectnessPropertyTests) })]
    public void Sort_ShouldPreserveItemCount(SortDataset dataset)
    {
        // Arrange
        var originalCount = dataset.Items.Count;
        var vm = CreateViewModelWithItems(dataset.Items);

        // Act
        vm.SortCommand.Execute(dataset.Mode);

        // Assert
        vm.Items.Count.Should().Be(originalCount,
            $"sorting by {dataset.Mode} should not change the number of items (was {originalCount})");
    }

    /// <summary>
    /// **Property 16: 排序正确性与集合不变性 — Set invariance**
    /// **Validates: Requirements 12.4**
    ///
    /// For any list of images and any sort mode, after sorting,
    /// the list should contain exactly the same set of ImageIds as before sorting.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SortCorrectnessPropertyTests) })]
    public void Sort_ShouldPreserveSameImageSet(SortDataset dataset)
    {
        // Arrange
        var originalIds = dataset.Items.Select(x => x.ImageId).OrderBy(x => x).ToList();
        var vm = CreateViewModelWithItems(dataset.Items);

        // Act
        vm.SortCommand.Execute(dataset.Mode);

        // Assert
        var sortedIds = vm.Items.Select(x => x.ImageId).OrderBy(x => x).ToList();
        sortedIds.Should().BeEquivalentTo(originalIds,
            $"sorting by {dataset.Mode} should not change the set of images");
    }

    /// <summary>
    /// **Property 16: 排序正确性与集合不变性 — Ordering correctness**
    /// **Validates: Requirements 12.2**
    ///
    /// For any list of images and any sort mode, after sorting,
    /// adjacent elements should satisfy the ordering relation for the chosen sort mode.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SortCorrectnessPropertyTests) })]
    public void Sort_AdjacentElementsShouldSatisfyOrderingRelation(SortDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithItems(dataset.Items);

        // Act
        vm.SortCommand.Execute(dataset.Mode);

        // Assert
        var sortedItems = vm.Items.ToList();
        for (int i = 0; i < sortedItems.Count - 1; i++)
        {
            var current = sortedItems[i];
            var next = sortedItems[i + 1];

            AssertAdjacentOrder(current, next, dataset.Mode, i);
        }
    }

    /// <summary>
    /// Asserts that two adjacent items satisfy the ordering relation for the given sort mode.
    /// </summary>
    private static void AssertAdjacentOrder(ThumbnailItem current, ThumbnailItem next, SortMode mode, int position)
    {
        switch (mode)
        {
            case SortMode.ImportTimeDesc:
                current.ImportedAt.Should().BeOnOrAfter(next.ImportedAt,
                    $"at position {position}-{position + 1}: ImportTimeDesc requires current.ImportedAt >= next.ImportedAt");
                break;

            case SortMode.ImportTimeAsc:
                current.ImportedAt.Should().BeOnOrBefore(next.ImportedAt,
                    $"at position {position}-{position + 1}: ImportTimeAsc requires current.ImportedAt <= next.ImportedAt");
                break;

            case SortMode.FileNameAsc:
                string.Compare(current.FileName, next.FileName, StringComparison.OrdinalIgnoreCase)
                    .Should().BeLessThanOrEqualTo(0,
                    $"at position {position}-{position + 1}: FileNameAsc requires current.FileName <= next.FileName " +
                    $"('{current.FileName}' vs '{next.FileName}')");
                break;

            case SortMode.FileNameDesc:
                string.Compare(current.FileName, next.FileName, StringComparison.OrdinalIgnoreCase)
                    .Should().BeGreaterThanOrEqualTo(0,
                    $"at position {position}-{position + 1}: FileNameDesc requires current.FileName >= next.FileName " +
                    $"('{current.FileName}' vs '{next.FileName}')");
                break;

            case SortMode.FileSizeAsc:
                current.FileSize.Should().BeLessThanOrEqualTo(next.FileSize,
                    $"at position {position}-{position + 1}: FileSizeAsc requires current.FileSize <= next.FileSize");
                break;

            case SortMode.FileSizeDesc:
                current.FileSize.Should().BeGreaterThanOrEqualTo(next.FileSize,
                    $"at position {position}-{position + 1}: FileSizeDesc requires current.FileSize >= next.FileSize");
                break;
        }
    }
}
