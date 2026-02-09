using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using NSubstitute;

namespace ImageManager.Tests.Services;

/// <summary>
/// **Feature: image-manager-optimizations, Property 10: 搜索缓存失效正确性**
/// **Validates: Requirements 6.2**
///
/// For any cached search result, after calling InvalidateCache, the next search with
/// the same parameters should re-query the database (not return stale cache).
/// This verifies that InvalidateCache correctly clears the Dictionary-based cache
/// in SearchService, forcing subsequent searches to hit the repository again.
/// </summary>
public class SearchCacheInvalidationPropertyTests
{
    /// <summary>
    /// Represents a generated set of search parameters for property-based testing.
    /// </summary>
    public record SearchParameters(string Keyword, int? CategoryId, int? TagId);

    /// <summary>
    /// FsCheck Arbitrary for generating random search parameters.
    /// Keywords are constrained to short alphanumeric strings (including empty).
    /// CategoryId and TagId are optional positive integers.
    /// </summary>
    public static Arbitrary<SearchParameters> SearchParametersArbitrary()
    {
        var keywordGen = Gen.OneOf(
            Gen.Constant(""),
            Gen.Elements("sun", "beach", "mountain", "forest", "city", "cat", "dog", "photo", "test", "image"),
            from len in Gen.Choose(1, 10)
            from chars in Gen.Elements(
                'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j',
                'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't').ArrayOf(len)
            select new string(chars));

        var nullableIntGen = Gen.OneOf(
            Gen.Constant<int?>(null),
            from v in Gen.Choose(1, 100) select (int?)v);

        var gen =
            from keyword in keywordGen
            from categoryId in nullableIntGen
            from tagId in nullableIntGen
            select new SearchParameters(keyword, categoryId, tagId);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Generates a list of ImageInfo results representing the "original" data before invalidation.
    /// </summary>
    private static List<ImageInfo> GenerateOriginalResults(string keyword, int? categoryId, int? tagId)
    {
        var hash = $"original|{keyword}|{categoryId}|{tagId}".GetHashCode();
        var count = Math.Abs(hash % 4) + 1; // 1-4 items to ensure non-empty

        var results = new List<ImageInfo>();
        for (int i = 0; i < count; i++)
        {
            results.Add(new ImageInfo
            {
                Id = Math.Abs(hash + i) % 10000 + 1,
                FileName = $"original_{Math.Abs(hash + i):X}_{i}.jpg",
                FilePath = $"/photos/original_{Math.Abs(hash + i):X}_{i}.jpg",
                StoragePath = $"/storage/original_{Math.Abs(hash + i):X}_{i}.jpg",
                FileSize = (Math.Abs(hash + i) % 5000 + 100) * 1024L,
                Width = Math.Abs(hash + i) % 3000 + 100,
                Height = Math.Abs(hash + i) % 2000 + 100,
                FileHash = $"hash_orig_{Math.Abs(hash + i):X}",
                ImportedAt = DateTime.UtcNow.AddDays(-(Math.Abs(hash + i) % 365)),
                CategoryId = categoryId
            });
        }

        return results;
    }

    /// <summary>
    /// Generates a list of ImageInfo results representing the "updated" data after invalidation.
    /// These results are intentionally different from the original results.
    /// </summary>
    private static List<ImageInfo> GenerateUpdatedResults(string keyword, int? categoryId, int? tagId)
    {
        var hash = $"updated|{keyword}|{categoryId}|{tagId}".GetHashCode();
        var count = Math.Abs(hash % 5) + 1; // 1-5 items, potentially different count

        var results = new List<ImageInfo>();
        for (int i = 0; i < count; i++)
        {
            results.Add(new ImageInfo
            {
                Id = Math.Abs(hash + i) % 10000 + 5001, // Different ID range
                FileName = $"updated_{Math.Abs(hash + i):X}_{i}.jpg",
                FilePath = $"/photos/updated_{Math.Abs(hash + i):X}_{i}.jpg",
                StoragePath = $"/storage/updated_{Math.Abs(hash + i):X}_{i}.jpg",
                FileSize = (Math.Abs(hash + i) % 3000 + 200) * 1024L,
                Width = Math.Abs(hash + i) % 2000 + 200,
                Height = Math.Abs(hash + i) % 1500 + 200,
                FileHash = $"hash_upd_{Math.Abs(hash + i):X}",
                ImportedAt = DateTime.UtcNow.AddDays(-(Math.Abs(hash + i) % 180)),
                CategoryId = categoryId
            });
        }

        return results;
    }

    /// <summary>
    /// **Property 10: 搜索缓存失效正确性**
    /// **Validates: Requirements 6.2**
    ///
    /// For any cached search result, after calling InvalidateCache, the next search
    /// with the same parameters should re-query the database and return the new results
    /// (not the stale cached results). The repository should be called exactly twice:
    /// once for the initial search and once after cache invalidation.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SearchCacheInvalidationPropertyTests) })]
    public async Task SearchCache_AfterInvalidation_ShouldReturnFreshResultsFromRepository(SearchParameters parameters)
    {
        // Arrange: Create a mock repository that returns different results on successive calls
        var mockRepository = Substitute.For<IImageRepository>();
        var originalResults = GenerateOriginalResults(parameters.Keyword, parameters.CategoryId, parameters.TagId);
        var updatedResults = GenerateUpdatedResults(parameters.Keyword, parameters.CategoryId, parameters.TagId);

        // First call returns original results, second call returns updated results
        mockRepository.SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId)
            .Returns(Task.FromResult(originalResults), Task.FromResult(updatedResults));

        var searchService = new SearchService(mockRepository);

        // Act 1: First search - should query repository and cache the result
        var firstResult = await searchService.SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId);

        // Assert 1: First result should match original data
        firstResult.Should().BeEquivalentTo(originalResults,
            "the first search should return the original repository results " +
            $"for parameters (keyword='{parameters.Keyword}', categoryId={parameters.CategoryId}, tagId={parameters.TagId})");

        // Act 2: Invalidate the cache (simulating a data change like import/delete)
        searchService.InvalidateCache();

        // Act 3: Search again with the same parameters - should re-query repository
        var secondResult = await searchService.SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId);

        // Assert 2: Second result should match the updated data, NOT the stale cached data
        secondResult.Should().BeEquivalentTo(updatedResults,
            "after InvalidateCache, the search should return fresh results from the repository " +
            $"for parameters (keyword='{parameters.Keyword}', categoryId={parameters.CategoryId}, tagId={parameters.TagId})");

        // Assert 3: Second result should NOT be the same object as the first result (cache was cleared)
        secondResult.Should().NotBeSameAs(firstResult,
            "after InvalidateCache, the search should return a new result object, not the stale cached one");

        // Assert 4: Repository should have been called exactly twice
        // (once for initial search, once after cache invalidation)
        await mockRepository.Received(2).SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId);
    }
}
