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
/// **Feature: image-manager-optimizations-v2, Property 4: 搜索缓存 LRU 淘汰正确性**
/// **Validates: Requirements 5.2**
///
/// For any scenario where the cache is exactly full and a new entry is inserted,
/// the least recently used entry should be evicted while the most recently used
/// entries remain cached. Specifically:
/// 1. Fill cache to capacity with maxCacheSize distinct queries
/// 2. Access one of the earlier entries (making it "recently used")
/// 3. Insert a new entry (causing eviction)
/// 4. Verify the accessed entry is still cached (not evicted)
/// 5. Verify the actual LRU entry (the one not accessed) was evicted
/// </summary>
public class SearchCacheLruEvictionPropertyTests
{
    /// <summary>
    /// Test input for LRU eviction property testing.
    /// MaxCacheSize: the cache capacity (3-10).
    /// AccessIndex: the index (0-based) of the entry to re-access before triggering eviction.
    ///              This entry should survive eviction because it becomes "recently used".
    /// </summary>
    public record LruEvictionTestInput(int MaxCacheSize, int AccessIndex);

    /// <summary>
    /// FsCheck Arbitrary for generating LRU eviction test inputs.
    /// MaxCacheSize is constrained to 3-10 (small for fast testing, but large enough to
    /// distinguish LRU behavior from simple FIFO).
    /// AccessIndex is in range [0, maxCacheSize - 2] — we exclude the last inserted entry
    /// because it's already the most recently used.
    /// </summary>
    public static Arbitrary<LruEvictionTestInput> LruEvictionTestInputArbitrary()
    {
        var gen =
            from maxCacheSize in Gen.Choose(3, 10)
            from accessIndex in Gen.Choose(0, maxCacheSize - 2)
            select new LruEvictionTestInput(maxCacheSize, accessIndex);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Creates a mock repository that returns deterministic results for any search.
    /// Each keyword gets a unique ImageInfo result.
    /// </summary>
    private static IImageRepository CreateMockRepository()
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
                        Id = Math.Abs(keyword.GetHashCode()) % 10000 + 1,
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
    /// **Property 4: 搜索缓存 LRU 淘汰正确性**
    /// **Validates: Requirements 5.2**
    ///
    /// For any maxCacheSize (3-10) and any accessIndex within the cache:
    /// 1. Fill the cache to capacity with maxCacheSize distinct queries (keywords "q_0" .. "q_{n-1}")
    ///    After filling, the LRU order (least→most recent) is: q_0, q_1, ..., q_{n-1}
    /// 2. Re-access the entry at accessIndex, making it the most recently used.
    ///    Now the LRU entry is the earliest entry that was NOT re-accessed.
    /// 3. Insert a new entry "q_new" (causing one eviction).
    /// 4. Verify the re-accessed entry is still cached (repository NOT called again).
    /// 5. Verify the actual LRU entry was evicted (repository IS called again).
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(SearchCacheLruEvictionPropertyTests) })]
    public async Task SearchCache_LruEviction_ShouldEvictLeastRecentlyUsedEntry(LruEvictionTestInput input)
    {
        // Arrange
        var mockRepository = CreateMockRepository();
        var searchService = new SearchService(mockRepository, input.MaxCacheSize);

        var keywords = Enumerable.Range(0, input.MaxCacheSize)
            .Select(i => $"q_{i}")
            .ToList();
        var newKeyword = "q_new";

        // Step 1: Fill cache to capacity with maxCacheSize distinct queries.
        // After this, LRU order (least→most recent): q_0, q_1, ..., q_{n-1}
        foreach (var keyword in keywords)
        {
            await searchService.SearchAsync(keyword, null, null);
        }

        // Step 2: Re-access the entry at accessIndex, promoting it to most recently used.
        var accessedKeyword = keywords[input.AccessIndex];
        await searchService.SearchAsync(accessedKeyword, null, null);

        // Determine which entry is now the actual LRU (least recently used).
        // After filling: order is q_0, q_1, ..., q_{n-1} (q_0 is LRU)
        // After re-accessing q_{accessIndex}: it moves to MRU position.
        // The LRU is now the first entry in the original order that was NOT re-accessed.
        // If accessIndex == 0, then q_0 was re-accessed, so q_1 becomes LRU.
        // If accessIndex > 0, then q_0 is still the LRU (it was never re-accessed).
        var expectedEvictedKeyword = input.AccessIndex == 0 ? keywords[1] : keywords[0];

        // Clear call tracking to measure only new repository calls
        mockRepository.ClearReceivedCalls();

        // Step 3: Insert a new entry, causing exactly one eviction
        await searchService.SearchAsync(newKeyword, null, null);

        // The new keyword was not cached, so repository should be called for it
        await mockRepository.Received(1).SearchAsync(newKeyword, null, null);

        mockRepository.ClearReceivedCalls();

        // Step 4: Verify the re-accessed entry is still cached (NOT evicted)
        await searchService.SearchAsync(accessedKeyword, null, null);
        await mockRepository.DidNotReceive().SearchAsync(accessedKeyword, null, null);

        // Step 5: Verify the actual LRU entry was evicted (repository IS called again)
        await searchService.SearchAsync(expectedEvictedKeyword, null, null);
        await mockRepository.Received(1).SearchAsync(expectedEvictedKeyword, null, null);
    }
}
