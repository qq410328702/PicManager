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
/// **Feature: image-manager, Property 15: 筛选正确性**
/// **Validates: Requirements 4.4, 5.3, 7.3**
///
/// For any category, tag, and image dataset:
/// - When both category and tag filters are specified, results should only contain
///   images that belong to that category AND have that tag
/// - When only category is specified, results should only contain images in that category
/// - When only tag is specified, results should only contain images with that tag
/// </summary>
public class FilterCorrectnessPropertyTests
{
    public record FilterTestInput(
        List<ImageData> Images,
        List<string> CategoryNames,
        List<string> TagNames,
        List<CategoryAssignment> CategoryAssignments,
        List<TagAssignment> TagAssignments);

    public record ImageData(
        string FileName, string FilePath, string StoragePath,
        long FileSize, int Width, int Height, string FileHash);

    public record CategoryAssignment(int ImageIndex, int CategoryIndex);
    public record TagAssignment(int ImageIndex, int TagIndex);

    public static Arbitrary<FilterTestInput> FilterTestInputArbitrary()
    {
        var gen =
            from imageCount in Gen.Choose(2, 8)
            from images in GenImageData().ListOf(imageCount)
            from categoryCount in Gen.Choose(1, 3)
            from categoryNames in GenUniqueName("Cat").ListOf(categoryCount)
            from tagCount in Gen.Choose(1, 3)
            from tagNames in GenUniqueName("Tag").ListOf(tagCount)
            from catAssignmentCount in Gen.Choose(0, imageCount)
            from catAssignments in GenCategoryAssignment(imageCount, categoryCount).ListOf(catAssignmentCount)
            from tagAssignmentCount in Gen.Choose(1, imageCount * 2)
            from tagAssignments in GenTagAssignment(imageCount, tagCount).ListOf(tagAssignmentCount)
            select new FilterTestInput(
                images.ToList(),
                categoryNames.ToList(),
                tagNames.ToList(),
                catAssignments.ToList(),
                tagAssignments.ToList());

        return gen.ToArbitrary();
    }

    private static Gen<ImageData> GenImageData()
    {
        return from suffix in Gen.Elements(".jpg", ".png", ".bmp")
               from fileSize in Gen.Choose(1, 1000000).Select(x => (long)x)
               from width in Gen.Choose(1, 5000)
               from height in Gen.Choose(1, 5000)
               let uid = Guid.NewGuid().ToString("N")
               select new ImageData(
                   $"img_{uid}{suffix}", $"/images/img_{uid}{suffix}",
                   $"/storage/img_{uid}{suffix}", fileSize, width, height, $"hash_{uid}");
    }

    private static Gen<string> GenUniqueName(string prefix)
    {
        return from baseName in Gen.Elements("Alpha", "Beta", "Gamma", "Delta", "Epsilon")
               let uid = Guid.NewGuid().ToString("N")[..6]
               select $"{prefix}_{baseName}_{uid}";
    }

    private static Gen<CategoryAssignment> GenCategoryAssignment(int imageCount, int categoryCount)
    {
        return from imgIdx in Gen.Choose(0, imageCount - 1)
               from catIdx in Gen.Choose(0, categoryCount - 1)
               select new CategoryAssignment(imgIdx, catIdx);
    }

    private static Gen<TagAssignment> GenTagAssignment(int imageCount, int tagCount)
    {
        return from imgIdx in Gen.Choose(0, imageCount - 1)
               from tagIdx in Gen.Choose(0, tagCount - 1)
               select new TagAssignment(imgIdx, tagIdx);
    }

    private static (AppDbContext context, ImageRepository imageRepo, CategoryRepository categoryRepo, TagRepository tagRepo)
        CreateInMemoryDb()
    {
        var factory = new TestDbContextFactory();
        var context = factory.CreateContextForSeeding();
        return (context, new ImageRepository(factory), new CategoryRepository(factory), new TagRepository(factory));
    }

    /// <summary>
    /// Seeds the database and returns saved entities plus a mapping of image IDs to their tag IDs.
    /// </summary>
    private static (List<ImageInfo> savedImages, List<Category> savedCategories, List<Tag> savedTags, Dictionary<int, HashSet<int>> imageTagIds)
        SeedDatabase(FilterTestInput input, AppDbContext context, CategoryRepository categoryRepo, ImageRepository imageRepo, TagRepository tagRepo)
    {
        // Create categories
        var savedCategories = new List<Category>();
        foreach (var catName in input.CategoryNames)
        {
            var saved = categoryRepo.AddAsync(new Category { Name = catName, CreatedAt = DateTime.UtcNow })
                .GetAwaiter().GetResult();
            savedCategories.Add(saved);
        }

        // Build image-index → categoryId map (last assignment wins)
        var imageCategoryMap = new Dictionary<int, int>();
        foreach (var ca in input.CategoryAssignments)
        {
            if (ca.ImageIndex >= 0 && ca.ImageIndex < input.Images.Count &&
                ca.CategoryIndex >= 0 && ca.CategoryIndex < savedCategories.Count)
            {
                imageCategoryMap[ca.ImageIndex] = savedCategories[ca.CategoryIndex].Id;
            }
        }

        // Create images with category already set
        var savedImages = new List<ImageInfo>();
        for (int i = 0; i < input.Images.Count; i++)
        {
            var d = input.Images[i];
            var image = new ImageInfo
            {
                FileName = d.FileName, FilePath = d.FilePath, StoragePath = d.StoragePath,
                FileSize = d.FileSize, Width = d.Width, Height = d.Height,
                FileHash = d.FileHash, ImportedAt = DateTime.UtcNow,
                CategoryId = imageCategoryMap.TryGetValue(i, out var cid) ? cid : null,
                ImageTags = new List<ImageTag>()
            };
            savedImages.Add(imageRepo.AddAsync(image).GetAwaiter().GetResult());
        }

        // Create tags
        var savedTags = new List<Tag>();
        foreach (var tagName in input.TagNames)
            savedTags.Add(tagRepo.GetOrCreateAsync(tagName).GetAwaiter().GetResult());

        // Assign tags to images
        var imageTagIds = new Dictionary<int, HashSet<int>>();
        foreach (var img in savedImages)
            imageTagIds[img.Id] = new HashSet<int>();

        foreach (var ta in input.TagAssignments)
        {
            if (ta.ImageIndex >= 0 && ta.ImageIndex < savedImages.Count &&
                ta.TagIndex >= 0 && ta.TagIndex < savedTags.Count)
            {
                var targetImage = savedImages[ta.ImageIndex];
                var targetTag = savedTags[ta.TagIndex];
                tagRepo.AddImageTagAsync(targetImage.Id, targetTag.Id).GetAwaiter().GetResult();
                imageTagIds[targetImage.Id].Add(targetTag.Id);
            }
        }

        return (savedImages, savedCategories, savedTags, imageTagIds);
    }

    /// <summary>
    /// **Property 15: 筛选正确性 - Category + Tag combined filter**
    /// **Validates: Requirements 4.4, 5.3, 7.3**
    ///
    /// When both category and tag filters are specified, results should only contain
    /// images that belong to that category AND have that tag.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(FilterCorrectnessPropertyTests) })]
    public void Filter_ByCategoryAndTag_ShouldReturnOnlyMatchingImages(FilterTestInput input)
    {
        var (context, imageRepo, categoryRepo, tagRepo) = CreateInMemoryDb();
        try
        {
            var (savedImages, savedCategories, savedTags, imageTagIds) =
                SeedDatabase(input, context, categoryRepo, imageRepo, tagRepo);

            var filterCategory = savedCategories[0];
            var filterTag = savedTags[0];

            var searchService = new SearchService(imageRepo);
            var results = searchService.SearchAsync("", filterCategory.Id, filterTag.Id)
                .GetAwaiter().GetResult();

            var resultIds = results.Select(r => r.Id).ToHashSet();

            // Expected: images in filterCategory AND having filterTag
            var expectedIds = savedImages
                .Where(img => img.CategoryId == filterCategory.Id &&
                              imageTagIds[img.Id].Contains(filterTag.Id))
                .Select(img => img.Id)
                .ToHashSet();

            // Soundness: every result matches both criteria
            foreach (var r in results)
            {
                r.CategoryId.Should().Be(filterCategory.Id,
                    $"Image '{r.FileName}' (Id={r.Id}) should belong to category Id={filterCategory.Id}");
                imageTagIds[r.Id].Should().Contain(filterTag.Id,
                    $"Image '{r.FileName}' (Id={r.Id}) should have tag Id={filterTag.Id}");
            }

            // Completeness
            resultIds.Should().BeEquivalentTo(expectedIds,
                "combined category+tag filter should return exactly the matching images");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }

    /// <summary>
    /// **Property 15: 筛选正确性 - Category-only filter**
    /// **Validates: Requirements 4.4, 5.3, 7.3**
    ///
    /// When only category is specified, results should only contain images in that category.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(FilterCorrectnessPropertyTests) })]
    public void Filter_ByCategoryOnly_ShouldReturnOnlyImagesInCategory(FilterTestInput input)
    {
        var (context, imageRepo, categoryRepo, tagRepo) = CreateInMemoryDb();
        try
        {
            var (savedImages, savedCategories, savedTags, imageTagIds) =
                SeedDatabase(input, context, categoryRepo, imageRepo, tagRepo);

            var filterCategory = savedCategories[0];

            var searchService = new SearchService(imageRepo);
            var results = searchService.SearchAsync("", filterCategory.Id, null)
                .GetAwaiter().GetResult();

            var resultIds = results.Select(r => r.Id).ToHashSet();

            var expectedIds = savedImages
                .Where(img => img.CategoryId == filterCategory.Id)
                .Select(img => img.Id)
                .ToHashSet();

            // Soundness
            foreach (var r in results)
            {
                r.CategoryId.Should().Be(filterCategory.Id,
                    $"Image '{r.FileName}' (Id={r.Id}) should belong to category Id={filterCategory.Id}");
            }

            // Completeness
            resultIds.Should().BeEquivalentTo(expectedIds,
                "category-only filter should return exactly the images in that category");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }

    /// <summary>
    /// **Property 15: 筛选正确性 - Tag-only filter**
    /// **Validates: Requirements 4.4, 5.3, 7.3**
    ///
    /// When only tag is specified, results should only contain images with that tag.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(FilterCorrectnessPropertyTests) })]
    public void Filter_ByTagOnly_ShouldReturnOnlyImagesWithTag(FilterTestInput input)
    {
        var (context, imageRepo, categoryRepo, tagRepo) = CreateInMemoryDb();
        try
        {
            var (savedImages, savedCategories, savedTags, imageTagIds) =
                SeedDatabase(input, context, categoryRepo, imageRepo, tagRepo);

            var filterTag = savedTags[0];

            var searchService = new SearchService(imageRepo);
            var results = searchService.SearchAsync("", null, filterTag.Id)
                .GetAwaiter().GetResult();

            var resultIds = results.Select(r => r.Id).ToHashSet();

            var expectedIds = savedImages
                .Where(img => imageTagIds[img.Id].Contains(filterTag.Id))
                .Select(img => img.Id)
                .ToHashSet();

            // Soundness
            foreach (var r in results)
            {
                imageTagIds[r.Id].Should().Contain(filterTag.Id,
                    $"Image '{r.FileName}' (Id={r.Id}) should have tag Id={filterTag.Id}");
            }

            // Completeness
            resultIds.Should().BeEquivalentTo(expectedIds,
                "tag-only filter should return exactly the images with that tag");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }
}
