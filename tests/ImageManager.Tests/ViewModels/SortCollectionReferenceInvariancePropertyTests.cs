using System.Collections.ObjectModel;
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
/// **Feature: image-manager-optimizations-v2, Property 2: 排序后集合引用不变性**
/// **Validates: Requirements 3.1**
///
/// For any non-empty image list and any sort mode, after calling Sort:
/// 1. The Items collection should be the SAME ObservableCollection instance (reference equality)
/// 2. The Items collection should contain the exact same set of elements as before sorting
/// </summary>
public class SortCollectionReferenceInvariancePropertyTests
{
    /// <summary>
    /// Represents a generated dataset: a list of ThumbnailItems and a SortMode to apply.
    /// </summary>
    public record SortDataset(List<ThumbnailItem> Items, SortMode Mode);

    /// <summary>
    /// FsCheck Arbitrary for generating random sort datasets.
    /// Generates non-empty lists of 1-30 ThumbnailItems with random data,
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
                ImageId = 0,
                FileName = fileName,
                FilePath = $"/images/{fileName}",
                FileSize = fileSize,
                ImportedAt = importedAt
            };
    }

    /// <summary>
    /// Creates a ThumbnailGridViewModel with all dependencies mocked via NSubstitute,
    /// and populates Items with the given list.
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
    /// **Property 2: 排序后集合引用不变性 — Items reference equality**
    /// **Validates: Requirements 3.1**
    ///
    /// For any non-empty image list and any sort mode, after calling Sort,
    /// the Items collection should be the SAME ObservableCollection instance (reference equality).
    /// This verifies that ApplySort uses in-place reordering (Items.Move) rather than
    /// replacing the collection with a new instance.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SortCollectionReferenceInvariancePropertyTests) })]
    public void Sort_ShouldPreserveSameCollectionReference(SortDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithItems(dataset.Items);
        var itemsReferenceBefore = vm.Items;

        // Act
        vm.SortCommand.Execute(dataset.Mode);

        // Assert — Items should be the exact same object reference
        ReferenceEquals(vm.Items, itemsReferenceBefore).Should().BeTrue(
            "ApplySort should reorder items in-place using Move, not replace the ObservableCollection instance");
    }

    /// <summary>
    /// **Property 2: 排序后集合引用不变性 — Element set preservation**
    /// **Validates: Requirements 3.1**
    ///
    /// For any non-empty image list and any sort mode, after calling Sort,
    /// the Items collection should contain the exact same set of elements as before sorting.
    /// Elements are compared by reference identity to ensure no items are lost or duplicated.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SortCollectionReferenceInvariancePropertyTests) })]
    public void Sort_ShouldPreserveSameElementSet(SortDataset dataset)
    {
        // Arrange
        var vm = CreateViewModelWithItems(dataset.Items);
        var elementsBefore = vm.Items.ToHashSet(ReferenceEqualityComparer.Instance);
        var countBefore = vm.Items.Count;

        // Act
        vm.SortCommand.Execute(dataset.Mode);

        // Assert — same count
        vm.Items.Should().HaveCount(countBefore,
            $"sorting by {dataset.Mode} should not change the number of items");

        // Assert — same elements by reference
        var elementsAfter = vm.Items.ToHashSet(ReferenceEqualityComparer.Instance);
        elementsAfter.Should().BeEquivalentTo(elementsBefore,
            $"sorting by {dataset.Mode} should preserve the exact same element instances");
    }
}
