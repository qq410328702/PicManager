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
/// **Feature: image-manager-optimizations, Property 9: 搜索缓存与数据库一致性**
/// **Validates: Requirements 6.1, 6.3**
///
/// For any search parameter combination (keyword, categoryId, tagId), the cached result
/// returned by SearchService should be identical to the direct database query result.
/// This verifies that the Dictionary-based cache in SearchService correctly stores and
/// returns results that are consistent with what the repository would return.
/// </summary>
public class SearchCacheConsistencyPropertyTests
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
    /// Generates a deterministic list of ImageInfo results based on the search parameters.
    /// This simulates what a real database would return for given parameters.
    /// </summary>
    private static List<ImageInfo> GenerateDeterministicResults(string keyword, int? categoryId, int? tagId)
    {
        // Use a hash of the parameters to determine result count (0-5 items)
        var hash = $"{keyword}|{categoryId}|{tagId}".GetHashCode();
        var count = Math.Abs(hash % 6);

        var results = new List<ImageInfo>();
        for (int i = 0; i < count; i++)
        {
            results.Add(new ImageInfo
            {
                Id = Math.Abs(hash + i) % 10000 + 1,
                FileName = $"img_{Math.Abs(hash + i):X}_{i}.jpg",
                FilePath = $"/photos/img_{Math.Abs(hash + i):X}_{i}.jpg",
                StoragePath = $"/storage/img_{Math.Abs(hash + i):X}_{i}.jpg",
                FileSize = (Math.Abs(hash + i) % 5000 + 100) * 1024L,
                Width = Math.Abs(hash + i) % 3000 + 100,
                Height = Math.Abs(hash + i) % 2000 + 100,
                FileHash = $"hash_{Math.Abs(hash + i):X}",
                ImportedAt = DateTime.UtcNow.AddDays(-(Math.Abs(hash + i) % 365)),
                CategoryId = categoryId
            });
        }

        return results;
    }

    /// <summary>
    /// **Property 9: 搜索缓存与数据库一致性**
    /// **Validates: Requirements 6.1, 6.3**
    ///
    /// For any search parameter combination, calling SearchAsync twice with the same
    /// parameters should return identical results. The first call queries the repository
    /// and caches the result; the second call should return the cached result.
    /// Both results must be identical, and the repository should only be called once
    /// (proving the second call hit the cache).
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SearchCacheConsistencyPropertyTests) })]
    public async Task SearchCache_CachedResult_ShouldBeIdenticalToDirectQueryResult(SearchParameters parameters)
    {
        // Arrange: Create a mock repository that returns deterministic results
        var mockRepository = Substitute.For<IImageRepository>();
        var expectedResults = GenerateDeterministicResults(parameters.Keyword, parameters.CategoryId, parameters.TagId);

        mockRepository.SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId)
            .Returns(Task.FromResult(expectedResults));

        var searchService = new SearchService(mockRepository);

        // Act: First call - should query the repository and cache the result
        var firstResult = await searchService.SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId);

        // Act: Second call - should return cached result without querying repository
        var secondResult = await searchService.SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId);

        // Assert: Both results should be identical (same reference, since cache returns the same list)
        firstResult.Should().BeSameAs(secondResult,
            "cached result should be the exact same object as the first query result " +
            $"for parameters (keyword='{parameters.Keyword}', categoryId={parameters.CategoryId}, tagId={parameters.TagId})");

        // Assert: Both results should match the expected repository results
        firstResult.Should().BeEquivalentTo(expectedResults,
            "the cached result should be equivalent to what the repository returned " +
            $"for parameters (keyword='{parameters.Keyword}', categoryId={parameters.CategoryId}, tagId={parameters.TagId})");

        // Assert: Repository should have been called exactly once (second call hit cache)
        await mockRepository.Received(1).SearchAsync(parameters.Keyword, parameters.CategoryId, parameters.TagId);
    }
}
