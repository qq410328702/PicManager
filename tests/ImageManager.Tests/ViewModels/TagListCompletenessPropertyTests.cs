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
/// **Feature: image-manager, Property 12: 标签列表完整性**
/// **Validates: Requirements 5.4**
///
/// For any set of tags in the database, the SidebarViewModel's tags list
/// should contain all created tags, and the count should be consistent.
/// </summary>
public class TagListCompletenessPropertyTests
{
    /// <summary>
    /// Represents a generated tag for property testing.
    /// </summary>
    public record TagData(int Id, string Name);

    /// <summary>
    /// Represents a generated set of tags for property testing.
    /// </summary>
    public record TagDataset(List<TagData> Tags);

    /// <summary>
    /// FsCheck Arbitrary for generating random tag datasets with unique names (0 to 50 tags).
    /// </summary>
    public static Arbitrary<TagDataset> TagDatasetArbitrary()
    {
        var charGen = Gen.Elements(
            'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j',
            'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't',
            'u', 'v', 'w', 'x', 'y', 'z', '0', '1', '2', '3',
            '4', '5', '6', '7', '8', '9');

        var singleTagGen =
            from nameLength in Gen.Choose(1, 30)
            from nameChars in charGen.ListOf(nameLength)
            let uid = Guid.NewGuid().ToString("N")[..8]
            select new TagData(0, new string(nameChars.ToArray()) + "_" + uid);

        var gen =
            from count in Gen.Choose(0, 50)
            from tags in singleTagGen.ListOf(count)
            let indexedTags = tags.Select((t, idx) => t with { Id = idx + 1 }).ToList()
            select new TagDataset(indexedTags);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Converts generated TagData records to Tag model objects.
    /// </summary>
    private static List<Tag> ToTagList(List<TagData> tags)
    {
        return tags.Select(d => new Tag
        {
            Id = d.Id,
            Name = d.Name,
            CreatedAt = DateTime.UtcNow
        }).ToList();
    }

    /// <summary>
    /// **Property 12: 标签列表完整性 — Tag count consistency**
    /// **Validates: Requirements 5.4**
    ///
    /// For any set of tags returned by the repository, after calling LoadTagsAsync,
    /// the SidebarViewModel's Tags collection count should equal the number of tags
    /// in the repository.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(TagListCompletenessPropertyTests) })]
    public void LoadTagsAsync_TagsCount_ShouldEqualRepositoryTagCount(TagDataset dataset)
    {
        // Arrange
        var tagList = ToTagList(dataset.Tags);

        var categoryRepository = Substitute.For<ICategoryRepository>();
        var tagRepository = Substitute.For<ITagRepository>();
        tagRepository.GetAllAsync().Returns(Task.FromResult(tagList));

        var vm = new SidebarViewModel(categoryRepository, tagRepository, Substitute.For<IDialogService>(), Substitute.For<ISearchService>());

        // Act
        vm.LoadTagsAsync().GetAwaiter().GetResult();

        // Assert — the core property: Tags count == repository tag count
        vm.Tags.Should().HaveCount(dataset.Tags.Count,
            $"SidebarViewModel Tags count should equal the number of tags in the repository ({dataset.Tags.Count})");
    }

    /// <summary>
    /// **Property 12: 标签列表完整性 — All tag names present**
    /// **Validates: Requirements 5.4**
    ///
    /// For any set of tags returned by the repository, after calling LoadTagsAsync,
    /// the SidebarViewModel's Tags collection should contain every tag name from
    /// the repository, ensuring no tags are lost.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(TagListCompletenessPropertyTests) })]
    public void LoadTagsAsync_AllTagNames_ShouldBePresentInViewModel(TagDataset dataset)
    {
        // Arrange
        var tagList = ToTagList(dataset.Tags);

        var categoryRepository = Substitute.For<ICategoryRepository>();
        var tagRepository = Substitute.For<ITagRepository>();
        tagRepository.GetAllAsync().Returns(Task.FromResult(tagList));

        var vm = new SidebarViewModel(categoryRepository, tagRepository, Substitute.For<IDialogService>(), Substitute.For<ISearchService>());

        // Act
        vm.LoadTagsAsync().GetAwaiter().GetResult();

        // Assert — every tag name from the repository should appear in the ViewModel
        var expectedNames = dataset.Tags.Select(t => t.Name).ToHashSet();
        var actualNames = vm.Tags.Select(t => t.Name).ToHashSet();

        actualNames.Should().BeEquivalentTo(expectedNames,
            "SidebarViewModel Tags should contain all tag names from the repository");
    }

    /// <summary>
    /// **Property 12: 标签列表完整性 — All tag IDs present**
    /// **Validates: Requirements 5.4**
    ///
    /// For any set of tags returned by the repository, after calling LoadTagsAsync,
    /// the SidebarViewModel's Tags collection should contain every tag ID from
    /// the repository, ensuring complete identity preservation.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(TagListCompletenessPropertyTests) })]
    public void LoadTagsAsync_AllTagIds_ShouldBePresentInViewModel(TagDataset dataset)
    {
        // Arrange
        var tagList = ToTagList(dataset.Tags);

        var categoryRepository = Substitute.For<ICategoryRepository>();
        var tagRepository = Substitute.For<ITagRepository>();
        tagRepository.GetAllAsync().Returns(Task.FromResult(tagList));

        var vm = new SidebarViewModel(categoryRepository, tagRepository, Substitute.For<IDialogService>(), Substitute.For<ISearchService>());

        // Act
        vm.LoadTagsAsync().GetAwaiter().GetResult();

        // Assert — every tag ID from the repository should appear in the ViewModel
        var expectedIds = dataset.Tags.Select(t => t.Id).ToHashSet();
        var actualIds = vm.Tags.Select(t => t.Id).ToHashSet();

        actualIds.Should().BeEquivalentTo(expectedIds,
            "SidebarViewModel Tags should contain all tag IDs from the repository");
    }
}
