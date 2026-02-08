using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.Tests;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests.Services;

/// <summary>
/// **Feature: image-manager, Property 14: 搜索结果正确性**
/// **Validates: Requirements 7.1**
///
/// For any keyword and image/tag dataset, every image in the search results
/// should satisfy: the filename contains the keyword OR at least one associated
/// tag name contains the keyword. And all images satisfying these conditions
/// should appear in the results.
/// </summary>
public class SearchResultCorrectnessPropertyTests
{
    /// <summary>
    /// Input record for the search correctness property test.
    /// Contains a keyword to search for, a list of images, and a list of tags
    /// with their image associations.
    /// </summary>
    public record SearchTestInput(
        string Keyword,
        List<ImageData> Images,
        List<TagAssignment> TagAssignments);

    /// <summary>
    /// Represents an image to be inserted into the database.
    /// </summary>
    public record ImageData(
        string FileName,
        string FilePath,
        string StoragePath,
        long FileSize,
        int Width,
        int Height,
        string FileHash);

    /// <summary>
    /// Represents a tag assignment: which tag name is associated with which image index.
    /// </summary>
    public record TagAssignment(string TagName, int ImageIndex);

    /// <summary>
    /// Custom Arbitrary that generates valid SearchTestInput instances.
    /// Generates a non-empty keyword, a list of images (some with filenames containing
    /// the keyword, some without), and tag assignments (some with tag names containing
    /// the keyword, some without).
    /// </summary>
    public static Arbitrary<SearchTestInput> SearchTestInputArbitrary()
    {
        var gen =
            from keyword in Gen.Elements("sun", "cat", "photo", "test", "img", "sky")
            from imageCount in Gen.Choose(1, 8)
            from images in GenImageData(keyword).ListOf(imageCount)
            from tagAssignmentCount in Gen.Choose(0, 6)
            from tagAssignments in GenTagAssignment(keyword, imageCount).ListOf(tagAssignmentCount)
            select new SearchTestInput(
                keyword,
                images.ToList(),
                tagAssignments.ToList());

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Generates an ImageData where the filename may or may not contain the keyword.
    /// </summary>
    private static Gen<ImageData> GenImageData(string keyword)
    {
        return from containsKeyword in Gen.Elements(true, false)
               from prefix in ArbMap.Default.GeneratorFor<NonEmptyString>()
               from suffix in Gen.Elements(".jpg", ".png", ".bmp", ".gif")
               from fileSize in Gen.Choose(1, 1000000).Select(x => (long)x)
               from width in Gen.Choose(1, 5000)
               from height in Gen.Choose(1, 5000)
               from hashSuffix in ArbMap.Default.GeneratorFor<NonEmptyString>()
               let fileName = containsKeyword
                   ? $"{prefix.Get}_{keyword}_{Guid.NewGuid():N}{suffix}"
                   : $"{prefix.Get}_{Guid.NewGuid():N}{suffix}"
               select new ImageData(
                   FileName: fileName,
                   FilePath: $"/images/{fileName}",
                   StoragePath: $"/storage/{fileName}",
                   FileSize: fileSize,
                   Width: width,
                   Height: height,
                   FileHash: $"hash_{Guid.NewGuid():N}");
    }

    /// <summary>
    /// Generates a TagAssignment where the tag name may or may not contain the keyword,
    /// and the image index is within the valid range.
    /// </summary>
    private static Gen<TagAssignment> GenTagAssignment(string keyword, int imageCount)
    {
        return from containsKeyword in Gen.Elements(true, false)
               from baseName in ArbMap.Default.GeneratorFor<NonEmptyString>()
               from imageIndex in Gen.Choose(0, imageCount - 1)
               let tagName = containsKeyword
                   ? $"{baseName.Get}_{keyword}"
                   : baseName.Get
               select new TagAssignment(tagName, imageIndex);
    }

    /// <summary>
    /// Creates a fresh in-memory SQLite context with all required repositories.
    /// </summary>
    private static (AppDbContext context, ImageRepository imageRepo, TagRepository tagRepo) CreateInMemoryDb()
    {
        var factory = new TestDbContextFactory();
        var context = factory.CreateContextForSeeding();
        var imageRepo = new ImageRepository(factory);
        var tagRepo = new TagRepository(factory);
        return (context, imageRepo, tagRepo);
    }

    /// <summary>
    /// **Property 14: 搜索结果正确性**
    /// **Validates: Requirements 7.1**
    ///
    /// For any keyword and image/tag dataset, search results should be both
    /// sound (every result matches) and complete (every matching image appears).
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SearchResultCorrectnessPropertyTests) })]
    public void SearchResults_ShouldBeSoundAndComplete(SearchTestInput input)
    {
        var (context, imageRepo, tagRepo) = CreateInMemoryDb();

        try
        {
            // Arrange: Insert all images into the database
            var savedImages = new List<ImageInfo>();
            foreach (var imgData in input.Images)
            {
                var image = new ImageInfo
                {
                    FileName = imgData.FileName,
                    FilePath = imgData.FilePath,
                    StoragePath = imgData.StoragePath,
                    FileSize = imgData.FileSize,
                    Width = imgData.Width,
                    Height = imgData.Height,
                    FileHash = imgData.FileHash,
                    ImportedAt = DateTime.UtcNow,
                    CategoryId = null,
                    ImageTags = new List<ImageTag>()
                };
                var saved = imageRepo.AddAsync(image).GetAwaiter().GetResult();
                savedImages.Add(saved);
            }

            // Arrange: Create tags and assign them to images
            // Track which tag names are associated with which image IDs
            var imageTagNames = new Dictionary<int, HashSet<string>>();
            foreach (var savedImage in savedImages)
            {
                imageTagNames[savedImage.Id] = new HashSet<string>(StringComparer.Ordinal);
            }

            foreach (var assignment in input.TagAssignments)
            {
                if (assignment.ImageIndex >= 0 && assignment.ImageIndex < savedImages.Count)
                {
                    var targetImage = savedImages[assignment.ImageIndex];
                    var tag = tagRepo.GetOrCreateAsync(assignment.TagName).GetAwaiter().GetResult();
                    tagRepo.AddImageTagAsync(targetImage.Id, tag.Id).GetAwaiter().GetResult();
                    imageTagNames[targetImage.Id].Add(assignment.TagName);
                }
            }

            // Act: Perform search using SearchService with real repository
            var searchService = new SearchService(imageRepo);
            var searchResults = searchService.SearchAsync(input.Keyword, null, null)
                .GetAwaiter().GetResult();

            var resultIds = searchResults.Select(r => r.Id).ToHashSet();

            // Compute expected matches: images where filename contains keyword
            // OR at least one associated tag name contains keyword
            var expectedMatchIds = new HashSet<int>();
            foreach (var savedImage in savedImages)
            {
                bool fileNameMatches = savedImage.FileName.Contains(
                    input.Keyword, StringComparison.OrdinalIgnoreCase);

                bool tagMatches = imageTagNames[savedImage.Id].Any(tagName =>
                    tagName.Contains(input.Keyword, StringComparison.OrdinalIgnoreCase));

                if (fileNameMatches || tagMatches)
                {
                    expectedMatchIds.Add(savedImage.Id);
                }
            }

            // Assert Soundness: Every result should match the keyword criteria
            foreach (var result in searchResults)
            {
                var matchesFileName = result.FileName.Contains(
                    input.Keyword, StringComparison.OrdinalIgnoreCase);

                var matchesTag = imageTagNames.ContainsKey(result.Id) &&
                    imageTagNames[result.Id].Any(tagName =>
                        tagName.Contains(input.Keyword, StringComparison.OrdinalIgnoreCase));

                (matchesFileName || matchesTag).Should().BeTrue(
                    $"Image '{result.FileName}' (Id={result.Id}) is in search results for keyword '{input.Keyword}' " +
                    $"but neither its filename nor any associated tag contains the keyword");
            }

            // Assert Completeness: Every matching image should appear in results
            foreach (var expectedId in expectedMatchIds)
            {
                resultIds.Should().Contain(expectedId,
                    $"Image Id={expectedId} matches keyword '{input.Keyword}' but was not found in search results");
            }

            // Assert: Result count should match expected count
            resultIds.Should().HaveCount(expectedMatchIds.Count,
                $"Search for '{input.Keyword}' should return exactly {expectedMatchIds.Count} results");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }
}
