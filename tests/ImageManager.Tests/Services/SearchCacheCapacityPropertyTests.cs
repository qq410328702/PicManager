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
/// **Feature: image-manager-optimizations-v2, Property 3: 搜索缓存容量上限不变量**
/// **Validates: Requirements 5.1, 5.3**
///
/// For any sequence of more than maxCacheSize distinct search queries, the cache should
/// never exceed maxCacheSize entries. We verify this indirectly by:
/// 1. Setting a small maxCacheSize
/// 2. Performing more than maxCacheSize distinct searches
/// 3. Verifying that the repository is called again for evicted entries (proving they
///    were removed from cache and the cache size was bounded)
/// </summary>
public class SearchCacheCapacityPropertyTests
{
    /// <summary>
    /// Test input: a cache capacity and a list of distinct search keywords that exceeds that capacity.
    /// </summary>
    public record CacheCapacityTestInput(int MaxCacheSize, List<string> DistinctKeywords);

    /// <summary>
    /// FsCheck Arbitrary for generating cache capacity test inputs.
    /// MaxCacheSize is constrained to 3-10 (small for fast testing).
    /// DistinctKeywords contains maxCacheSize + 1 to maxCacheSize + 10 unique keywords.
    /// </summary>
    public static Arbitrary<CacheCapacityTestInput> CacheCapacityTestInputArbitrary()
    {
        var gen =
            from maxCacheSize in Gen.Choose(3, 10)
            from extraCount in Gen.Choose(1, 10)
            let totalCount = maxCacheSize + extraCount
            from keywords in GenDistinctKeywords(totalCount)
            select new CacheCapacityTestInput(maxCacheSize, keywords);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Generates a list of exactly 'count' distinct keyword strings.
    /// Uses a prefix + index pattern to guarantee uniqueness.
    /// </summary>
    private static Gen<List<string>> GenDistinctKeywords(int count)
    {
        return
            from prefix in Gen.Elements("alpha", "beta", "gamma", "delta", "epsilon")
            select Enumerable.Range(0, count)
                .Select(i => $"{prefix}_{i}")
                .ToList();
    }

    /// <summary>
    /// Creates a mock repository that tracks call counts per cache key and returns
    /// deterministic results for any search parameters.
    /// </summary>
    private static IImageRepository CreateTrackingMockRepository()
    {
        var mockRepository = Substitute.For<IImageRepository>();

        mockRepository.SearchAsync(Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<int?>())
            .Returns(callInfo =>
            {
                var keyword = callInfo.ArgAt<string>(0);
                return Task.FromResult(new List<ImageInfo>
                {
                    new ImageInfo
                    {
                        Id = keyword.GetHashCode(),
                        FileName = $"{keyword}.jpg",
                        FilePath = $"/photos/{keyword}.jpg",
                        StoragePath = $"/storage/{keyword}.jpg",
                        FileSize = 1024L,
                        Width = 100,
                        Height = 100,
                        FileHash = $"hash_{keyword}",
                        ImportedAt = DateTime.UtcNow
                    }
                });
            });

        return mockRepository;
    }

    /// <summary>
    /// **Property 3: 搜索缓存容量上限不变量**
    /// **Validates: Requirements 5.1, 5.3**
    ///
    /// For any maxCacheSize (3-10) and any sequence of more than maxCacheSize distinct
    /// search queries, the cache never exceeds maxCacheSize entries. We verify this by:
    /// 1. Performing N > maxCacheSize distinct searches (filling and overflowing the cache)
    /// 2. Re-searching the first (N - maxCacheSize) keywords (which should have been evicted)
    /// 3. Asserting that the repository is called again for those evicted keywords
    ///    (proving they were removed from cache, so the cache was bounded)
    /// 4. Also verifying that the last maxCacheSize keywords are still cached
    ///    (repository is NOT called again for them)
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SearchCacheCapacityPropertyTests) })]
    public async Task SearchCache_ShouldNeverExceedMaxCacheSize(CacheCapacityTestInput input)
    {
        // Arrange
        var mockRepository = CreateTrackingMockRepository();
        var searchService = new SearchService(mockRepository, input.MaxCacheSize);

        var allKeywords = input.DistinctKeywords;
        var totalCount = allKeywords.Count;
        var evictedCount = totalCount - input.MaxCacheSize;

        // Act 1: Perform all distinct searches (this fills and overflows the cache)
        foreach (var keyword in allKeywords)
        {
            await searchService.SearchAsync(keyword, null, null);
        }

        // At this point, each keyword was searched once, so repository was called once per keyword
        // The cache should contain exactly the last maxCacheSize keywords (LRU eviction)

        // Clear the received calls tracking so we can measure new calls cleanly
        mockRepository.ClearReceivedCalls();

        // Act 2: Re-search the first 'evictedCount' keywords (these should have been evicted)
        var evictedKeywords = allKeywords.Take(evictedCount).ToList();
        foreach (var keyword in evictedKeywords)
        {
            await searchService.SearchAsync(keyword, null, null);
        }

        // Assert: Repository should be called again for each evicted keyword
        // (proving they were NOT in cache, i.e., cache was bounded by maxCacheSize)
        foreach (var keyword in evictedKeywords)
        {
            await mockRepository.Received(1).SearchAsync(keyword, null, null);
        }

        // Act 3: Re-search the last 'maxCacheSize' keywords
        // After Act 2, the cache has been modified. The last maxCacheSize entries from Act 1
        // may have been partially evicted by Act 2's re-insertions. So we need to check
        // which entries should still be cached after the full sequence.
        //
        // After Act 1: cache contains allKeywords[evictedCount..totalCount-1] (the last maxCacheSize)
        // After Act 2: we re-searched evictedKeywords, each eviction pushes out the oldest
        //              remaining entry from Act 1's cache.
        //
        // The simplest invariant to verify: after ALL operations, re-searching the most
        // recently searched keywords should NOT trigger repository calls.
        mockRepository.ClearReceivedCalls();

        // The last maxCacheSize keywords searched were the evictedKeywords (from Act 2)
        // plus the tail of allKeywords that weren't evicted by Act 2.
        // Actually, the most recent maxCacheSize entries in the cache are the last
        // maxCacheSize keywords from the combined sequence of Act1 + Act2.
        // The combined sequence is: allKeywords + evictedKeywords
        // So the last maxCacheSize entries are from the tail of that combined sequence.
        var combinedSequence = allKeywords.Concat(evictedKeywords).ToList();
        var recentKeywords = combinedSequence
            .Select((kw, idx) => (kw, idx))
            .GroupBy(x => x.kw)
            .Select(g => (kw: g.Key, lastIdx: g.Max(x => x.idx)))
            .OrderByDescending(x => x.lastIdx)
            .Take(input.MaxCacheSize)
            .Select(x => x.kw)
            .ToList();

        foreach (var keyword in recentKeywords)
        {
            await searchService.SearchAsync(keyword, null, null);
        }

        // Assert: Repository should NOT be called for any of the recent keywords
        // (they should all be in cache)
        foreach (var keyword in recentKeywords)
        {
            await mockRepository.DidNotReceive().SearchAsync(keyword, null, null);
        }
    }
}
